using System.Globalization;
using System.Text.RegularExpressions;

namespace CertidaoInteiroTeor.Core.Etiquetas;

public enum TipoCampo { Texto, Data, Cpf, Cartorio, TextoLongo }

/// <summary>Um campo do formulário, tirado do texto do modelo.</summary>
/// <param name="Opcoes">Sugestões da lista (o usuário também pode digitar outro texto).</param>
/// <param name="Obrigatorio">Campo que aparece fora de [ ]: se ficar vazio, sai "____" no texto.</param>
public sealed record CampoComunicado(string Nome, TipoCampo Tipo, bool Obrigatorio, IReadOnlyList<string> Opcoes, string Dica);

/// <summary>
/// Modelo de comunicado (texto da etiqueta colada à margem do termo).
/// <para>O texto do modelo usa uma marcação simples, para o próprio cartório criar e corrigir modelos:</para>
/// <list type="bullet">
/// <item><c>{Nome do campo}</c> vira um campo do formulário. <c>{Campo|opção 1|opção 2}</c> dá uma lista de sugestões.</item>
/// <item><c>**texto**</c> sai em negrito.</item>
/// <item><c>[trecho]</c> só aparece se os campos dentro dele forem preenchidos;
///       <c>[trecho || outro]</c> usa "outro" quando estiverem vazios.</item>
/// </list>
/// Campos que começam com "Data" aceitam 26092026 e viram 26/09/2026 ("Data do comunicado" já vem com hoje);
/// "CPF" vira 171 271 966-13; "Cartório" vazio vira "deste cartório" e "Belo Horizonte, MG" vira
/// "do Cartório de Belo Horizonte, MG".
/// </summary>
public sealed class ModeloComunicado
{
    private const string Lacuna = "____";
    private static readonly Regex RxCampo = new(@"\{([^{}]+)\}", RegexOptions.Compiled);
    private static readonly Regex RxOpcional = new(@"\[([^\[\]]*)\]", RegexOptions.Compiled);

    public ModeloComunicado(string nome, string texto, bool proprio = false)
    {
        Nome = nome.Trim();
        Texto = texto;
        Proprio = proprio;
        Campos = ExtrairCampos(texto);
    }

    public string Nome { get; }
    public string Texto { get; }
    /// <summary>Criado ou alterado pelo cartório (fica salvo nas configurações).</summary>
    public bool Proprio { get; }
    public IReadOnlyList<CampoComunicado> Campos { get; }

    public override string ToString() => Nome;

    /// <summary>Valor inicial de um campo: "Data do comunicado" já vem com a data de hoje.</summary>
    public static string ValorInicial(CampoComunicado campo, DateTime hoje) =>
        campo.Nome.Equals("Data do comunicado", StringComparison.OrdinalIgnoreCase)
            ? hoje.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            : campo.Opcoes.Count > 0 ? campo.Opcoes[0] : "";

    /// <summary>Monta o texto da etiqueta com os valores digitados (nome do campo → valor).</summary>
    public IReadOnlyList<Trecho> Montar(IReadOnlyDictionary<string, string> valores)
    {
        string Valor(string nome)
        {
            var campo = Campos.FirstOrDefault(c => c.Nome == nome);
            var bruto = valores.TryGetValue(nome, out var v) ? v ?? "" : "";
            if (campo is null) return bruto.Trim();
            // Campo de lista deixado em branco: usa a primeira opção
            if (bruto.Trim().Length == 0 && campo.Opcoes.Count > 0) bruto = campo.Opcoes[0];
            return Formatar(campo, bruto);
        }
        bool Preenchido(string trecho) => RxCampo.Matches(trecho)
            .Select(m => Cabecalho(m.Groups[1].Value).Nome)
            .Where(n => TipoDe(n) != TipoCampo.Cartorio)
            .All(n => Valor(n).Length > 0);

        // 1) Trechos opcionais [ ... || ... ]
        var texto = RxOpcional.Replace(Texto, m =>
        {
            var partes = m.Groups[1].Value.Split("||", 2);
            return Preenchido(partes[0]) ? partes[0] : partes.Length > 1 ? partes[1] : "";
        });
        // 2) Campos
        texto = RxCampo.Replace(texto, m =>
        {
            var nome = Cabecalho(m.Groups[1].Value).Nome;
            var v = Valor(nome);
            if (v.Length == 0 && TipoDe(nome) != TipoCampo.Cartorio) return Lacuna;
            return v;
        });
        // 3) Espaços que sobram quando um trecho opcional some
        texto = Regex.Replace(texto, @"[ \t]{2,}", " ");
        texto = Regex.Replace(texto, @" +([,.;:])", "$1");
        return Marcacao.Ler(texto.Trim());
    }

