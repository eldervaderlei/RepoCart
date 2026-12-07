using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.Core.Etiquetas;

/// <summary>
/// Dados que a Conferência de Mandados já tira de um mandado (divórcio/interdição). Opcional:
/// quando existe, tem preferência sobre o que o extrator acha sozinho.
/// </summary>
public sealed record DadosMandado
{
    public IReadOnlyList<string> Partes { get; init; } = [];
    public IReadOnlyList<string> NomesSolteiro { get; init; } = [];
    /// <summary>ela, ele, ambos, nenhum, mantem_ela, mantem_ele (ou vazio).</summary>
    public string Quem { get; init; } = "";
    public string Livro { get; init; } = "";
    public string Folha { get; init; } = "";
    public string Termo { get; init; } = "";
    public string Cartorio { get; init; } = "";
    public string Processo { get; init; } = "";
    public string Bens { get; init; } = "";
    public string Curador { get; init; } = "";
    public string Interditado { get; init; } = "";
}

/// <summary>O que foi possível tirar do documento: o modelo e os campos preenchidos.</summary>
public sealed record SugestaoComunicado(string Modelo, IReadOnlyDictionary<string, string> Campos)
{
    /// <summary>Informação extra para o usuário (p.ex. código da CRC e onde anotar neste cartório).</summary>
    public string Observacao { get; init; } = "";

    /// <summary>Campos obrigatórios do modelo que não foram encontrados no documento.</summary>
    public IReadOnlyList<string> Faltando(ModeloComunicado modelo) =>
        modelo.Campos.Where(c => c.Obrigatorio && c.Opcoes.Count == 0 && (!Campos.TryGetValue(c.Nome, out var v) || string.IsNullOrWhiteSpace(v)))
                     .Select(c => c.Nome).ToList();
}

/// <summary>
/// Lê o texto de um documento (comunicado de outro cartório, mandado, certidão…) e sugere o modelo
/// de comunicado com os campos preenchidos. Funciona sem internet, por regras de texto: o resultado
/// sempre deve ser conferido.
/// </summary>
public static partial class ExtratorComunicado
{
    private const RegexOptions Op = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // ---------- Tipo de documento ----------

    private static readonly (string Modelo, Func<string, bool> Regra)[] Tipos =
    [
        ("Conversão de união estável em casamento", p => p.Contains("CONVERSAO DA UNIAO ESTAVEL") || p.Contains("CONVERSAO DE UNIAO ESTAVEL")),
        ("Dissolução de união estável", p => p.Contains("DISSOLUCAO") && p.Contains("UNIAO ESTAVEL")),
        ("Substituição de curador", p => p.Contains("SUBSTITUICAO DE CURADOR") || p.Contains("SUBSTITUICAO DA CURATELA") || p.Contains("SUBSTITUICAO DO CURADOR")),
        ("Interdição", p => p.Contains("INTERDICAO") || p.Contains("CURATELA") || p.Contains("INTERDITAD") || p.Contains("COMPROMISSO DE CURADOR")),
        ("Ausência", p => Regex.IsMatch(p, @"\bAUSENCIA\b") && p.Contains("CURADOR")),
        ("Emancipação", p => p.Contains("EMANCIPA")),
        ("Nulidade do casamento", p => p.Contains("NULIDADE") && p.Contains("CASAMENTO")),
        ("Restabelecimento da sociedade conjugal", p => p.Contains("RESTABELECIMENTO DA SOCIEDADE CONJUGAL") || p.Contains("RESTABELECIMENTO DO CASAMENTO")),
        ("Óbito – foi registrado o óbito de…", p => Regex.IsMatch(p, @"\bOBITO\b|\bFALECI|\bFALECEU\b")),
        ("Divórcio", p => p.Contains("DIVORCI")),
        ("Separação judicial", p => Regex.IsMatch(p, @"\bSEPARACAO (JUDICIAL|CONSENSUAL|LITIGIOSA)")),
        ("Transcrição de casamento no estrangeiro", p => p.Contains("TRANSCRICAO") && p.Contains("CASAMENTO") && Regex.IsMatch(p, "ESTRANGEIRO|EXTERIOR|CONSUL")),
        ("Retificação do nome da contraente", p => p.Contains("RETIFICA") && p.Contains("CASAMENTO")),
        ("Alteração de sobrenome", p => Regex.IsMatch(p, @"(ALTERACAO|INCLUSAO|EXCLUSAO) D[OE]S? SOBRENOME") && p.Contains("CASAMENTO")),
        ("União estável – termo declaratório", p => p.Contains("UNIAO ESTAVEL")),
        ("CPF (Provimento 63/2017)", p => p.Contains("CPF") && Regex.IsMatch(p, @"PROVIMENTO\s*(N\S*\s*)?63|AVERBA\S*\s+(DO\s+)?(NUMERO\s+DO\s+)?CPF|INCLUSAO\s+DO\s+CPF")),
        ("Casamento", p => Regex.IsMatch(p, @"CASAMENTO|CASARAM|CASOU-SE|CONTRAENTE|MATRIMONIO|NUBENTE")),
    ];