    private static string Formatar(CampoComunicado campo, string valor)
    {
        if (campo.Tipo == TipoCampo.TextoLongo) return valor.Trim();
        var v = Regex.Replace(valor.Replace("*", ""), @"\s+", " ").Trim();
        return campo.Tipo switch
        {
            TipoCampo.Data => FormatarData(v),
            TipoCampo.Cpf => FormatarCpf(v),
            TipoCampo.Cartorio => FraseCartorio(v),
            _ => v,
        };
    }

    // ---------- Leitura do texto do modelo ----------

    private static (string Nome, IReadOnlyList<string> Opcoes) Cabecalho(string conteudo)
    {
        var partes = conteudo.Split('|').Select(p => p.Trim()).ToArray();
        return (partes[0], partes.Skip(1).Where(p => p.Length > 0).ToArray());
    }

    private static TipoCampo TipoDe(string nome)
    {
        if (nome.StartsWith("Data", StringComparison.OrdinalIgnoreCase)) return TipoCampo.Data;
        if (nome.Contains("CPF", StringComparison.OrdinalIgnoreCase)) return TipoCampo.Cpf;
        if (nome.StartsWith("Cartório", StringComparison.OrdinalIgnoreCase) && !nome.Contains(" da ")) return TipoCampo.Cartorio;
        if (nome.Equals("Texto", StringComparison.OrdinalIgnoreCase)) return TipoCampo.TextoLongo;
        return TipoCampo.Texto;
    }

    private static string DicaDe(string nome, TipoCampo tipo) => tipo switch
    {
        TipoCampo.Data => "dd/mm/aaaa",
        TipoCampo.Cpf => "Só os números",
        TipoCampo.Cartorio => "Vazio = deste cartório · Ex.: Belo Horizonte, MG",
        TipoCampo.TextoLongo => "Use **assim** para negrito",
        _ => nome switch
        {
            "Livro" => "Ex.: 31 B-AUX",
            _ => "",
        },
    };

    private static List<CampoComunicado> ExtrairCampos(string texto)
    {
        var foraDeColchete = RxOpcional.Replace(texto, "");
        var campos = new List<CampoComunicado>();
        foreach (Match m in RxCampo.Matches(texto))
        {
            var (nome, opcoes) = Cabecalho(m.Groups[1].Value);
            if (nome.Length == 0) continue;
            var existente = campos.FindIndex(c => c.Nome == nome);
            if (existente >= 0)
            {
                if (opcoes.Count > 0 && campos[existente].Opcoes.Count == 0) campos[existente] = campos[existente] with { Opcoes = opcoes };
                continue;
            }
            var tipo = TipoDe(nome);
            var obrigatorio = tipo != TipoCampo.Cartorio &&
                RxCampo.Matches(foraDeColchete).Any(x => Cabecalho(x.Groups[1].Value).Nome == nome);
            campos.Add(new CampoComunicado(nome, tipo, obrigatorio, opcoes, DicaDe(nome, tipo)));
        }
        // A data do comunicado fica sempre por último no formulário
        var data = campos.FindIndex(c => c.Nome.Equals("Data do comunicado", StringComparison.OrdinalIgnoreCase));
        if (data >= 0) { var c = campos[data]; campos.RemoveAt(data); campos.Add(c); }
        return campos;
    }

    // ---------- Formatação dos valores ----------

    /// <summary>"26092026" ou "26/9/26" → "26/09/2026". Outros textos ficam como foram digitados.</summary>
    public static string FormatarData(string valor)
    {
        var v = valor.Trim();
        if (Regex.IsMatch(v, @"^\d{8}$")) return $"{v[..2]}/{v[2..4]}/{v[4..]}";
        var m = Regex.Match(v, @"^(\d{1,2})[/.\-](\d{1,2})[/.\-](\d{2}|\d{4})$");
        if (!m.Success) return v;
        var ano = m.Groups[3].Value.Length == 2 ? "20" + m.Groups[3].Value : m.Groups[3].Value;
        return $"{int.Parse(m.Groups[1].Value):00}/{int.Parse(m.Groups[2].Value):00}/{ano}";
    }