    /// <summary>Descobre o tipo de comunicado e preenche os campos que conseguir.</summary>
    /// <param name="modelos">Modelos disponíveis (os do cartório e os criados no programa).</param>
    public static SugestaoComunicado Extrair(string texto, IReadOnlyList<ModeloComunicado> modelos, DateTime hoje, DadosMandado? mandado = null)
    {
        var t = Normalizar(texto);
        var plano = SemAcento(t).ToUpperInvariant();
        var crc = LerCrc(t);
        var nomeModelo = (crc is not null ? ModeloCrc(crc) : null) ?? Tipos.FirstOrDefault(x => x.Regra(plano)).Modelo ?? "Texto livre";
        var modelo = modelos.FirstOrDefault(m => m.Nome == nomeModelo) ?? modelos.First(m => m.Nome == "Texto livre");

        var v = new Dictionary<string, string>();
        var campos = modelo.Campos.Select(c => c.Nome).ToHashSet();
        void Por(string campo, string? valor)
        {
            if (!campos.Contains(campo) || string.IsNullOrWhiteSpace(valor)) return;
            if (v.TryGetValue(campo, out var atual) && atual.Length > 0) return;
            v[campo] = valor.Trim();
        }

        // Comunicação da CRC Nacional: formato conhecido, os dados dela vêm primeiro
        if (crc is not null) PreencherCrc(crc, modelo.Nome, Por);

        // ---- Específicos de cada tipo ----
        switch (modelo.Nome)
        {
            case "Óbito – foi registrado o óbito de…":
            {
                Por("Falecido(a)", Rotulo(t, @"nome\s+d[oa]\s+falecid[oa]|falecid[oa]|de\s+cujus") ?? NomeApos(t, @"[óo]bito\s+de|falecimento\s+de|falecid[oa]\s*:?|de\s+cujus"));
                Por("Data do óbito", DataApos(t, @"data\s+d[oe]\s+(?:[óo]bito|falecimento)|faleceu\s+(?:em|aos|no\s+dia)|falecid[oa]\s+(?:em|aos)|ocorrido\s+(?:em|aos|no\s+dia)|[óo]bito\s+ocorrido"));
                Por("Data do registro", DataApos(t, @"data\s+d[oe]\s+registro|data\s+da\s+lavratura|registrad[oa]\s+(?:em|aos)|lavrad[oa]\s+(?:em|aos)"));
                break;
            }
            case "Casamento":
            {
                var par = Par(t, @"casamento\s+(?:de|entre)|contraentes?|c[ôo]njuges|nubentes|casal");
                var c1 = Rotulo(t, @"(?:1[º°o]?|primeir[oa])\s*(?:contraente|c[ôo]njuge)|contraente\s*1|c[ôo]njuge\s*1|nome\s+do\s+contraente|noivo") ?? par?.A;
                var c2 = Rotulo(t, @"(?:2[º°o]?|segund[oa])\s*(?:contraente|c[ôo]njuge)|contraente\s*2|c[ôo]njuge\s*2|nome\s+da\s+contraente|noiva") ?? par?.B;
                Por("Registrado(a)", c1);
                Por("Cônjuge", c2);
                Por("Data do casamento", DataApos(t, @"data\s+(?:do|da)\s+(?:casamento|celebra[çc][ãa]o)|casaram(?:-se)?\s+(?:em|aos|no\s+dia)|casou-se\s+(?:em|aos)|celebrad[oa]\s+(?:em|aos)|realizad[oa]\s+(?:em|aos)|contra[íi]ram\s+(?:matrim[ôo]nio|casamento)\s+(?:em|aos)")
                    ?? DataAntes(t, @"foi\s+(?:celebrado|realizado)\s+o\s+casamento|(?:se\s+)?casaram|casou-se|contra[íi]ram\s+(?:matrim[ôo]nio|casamento)"));
                Por("Contraente passou a assinar", NovoNome(t));
                Por("Data do registro", DataApos(t, @"data\s+d[oe]\s+registro|registrad[oa]\s+(?:em|aos)|lavrad[oa]\s+(?:em|aos)"));
                break;
            }
            case "Divórcio":
            case "Separação judicial":
            case "Restabelecimento da sociedade conjugal":
            case "Nulidade do casamento":
            {
                var proprio = Par(t, @"div[óo]rcio\s+(?:do\s+casal|de|entre)|casal|c[ôo]njuges|requerentes|partes|separa[çc][ãa]o\s+(?:do\s+casal|de)");
                var partes = (mandado?.Partes ?? []).Select(p => Completar(p, t)).ToList();
                var par = partes.Count >= 2 ? (A: partes[0], B: partes[1]) : proprio;
                Por("Cônjuge 1", par?.A);
                Por("Cônjuge 2", par?.B);
                var (opcao, novo) = SituacaoDoNome(plano, t, mandado);
                Por("Nomes", opcao);
                Por("Nome que passou a assinar", novo);
                Por("Nome de solteira", novo);
                Por("Data da averbação", DataApos(t, @"averbad[oa]\s+(?:em|aos)|data\s+da\s+averba[çc][ãa]o|averba[çc][ãa]o\s+(?:feita|realizada)\s+(?:em|aos)"));
                Por("Data da sentença", DataApos(t, @"senten[çc]a\s+(?:proferida|datada|prolatada)?\s*(?:em|aos|de)"));
                Por("Nº do processo", mandado?.Processo);
                Por("Livro", mandado?.Livro is { Length: > 0 } l ? FormatarLivro(l) : null);
                Por("Folha", mandado?.Folha);
                Por("Termo", mandado?.Termo?.Replace(".", ""));
                Por("Cartório", mandado?.Cartorio);
                break;
            }
            case "Interdição":
            case "Substituição de curador":
            {
                // O que o extrator acha tem preferência; os dados da Conferência só completam
                var interditado = Rotulo(t, @"interditad[oa]|interditand[oa]|curatelad[oa]")
                      ?? NomeApos(t, @"interdi[çc][ãa]o\s+de|curatela\s+de|em\s+face\s+de|encargo\s+de\s+curador[a]?(?:\(a\))?\s+de|curador[a]?(?:\(a\))?\s+de")
                      ?? NuloSeVazio(mandado?.Interditado);
                var curador = Rotulo(t, @"curador[a]?(?:\(a\))?")
                      ?? NomeApos(t, @"nome(?:io|ado|ada|ando)\s+(?:como\s+)?(?:(?:seu|sua)\s+)?curador[a]?(?:\(a\))?(?:\s+(?:definitiv[oa]|provis[óo]ri[oa]))?(?:\s+(?:o|a)\b)?(?:\s+(?:requerente|autor[a]?)\b)?|compareceu|curador[a]?(?:\(a\))?\s+(?:definitiv[oa]\s+)?(?:(?:o|a|o\s+sr\.?|a\s+sra\.?)\s+)?(?=[A-ZÀ-Ý]{2})")
                      ?? NuloSeVazio(mandado?.Curador);
                if (curador is not null && interditado is not null && curador == interditado)
                    interditado = NuloSeVazio(mandado?.Interditado) is { } outro && outro != curador ? outro : null;
                Por("Interditado(a)", interditado);
                Por("Curador(a)", curador);
                Por("Novo curador(a)", curador);
                if (curador is { Length: > 0 })
                    Por("Nomeação", PareceFeminino(t, curador) ? "foi nomeada curadora" : "foi nomeado curador");
                Por("Data da sentença", DataApos(t, @"senten[çc]a\s+(?:com\s+for[çc]a\s+de\s+mandado\s+)?(?:proferida|datada|prolatada)?\s*(?:em|aos|de)") ?? DataPorExtensoFinal(t));
                // só a data do registro da própria interdição (não a da certidão de nascimento anexada)
                Por("Data do registro", DataApos(t, @"(?:interdi[çc][ãa]o|curatela)[^.\n]{0,60}?registrad[oa]\s+(?:em|aos)|registrad[oa]\s+a\s+(?:interdi[çc][ãa]o|curatela)[^.\n]{0,60}?\s(?:em|aos)"));
                Por("Data da averbação", DataApos(t, @"averbad[oa]\s+(?:em|aos)|data\s+da\s+averba[çc][ãa]o"));
                Por("Juiz", Juizo(t));
                break;
            }
            case "CPF (Provimento 63/2017)":
            {
                Por("Data", DataApos(t, @"\bem\b|data") ?? hoje.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                Por("Termo de", plano.Contains("TERMO DE CASAMENTO") || plano.Contains("ASSENTO DE CASAMENTO") ? "casamento" : "nascimento");
                break;
            }
            case "União estável – termo declaratório":
            case "Conversão de união estável em casamento":
            case "Dissolução de união estável":
            {
                var par = Par(t, @"uni[ãa]o\s+est[áa]vel\s+(?:de|entre|do\s+casal)|companheir[oa]s|conviventes|casamento\s+de|casal|requerentes");
                Por("Companheiro(a) 1", Rotulo(t, @"(?:1[º°o]?|primeir[oa])\s*(?:companheir[oa]|convivente)|companheir[oa]\s*1|convivente\s*1") ?? par?.A);
                Por("Companheiro(a) 2", Rotulo(t, @"(?:2[º°o]?|segund[oa])\s*(?:companheir[oa]|convivente)|companheir[oa]\s*2|convivente\s*2") ?? par?.B);
                Por("Contraente passou a assinar", NovoNome(t));
                Por("Passou a assinar", NovoNome(t));
                Por("Data da dissolução", DataApos(t, @"dissolvid[oa]\s+(?:em|aos)|data\s+da\s+dissolu[çc][ãa]o"));
                Por("Data de início da união", DataApos(t, @"in[íi]cio\s+da\s+uni[ãa]o(?:\s+est[áa]vel)?\s+(?:em|aos|a\s+partir\s+de)|desde"));
                Por("Data", DataApos(t, @"registrad[oa]\s+(?:em|aos)|lavrad[oa]\s+(?:em|aos)|realizad[oa]\s+(?:em|aos)|data\s+d[oe]\s+registro"));
                break;
            }
            case "Emancipação":
            {
                Por("Data da escritura", DataApos(t, @"escritura\s+p[úu]blica\s+(?:lavrada\s+)?(?:em|aos)|lavrad[oa]\s+(?:em|aos)"));
                break;
            }
        }

        // ---- Comuns a todos ----
        var lft = MelhorLft(t, plano, modelo.Nome);
        if (lft is not null)
        {
            Por("Livro", lft.Value.Livro);
            Por("Folha", lft.Value.Folha);
            Por("Termo", lft.Value.Termo);
        }
        if (!v.ContainsKey("Cartório")) Por("Cartório", Cartorio(t));
        Por("CPF", Cpf(t));
        Por("Nº do processo", Processo(t));
        Por("Data do comunicado", hoje.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));

        // Campos de nome que sobraram: usa o primeiro par de nomes do documento
        var camposNome = modelo.Campos.Where(c => c.Tipo == TipoCampo.Texto && c.Opcoes.Count == 0 && EhCampoDeNome(c.Nome) && !v.ContainsKey(c.Nome)).ToList();
        if (camposNome.Count > 0)
        {
            var nomes = Nomes(t).Where(n => !v.Values.Contains(n)).Take(camposNome.Count).ToList();
            for (var i = 0; i < nomes.Count; i++) Por(camposNome[i].Nome, nomes[i]);
        }

        if (modelo.Nome == "Texto livre") v["Texto"] = crc is null ? "" : crc.Corpo;
        return new SugestaoComunicado(modelo.Nome, v) { Observacao = crc is null ? "" : ResumoCrc(crc) };
    }