    /// <summary>11 dígitos → "171 271 966-13" (como no modelo do cartório).</summary>
    public static string FormatarCpf(string valor)
    {
        var d = Regex.Replace(valor, @"\D", "");
        return d.Length == 11 ? $"{d[..3]} {d[3..6]} {d[6..9]}-{d[9..]}" : valor.Trim();
    }

    /// <summary>Vazio → "deste cartório"; "Belo Horizonte, MG" → "do Cartório de Belo Horizonte, MG".</summary>
    public static string FraseCartorio(string valor)
    {
        var v = valor.Trim().TrimEnd('.').Trim();
        if (v.Length == 0 || v.Equals("deste cartório", StringComparison.OrdinalIgnoreCase)) return "deste cartório";
        if (Regex.IsMatch(v, @"^(do|da|no|na|deste|desta)\s", RegexOptions.IgnoreCase)) return v;
        if (Regex.IsMatch(v, @"^cart[óo]rio\b", RegexOptions.IgnoreCase)) return "do " + v;
        return "do Cartório de " + v;
    }

    // ---------- Modelos do cartório (tirados do arquivo "comunicados_modelo") ----------

    private const string Lft = "L: {Livro} F: {Folha} T: {Termo} {Cartório}";
    private const string Juizo = "Juízo|MM. Juiz de Direito da 2ª Vara de Família, Sucessões e Ausências desta Comarca de Betim, MG|MM. Juiz de Direito da 1ª Vara de Família, Sucessões e Ausências desta Comarca de Betim, MG|MM. Juiz de Direito do CEJUSC desta Comarca de Betim, MG";

    public static IReadOnlyList<ModeloComunicado> Padrao { get; } =
    [
        new("Casamento",
            "Em {Data do casamento}, **{Registrado(a)}** casou-se com: **{Cônjuge}**, " +
            "[passando a contraente a assinar: **{Contraente passou a assinar}**, || sem alteração nos nomes, ]" +
            $"conforme {Lft}[, registrado aos {{Data do registro}}]. **{{Data do comunicado}}**"),

        new("Casamento – os dois mudaram o nome",
            "Em {Data do casamento}, **{Registrado(a)}** casou-se com: **{Cônjuge}**, passando os contraentes a assinarem: " +
            $"**{{Novo nome do registrado(a)}}** e **{{Novo nome do cônjuge}}**, conforme {Lft}[, registrado aos {{Data do registro}}]. **{{Data do comunicado}}**"),

        new("Óbito – foi registrado o óbito de…",
            "Aos {Data do registro}, foi registrado o óbito de **{Falecido(a)}**, ocorrido em {Data do óbito} conforme: " +
            "**L: {Livro} F: {Folha} T: {Termo}** {Cartório}. **{Data do comunicado}**"),

        new("Óbito – faleceu aos…",
            $"[**{{Falecido(a)}}**, || O registrado ]faleceu aos {{Data do óbito}} conforme: {Lft}. **{{Data do comunicado}}**"),

        new("CPF (Provimento 63/2017)",
            "Em {Data}, nos termos do provimento nº 63/2017 do CNJ, averbo o CPF nº {CPF}, à margem do termo do {Termo de|nascimento|casamento}.[ {Nº de controle}]"),

        new("Identificação do termo (Nas – L F T)",
            "**{Tipo|Nas|Cas|Ob} – L: {Livro} F: {Folha} T: {Termo} – {Nome}**"),

        new("Divórcio",
            "Aos **{Data da averbação}**, foi averbado à margem do termo de casamento o Divórcio do casal: **{Cônjuge 1} e {Cônjuge 2},** " +
            "{Nomes|sem alteração nos nomes|continuando a contraente assinar o nome de casada|voltando a contraente a assinar o nome de solteira|voltando os cônjuges a assinar os nomes de solteiros}" +
            $"[, ou seja: **{{Nome que passou a assinar}}**], conforme {Lft}. **{{Data do comunicado}}**"),

        new("Divórcio – averbação por mandado",
            "Aos **{Data da averbação}**, de acordo com o mandado extraído do **Processo de Nº {Nº do processo}**, arquivado sob o **nº {Nº do arquivamento}.** " +
            "Procedo a averbação de **DIVÓRCIO** do casal, **{Cônjuge 1} e {Cônjuge 2}.** {Bens|Não constituíram bens.|Não há bens a partilhar.} " +
            $"Sentença proferida pelo {{{Juizo}}}, aos {{Data da sentença}}, Transitado em Julgado aos {{Data do trânsito em julgado}}."),

        new("Separação judicial",
            "Aos **{Data da averbação}**, foi averbado à margem do termo de casamento a Separação Judicial do casal: **{Cônjuge 1} e {Cônjuge 2},** " +
            "{Nomes|continuando a contraente assinar o nome de casada|sem alteração nos nomes|voltando a contraente a assinar o nome de solteira}" +
            $"[, ou seja: **{{Nome que passou a assinar}}**], conforme, {Lft}. {{Data do comunicado}}"),

        new("Restabelecimento da sociedade conjugal",
            "Aos **{Data da averbação}**, averbo o Restabelecimento da Sociedade Conjugal do Casal: **{Cônjuge 1} e {Cônjuge 2},** " +
            "{Nomes|voltando a contraente a assinar o nome de casada|sem alteração nos nomes}[, ou seja: **{Nome que passou a assinar}**], " +
            $"[conforme escritura pública lavrada no {{Cartório da escritura}}, ]conforme {Lft}. **{{Data do comunicado}}**"),

        new("Nulidade do casamento",
            "Aos **{Data da averbação}**, foi averbada a nulidade do casamento do casal: **{Cônjuge 1} e {Cônjuge 2},** " +
            $"conforme sentença datada de {{Data da sentença}}, pelo {{{Juizo}}}" +
            $"[, no qual voltará a assinar o nome de solteira, ou seja: **{{Nome de solteira}}**], conforme {Lft}. {{Data do comunicado}}"),

        new("Alteração de sobrenome",
            "Aos **{Data da averbação}**, foi averbado à margem do termo de casamento, a **alteração de sobrenome da contraente: {Nome anterior},** " +
            "que passou a assinar: **{Novo nome},** conforme alteração feita pelo {Fundamento|Artigo 515-Q, do CNN/CN/CNJ-Extra|Artigo 515-I, Inciso II e Art. 515-L § 2º do Provimento 149/CNJ}, " +
            $"de acordo com {Lft}. {{Data do comunicado}}"),

        new("Exclusão de sobrenomes dos cônjuges",
            "Aos **{Data da averbação}**, foi averbado à margem do termo de casamento, a exclusão dos sobrenomes dos cônjuges **{Sobrenomes excluídos},** " +
            "passando os contraentes a assinarem os nomes anteriores, quais sejam: **{Nome 1} e {Nome 2},** " +
            "de acordo com alteração feita pelo {Fundamento|Artigo 515-I, Inciso II e Art. 515-L § 2º do Provimento 149/CNJ|Artigo 515-Q, do CNN/CN/CNJ-Extra}, " +
            $"conforme {Lft}. {{Data do comunicado}}"),

        new("Retificação do nome da contraente",
            "Aos {Data da averbação}, foi averbado à margem do termo do casamento de **{Cônjuge 1} e {Cônjuge 2},** " +
            $"a retificação do registro para que o nome da contraente passe a constar: **{{Nome retificado}}**, conforme {Lft}. {{Data do comunicado}}"),

        new("Transcrição de casamento no estrangeiro",
            "Aos {Data do registro}, foi registrado no L: {Livro} F: {Folha} T: {Termo} {Cartório}, a transcrição do Casamento ocorrido no estrangeiro de " +
            "**{Cônjuge 1} e {Cônjuge 2},** [passando a contraente a assinar: **{Contraente passou a assinar}.** || sem alteração nos nomes. ]" +
            "Casamento contraído aos {Data do casamento}, em {Local do casamento}. {Data do comunicado}"),

        new("Conversão de união estável em casamento",
            "Em **{Data}**, foi realizada a Conversão da União Estável em Casamento de **{Companheiro(a) 1} e {Companheiro(a) 2},** " +
            "[passando a contraente a assinar: **{Contraente passou a assinar},** || sem alteração dos nomes, ]" +
            "[de acordo com {Decisão / mandado}, ][fazendo constar como data de início da união estável {Data de início da união}, ]" +
            $"conforme: {Lft}. **{{Data do comunicado}}**"),

        new("União estável – termo declaratório",
            "Aos **{Data}** foi feito o registro do termo declaratório de União Estável de **{Companheiro(a) 1} e {Companheiro(a) 2},** " +
            "[passando a assinar: **{Passou a assinar}**|| não houve alteração nos nomes]. **Registrado** sob o " +
            "**Livro {Livro}, Folha {Folha} e Termo {Termo}** {Cartório}. **Betim {Data do comunicado}.[ {Escrevente}]**"),

        new("União estável – escritura pública",
            "Aos **{Data}**, foi lavrado o assento de Contrato de União Estável de: **{Companheiro(a) 1} e {Companheiro(a) 2}**, " +
            "registro lavrado de acordo com Escritura Pública de {Data da escritura} no {Livro e folhas da escritura}, do {Tabelionato}, " +
            $"conforme {Lft}. {{Data do comunicado}}"),

        new("Dissolução de união estável",
            "Aos {Data da averbação} foi averbada a Dissolução da União Estável do casal **{Companheiro(a) 1} e {Companheiro(a) 2},** " +
            "dissolvida em {Data da dissolução}, {Fundamento|conforme sentença proferida pelo MM Juiz de Direito do Cejusc desta Comarca de Betim, MG|nos termos da Escritura Pública}" +
            "[, conforme L: {Livro} F: {Folha} T: {Termo} {Cartório}]. **{Data do comunicado}**"),

        new("Emancipação",
            "**Emancipou-se** por Escritura Pública **lavrada aos {Data da escritura}**, sob L: {Livro da escritura} F: {Folha da escritura} " +
            "do {Tabelionato|1º Ofício de Notas na cidade de Betim, MG|2º Serviço Notarial na cidade de Betim, MG}, " +
            "a qual foi registrada no L: {Livro} F: {Folha} T: {Termo} {Cartório}. {Data do comunicado}"),

        new("Interdição",
            "Aos **{Data do registro}** foi registrada a **interdição** de: **{Interditado(a)},** **sentença proferida** em {Data da sentença} " +
            "pelo {Juiz|Dr. EDUARDO MARQUES LOTT, MM Juiz de Direito da 2ª Vara de Família, Sucessões e Ausência da Comarca de Betim, MG}, " +
            $"{{Nomeação|foi nomeado curador|foi nomeada curadora}}: **{{Curador(a)}},** conforme: {Lft}. **{{Data do comunicado}}**"),

        new("Substituição de curador",
            "**Aos {Data da averbação},** foi averbada a **Substituição de Curador de: {Interditado(a)}** sentença proferida em {Data da sentença} " +
            "pelo {Juiz|Dr. Eduardo Marques Lott, MM Juiz de Direito desta Comarca de Betim, MG}, foi nomeado curador(a) **{Novo curador(a)},** " +
            $"conforme: {Lft}. **{{Data do comunicado}}.**"),

        new("Ausência",
            "Aos **{Data do registro}**, foi registrada a ausência de **{Ausente}**, **sentença proferida,** em {Data da sentença}, " +
            "pelo {Juiz|MM Juiz de Direito da Vara de Família, Sucessões e Ausências desta Comarca de Betim, MG}, " +
            $"foi nomeado(a) curador(a) dos bens do ausente **{{Curador(a)}},** {Lft}. {{Data do comunicado}}"),

        new("Texto livre", "{Texto}"),
    ];

    /// <summary>Modelos do cartório + os criados/alterados no programa (estes substituem os de mesmo nome).</summary>
    public static IReadOnlyList<ModeloComunicado> Combinar(IEnumerable<ModeloSalvo>? proprios)
    {
        var lista = Padrao.ToList();
        foreach (var p in proprios ?? [])
        {
            if (string.IsNullOrWhiteSpace(p.Nome) || string.IsNullOrWhiteSpace(p.Texto)) continue;
            var modelo = new ModeloComunicado(p.Nome, p.Texto, proprio: true);
            var i = lista.FindIndex(m => m.Nome.Equals(modelo.Nome, StringComparison.CurrentCultureIgnoreCase));
            if (i >= 0) lista[i] = modelo;
            else lista.Insert(lista.Count - 1, modelo); // "Texto livre" continua por último
        }
        return lista;
    }

    public static bool EhPadrao(string nome) =>
        Padrao.Any(m => m.Nome.Equals(nome.Trim(), StringComparison.CurrentCultureIgnoreCase));
}

/// <summary>Modelo criado ou alterado pelo cartório, como fica salvo no arquivo de configurações.</summary>
public sealed class ModeloSalvo
{
    public string Nome { get; set; } = "";
    public string Texto { get; set; } = "";
}