    private static string? NuloSeVazio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>O OCR às vezes perde o começo do nome ("CARLOS DA SILVA" de "JOÃO CARLOS DA SILVA"):
    /// usa a forma mais longa do mesmo nome que aparece no texto.</summary>
    private static string Completar(string nome, string t)
    {
        var maior = Nomes(t).Where(n => n.Length > nome.Length && n.EndsWith(" " + nome, StringComparison.OrdinalIgnoreCase))
                            .OrderBy(n => n.Length).FirstOrDefault();
        return maior ?? nome;
    }

    private static bool EhCampoDeNome(string campo) =>
        Regex.IsMatch(campo, @"^(C[ôo]njuge|Companheiro|Registrado|Falecido|Interditado|Ausente|Curador|Novo curador|Nome( \d)?$|Nome anterior)", Op);

    // ---------- Texto ----------

    public static string Normalizar(string texto)
    {
        var t = (texto ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace('\f', '\n').Replace(' ', ' ');
        t = Regex.Replace(t, @"(\p{L})-\n(\p{Ll})", "$1$2");      // palavra quebrada no fim da linha
        t = Regex.Replace(t, @"[ \t]+", " ");
        return t;
    }

    public static string SemAcento(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    // ---------- Datas ----------

    private static readonly string[] Meses = ["janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];
    private static readonly Regex RxData = new(
        @"\b(?<d>\d{1,2})\s*[/.\-]\s*(?<m>\d{1,2})\s*[/.\-]\s*(?<a>\d{4}|\d{2})\b|\b(?<d2>\d{1,2})[º°o]?\s+de\s+(?<mes>janeiro|fevereiro|mar[çc]o|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro)\s+de\s+(?<a2>\d{4})\b",
        Op | RegexOptions.Compiled);

    private static string? DataDe(Match m)
    {
        int d, mes, a;
        if (m.Groups["d"].Success)
        {
            d = int.Parse(m.Groups["d"].Value); mes = int.Parse(m.Groups["m"].Value);
            a = int.Parse(m.Groups["a"].Value); if (a < 100) a += a > 50 ? 1900 : 2000;
        }
        else
        {
            d = int.Parse(m.Groups["d2"].Value);
            mes = Array.FindIndex(Meses, x => SemAcento(x).Equals(SemAcento(m.Groups["mes"].Value), StringComparison.OrdinalIgnoreCase)) + 1;
            a = int.Parse(m.Groups["a2"].Value);
        }
        if (d is < 1 or > 31 || mes is < 1 or > 12 || a is < 1900 or > 2100) return null;
        return $"{d:00}/{mes:00}/{a}";
    }

    /// <summary>Primeira data que aparece logo depois de alguma das expressões.</summary>
    public static string? DataApos(string t, string expressao, int janela = 90)
    {
        foreach (Match k in Regex.Matches(t, expressao, Op))
        {
            var trecho = t.Substring(k.Index + k.Length, Math.Min(janela, t.Length - k.Index - k.Length));
            var m = RxData.Match(trecho);
            if (m.Success && DataDe(m) is { } data) return data;
        }
        return null;
    }

    /// <summary>Última data que aparece logo antes de alguma das expressões.</summary>
    public static string? DataAntes(string t, string expressao, int janela = 60)
    {
        foreach (Match k in Regex.Matches(t, expressao, Op))
        {
            var inicio = Math.Max(0, k.Index - janela);
            var m = RxData.Matches(t.Substring(inicio, k.Index - inicio)).LastOrDefault();
            if (m is not null && DataDe(m) is { } data) return data;
        }
        return null;
    }

    /// <summary>"Betim, 12 de março de 2025." no fim de uma decisão.</summary>
    private static string? DataPorExtensoFinal(string t)
    {
        // só a data que fecha a sentença (não a de uma certidão anexada)
        var inicio = Regex.Match(t, @"^\s*SENTEN[ÇC]A\s*$", RegexOptions.Multiline);
        if (!inicio.Success) return null;
        t = t[inicio.Index..];
        var m = Regex.Matches(t, @"[A-ZÀ-Ý][a-zà-ÿ]+(?:\s+[A-ZÀ-Ýa-zà-ÿ]+){0,3}\s*[,/-]\s*(?:MG\s*,\s*)?(\d{1,2}[º°o]?\s+de\s+\p{L}+\s+de\s+\d{4})", Op).FirstOrDefault();
        return m is null ? null : RxData.Match(m.Groups[1].Value) is { Success: true } d ? DataDe(d) : null;
    }

    // ---------- Nomes ----------

    private static readonly Regex RxNome = new(
        @"\b[A-ZÀ-ÖØ-Ý][A-ZÀ-ÖØ-Ý']+(?:[ ]+(?:(?:D[AEO]S?|DI|DU|E)[ ]+)?[A-ZÀ-ÖØ-Ý][A-ZÀ-ÖØ-Ý']+){1,8}\b", RegexOptions.Compiled);

    private static readonly Regex RxNaoENome = new(
        @"CART[OÓ]RIO|REGISTRO|CIVIL|PESSOAS|NATURAIS|OFICIAL|OF[IÍ]CIO|PODER|JUDICI[AÁ]RIO|TRIBUNAL|ESTADO|MINAS GERAIS|COMARCA|VARA|SENTEN[CÇ]A|MANDADO|AVERBA|CERTID|CERTIFIC|PROCESSO|FAM[IÍ]LIA|JU[IÍ]Z|DIREITO|DIV[OÓ]RCIO|CASAMENTO|NASCIMENTO|[OÓ]BITO|INTERDI|CURATELA|COMUNICA|REP[UÚ]BLICA|FEDERATIVA|BRASIL|MINIST[EÉ]RIO|P[UÚ]BLICO|DEFENSORIA|SECRETARIA|DOCUMENTO|ASSINAD|LIVRO|FOLHA|TERMO|MATR[IÍ]CULA|SERVENTIA|TABELI|NOTAS|DISTRITO|SUBDISTRITO|UNI[AÃ]O EST[AÁ]VEL|ESCRITURA|PROVIMENTO|CORREGEDORIA|CONSELHO|NACIONAL|JUSTI[CÇ]A|CEJUSC|ARPEN|CRC|CENTRAL|ELETR[OÔ]NIC|AVENIDA|RUA |BAIRRO|CENTRO|CEP|TELEFONE|E-MAIL|EMAIL|SISTEMA|DADOS|NOME|DATA|LOCAL|FILIA[CÇ][AÃ]O|SEXO|NATURALIDADE|NACIONALIDADE|ESTADO CIVIL|PROFISS|BRASILEIR|SOLTEIR|CASAD[OA]|VI[UÚ]V|DIVORCIAD|MASCULINO|FEMININO|HOMOLOG|DECRET|INTIME|PUBLIQUE|CUMPRA|ARQUIVE",
        RegexOptions.Compiled);

    private static string LimparNome(string nome) => Regex.Replace(nome.Trim(), @"\s+", " ").TrimEnd(',', '.', ';', ':');

    private static bool PareceNome(string nome) =>
        !RxNaoENome.IsMatch(nome) && nome.Split(' ').Count(p => p.Length > 2) >= 2 && nome.Length <= 90;

    /// <summary>Nomes em maiúsculas, na ordem em que aparecem (sem repetir).</summary>
    public static IReadOnlyList<string> Nomes(string t) =>
        RxNome.Matches(t).Select(m => LimparNome(m.Value)).Select(n => Regex.Replace(n, @"\s+E$", ""))
            .Where(PareceNome).Distinct().ToList();

    /// <summary>Primeiro nome (em maiúsculas) logo depois da expressão.</summary>
    private static string? NomeApos(string t, string expressao, int janela = 140)
    {
        foreach (Match k in Regex.Matches(t, expressao, Op))
        {
            var trecho = t.Substring(k.Index + k.Length, Math.Min(janela, t.Length - k.Index - k.Length));
            // nome logo no início (depois de ":" ou artigo), sem pular para outra frase
            var m = Regex.Match(trecho, @"^[\s:,\-–]*(?:(?:o|a|do|da|de|sr\.?|sra\.?|senhor[a]?)\s+)?(" + RxNome + ")");
            if (m.Success)
            {
                var nome = Regex.Replace(LimparNome(m.Groups[1].Value), @"\s+E\s+.*$", "");
                if (PareceNome(nome)) return nome;
            }
        }
        return null;
    }

    /// <summary>Valor de um campo de formulário ("Nome do falecido: José da Silva"), em maiúsculas.</summary>
    private static string? Rotulo(string t, string rotulo)
    {
        var m = Regex.Match(t, @"(?:^|\n|\s{2,}|;)\s*(?:" + rotulo + @")\s*(?:\([^)]{0,12}\))?\s*[:\-–]\s*([^\n;]{3,90})", Op);
        if (!m.Success) return null;
        var valor = LimparNome(Regex.Split(m.Groups[1].Value, @"\s{2,}|,\s*(?:CPF|RG|nascid|brasileir|filh)", Op)[0]);
        return Regex.IsMatch(valor, @"^[\p{L}' .\-]+$") && PareceNome(valor.ToUpperInvariant()) ? valor.ToUpperInvariant() : null;
    }

    /// <summary>Par "FULANO e BELTRANA" (de preferência logo depois de uma das expressões).</summary>
    private static (string A, string B)? Par(string t, string expressao)
    {
        var rx = new Regex("(" + RxNome + @")\s*,?\s+(?:e|E)\s+(" + RxNome + ")");
        foreach (Match k in Regex.Matches(t, expressao, Op))
        {
            var trecho = t.Substring(k.Index + k.Length, Math.Min(220, t.Length - k.Index - k.Length));
            var m = rx.Match(trecho);
            if (m.Success && m.Index < 60 && !EhFiliacao(t, k.Index + k.Length + m.Index)
                && PareceNome(LimparNome(m.Groups[1].Value)) && PareceNome(LimparNome(m.Groups[2].Value)))
                return (LimparNome(m.Groups[1].Value), LimparNome(m.Groups[2].Value));
        }
        foreach (Match m in rx.Matches(t))
        {
            string a = LimparNome(m.Groups[1].Value), b = LimparNome(m.Groups[2].Value);
            if (PareceNome(a) && PareceNome(b) && !EhFiliacao(t, m.Index)) return (a, b);
        }
        return null;
    }

    /// <summary>"filha de ANTONIO ADÃO DOS SANTOS e CONCEIÇÃO …": são os pais, não o casal.</summary>
    private static bool EhFiliacao(string t, int inicio)
    {
        var antes = t.Substring(Math.Max(0, inicio - 80), Math.Min(80, inicio));
        return Regex.IsMatch(antes, @"(?:filh[oa]s?|pais|genitores|neto|neta)\s*(?:de|d[oa]s?|:)?\s*(?:[A-ZÀ-Ý'][A-ZÀ-Ý']*\s*){0,6}$", Op);
    }

    private static string? NovoNome(string t) =>
        NomeApos(t, @"passou\s+a\s+(?:assinar|usar|chamar-se|adotar)(?:\s+o\s+nome(?:\s+de)?)?|passando\s+(?:a\s+contraente\s+|o\s+contraente\s+)?a\s+(?:assinar|usar|chamar-se)(?:\s+o\s+nome(?:\s+de)?)?|nome\s+(?:adotado|ap[óo]s\s+o\s+casamento|de\s+casad[oa])|voltar[áa]?\s+a\s+(?:usar|assinar)\s+o\s+nome\s+de\s+solteir[oa](?:,?\s*(?:qual\s+seja|ou\s+seja))?|qual\s+seja|ou\s+seja")
        ?? Rotulo(t, @"nome\s+(?:adotado|ap[óo]s\s+o\s+casamento|de\s+casad[oa])|passou\s+a\s+(?:assinar|usar)");

    private static (string? Opcao, string? NovoNome) SituacaoDoNome(string plano, string t, DadosMandado? mandado)
    {
        var novo = mandado?.NomesSolteiro is { Count: > 0 } ns ? ns[0] : null;
        var quem = mandado?.Quem ?? "";
        if (quem == "ambos" || Regex.IsMatch(plano, @"VOLTANDO OS CONJUGES|AMBOS (OS CONJUGES )?VOLTAR"))
            return ("voltando os cônjuges a assinar os nomes de solteiros", mandado?.NomesSolteiro is { Count: >= 2 } d ? $"{d[0]} e {d[1]}" : novo);
        if (quem is "ela" or "ele" || Regex.IsMatch(plano, @"VOLTA\w*\s+A\s+(USAR|ASSINAR)\s+O\s+NOME\s+DE\s+SOLTEIR|RETORNA\w*\s+AO\s+NOME\s+DE\s+SOLTEIR"))
            return ("voltando a contraente a assinar o nome de solteira", novo ?? NovoNome(t));
        if (quem.StartsWith("mantem") || Regex.IsMatch(plano, @"(CONTINUA|MANT\w*|PERMANECE)\w*\s+(A\s+)?(USAR|ASSINAR|COM)\s+O\s+NOME\s+DE\s+CASAD"))
            return ("continuando a contraente assinar o nome de casada", null);
        if (quem == "nenhum" || Regex.IsMatch(plano, @"SEM ALTERACAO (NOS|DOS) NOMES|NAO HOUVE ALTERACAO"))
            return ("sem alteração nos nomes", null);
        return (null, null);
    }

    private static bool PareceFeminino(string t, string nome)
    {
        var i = t.IndexOf(nome, StringComparison.OrdinalIgnoreCase);
        if (i >= 0)
        {
            var antes = SemAcento(t.Substring(Math.Max(0, i - 40), Math.Min(40, i))).ToUpperInvariant();
            if (Regex.IsMatch(antes, @"CURADORA|NOMEADA|A REQUERENTE|SRA\.?")) return true;
            if (Regex.IsMatch(antes, @"CURADOR\b|NOMEADO|O REQUERENTE|SR\.?\b")) return false;
        }
        var prenome = SemAcento(nome.Split(' ')[0]).ToUpperInvariant();
        return prenome.EndsWith('A') && prenome is not ("LUCA" or "JOSHUA" or "NICOLA" or "ANDREA" or "BATISTA");
    }

    private static string? Juizo(string t)
    {
        var m = Regex.Match(t, @"(?:Dr\.?|Dra\.?|Doutor[a]?)\s+([A-ZÀ-Ý][\p{L} .]{5,60}?),?\s+(?:MM\.?\s*)?Ju[íi]z[a]?\s+de\s+Direito[^.\n]{0,120}", Op);
        return m.Success ? Regex.Replace(m.Value.Trim().TrimEnd(',', '.'), @"\s+", " ") : null;
    }

    // ---------- Livro, folha, termo ----------

    private static readonly Regex RxLft = new(
        @"\b(?:livro|L)\s*(?:n[º°o.]*)?\s*[:.]?\s*(?<l>(?:[A-E](?:\s*-?\s*AUX)?\s*-?\s*)?\d{1,5}(?:\s*-?\s*[A-E](?:\s*-?\s*AUX(?:ILIAR)?)?)?)\b[\s,;]*" +
        @"(?:(?:e|,)\s*)?(?:folhas?|fls?\.?|f\.?|F)\s*(?:n[º°o.]*)?\s*[:.]?\s*(?<f>\d{1,4}(?:\s*v(?:erso)?)?)\b[\s,;]*" +
        @"(?:(?:e|,)\s*)?(?:termo|T)\s*(?:n[º°o.]*)?\s*[:.]?\s*(?<t>\d{1,3}(?:\.\d{3})+|\d{1,9})",
        Op | RegexOptions.Compiled);

    public static (string Livro, string Folha, string Termo)? MelhorLft(string t, string plano, string modelo)
    {
        // Livro esperado para o tipo de comunicado: B/B-AUX (casamento), C (óbito), E (interdição, união estável…)
        int[] tipos = modelo switch
        {
            "Óbito – foi registrado o óbito de…" => [4, 5],
            "Interdição" or "Substituição de curador" or "Ausência" or "Emancipação" or "União estável – termo declaratório"
                or "Dissolução de união estável" or "Transcrição de casamento no estrangeiro" => [7],
            "CPF (Provimento 63/2017)" => [1],
            _ => [2, 3],
        };
        var palavra = tipos[0] switch { 4 => "OBITO", 7 => "", 1 => "NASCIMENTO", _ => "CASAMENTO" };

        // 1) Matrícula (32 dígitos com dígitos verificadores certos)
        var matriculas = Regex.Matches(t, @"(?<!\d)(?:\d[\s.\-]?){31}\d(?!\d)").Select(m => Matricula.Ler(m.Value)).OfType<Matricula>().ToList();
        var mat = matriculas.FirstOrDefault(m => tipos.Contains(m.TipoLivro));

        // 2) "Livro …, folha …, termo …" perto da palavra do tipo
        (string, string, string)? melhor = null;
        var pontos = int.MinValue;
        // "Livro B-45, folha 120, termo 15432" e também o jeito da CRC: "livro B número 0101, folhas 183F, termo 0029573"
        var candidatos = RxLft.Matches(t).Select(m => (m, Lft: (Livro: FormatarLivro(m.Groups["l"].Value), Folha: m.Groups["f"].Value.Replace(" ", ""), Termo: m.Groups["t"].Value.Replace(".", ""))))
            .Concat(RxLftCrc.Matches(t).Select(m => (m, Lft: LftDe(m))));
        foreach (var (m, achado) in candidatos)
        {
            var livro = achado.Livro;
            var contexto = SemAcento(t.Substring(Math.Max(0, m.Index - 200), Math.Min(200, m.Index))).ToUpperInvariant();
            var p = 0;
            if (palavra.Length > 0 && contexto.Contains(palavra)) p += 3;
            if (palavra != "NASCIMENTO" && contexto.LastIndexOf("NASCIMENTO") > Math.Max(contexto.LastIndexOf(palavra.Length > 0 ? palavra : "#"), 0)) p -= 2;
            var letra = Regex.Match(livro, @"[A-E](-AUX)?$").Value;
            if (letra.Length > 0) p += LetraCombina(letra, tipos) ? 2 : -3;
            if (p > pontos) { pontos = p; melhor = achado; }
        }

        if (mat is not null && (melhor is null || pontos < 2))
            return ($"{mat.Livro} {mat.LetraLivro}".Trim(), mat.Folha.ToString(), mat.Termo.ToString());
        return melhor;
    }

    private static bool LetraCombina(string letra, int[] tipos) => letra switch
    {
        "A" => tipos.Contains(1),
        "B" or "B-AUX" => tipos.Contains(2) || tipos.Contains(3),
        "C" or "C-AUX" => tipos.Contains(4) || tipos.Contains(5),
        "D" => tipos.Contains(6),
        "E" => tipos.Contains(7),
        _ => false,
    };

    /// <summary>"B-45" → "45 B"; "31B-AUX" → "31 B-AUX"; "235 C" fica igual.</summary>
    public static string FormatarLivro(string livro)
    {
        var l = Regex.Replace(livro.ToUpperInvariant(), @"\s+", " ").Trim();
        var numero = Regex.Match(l, @"\d+").Value;
        var letra = Regex.Match(l, @"[A-E](?=\s*-?\s*AUX)|(?<![A-Z])[A-E](?![A-Z])").Value;
        var aux = Regex.IsMatch(l, "AUX");
        if (numero.Length == 0) return l;
        numero = int.Parse(numero).ToString(CultureInfo.InvariantCulture);
        return letra.Length == 0 ? numero : $"{numero} {letra}{(aux ? "-AUX" : "")}";
    }

    // ---------- Outros ----------

    /// <summary>Cidade/UF do cartório que emitiu o documento (o primeiro citado).</summary>
    public static string? Cartorio(string t)
    {
        var m = Regex.Match(t,
            @"(?i:Cart[óo]rio|Of[íi]cio|Servi[çc]o\s+Registral|Registro\s+Civil\s+das\s+Pessoas\s+Naturais|Oficial\s+(?:do\s+)?Registro\s+Civil)[^\n]{0,80}?\b(?i:d[aeo]s?|em)\s+(?<c>(?:Distrito\s+(?:d[aeo]\s+)?|Subdistrito\s+(?:d[aeo]\s+)?)?[A-ZÀ-Ý][\p{L}']+(?:\s+(?:(?i:d[aeo]s?)\s+)?[A-ZÀ-Ý][\p{L}']+){0,3})\s*(?:[/\-–,]\s*|\s+-\s+|\s+)(?<uf>(?!D[AEO]\b|EM\b|E\b)[A-Z]{2})\b",
            RegexOptions.CultureInvariant);
        for (; m.Success; m = m.NextMatch())
            if (CidadeDoCartorio(m) is { } c) return c;
        return null;
    }

    private static string? CidadeDoCartorio(Match m)
    {
        var cidade = m.Groups["c"].Value.Trim();
        // "Pessoas Naturais de Betim" → "Betim"
        while (RxNaoENome.IsMatch(SemAcento(cidade).ToUpperInvariant()) && Regex.Match(cidade, @"\s(?i:d[aeo]s?)\s") is { Success: true } conector)
            cidade = cidade[(conector.Index + conector.Length)..].Trim();
        if (RxNaoENome.IsMatch(SemAcento(cidade).ToUpperInvariant()) && !cidade.StartsWith("Distrito") && !cidade.StartsWith("Subdistrito")) return null;
        // Betim é este cartório: a etiqueta diz "deste cartório"
        if (SemAcento(cidade).Equals("Betim", StringComparison.OrdinalIgnoreCase) && m.Groups["uf"].Value == "MG") return "deste cartório";
        return $"{Titulo(cidade)}, {m.Groups["uf"].Value}";
    }

    private static string Titulo(string s) =>
        Regex.Replace(CultureInfo.GetCultureInfo("pt-BR").TextInfo.ToTitleCase(s.ToLowerInvariant()), @"\b(D[aeo]s?)\b", x => x.Value.ToLowerInvariant());

    public static string? Cpf(string t)
    {
        foreach (Match m in Regex.Matches(t, @"(?<!\d)(\d{3})[.\s]?(\d{3})[.\s]?(\d{3})[\-\s.]?(\d{2})(?!\d)"))
        {
            var d = string.Concat(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value);
            if (CpfValido(d)) return d;
        }
        return null;
    }

    public static bool CpfValido(string d)
    {
        if (d.Length != 11 || d.Distinct().Count() == 1) return false;
        int Dv(int n) { var s = 0; for (var i = 0; i < n; i++) s += (d[i] - '0') * (n + 1 - i); var r = s * 10 % 11; return r == 10 ? 0 : r; }
        return Dv(9) == d[9] - '0' && Dv(10) == d[10] - '0';
    }

    public static string? Processo(string t)
    {
        var m = Regex.Match(t, @"\b\d{7}\s?-\s?\d{2}\s?\.\s?\d{4}\s?\.\s?\d\s?\.\s?\d{2}\s?\.\s?\d{4}\b");
        return m.Success ? Regex.Replace(m.Value, @"\s", "") : null;
    }
}
