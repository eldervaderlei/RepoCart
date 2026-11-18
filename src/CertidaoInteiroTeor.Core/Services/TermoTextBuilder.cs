using System.Text;
using System.Text.RegularExpressions;
using CertidaoInteiroTeor.Core.Models;

namespace CertidaoInteiroTeor.Core.Services;

/// <summary>
/// Aplica ao resultado do OCR as regras do cartório: ignora selo, matrícula, número da folha e
/// coluna lateral; extrai Livro/Folha/Termo; junta as linhas em um parágrafo corrido e marca
/// como [ilegível] o que o OCR não leu com segurança (nunca "adivinha").
/// </summary>
public static partial class TermoTextBuilder
{
    public const string Ilegivel = "[ilegível]";

    [GeneratedRegex(@"\bLivro\b\.?\s*(?:n[º°o]\.?\s*)?[:\-–]?\s*(\d{1,5}\s?-\s?[A-Z]{1,2}\b|[A-Z]{1,2}\s?-\s?\d{1,5}[A-Z]?|[A-Z]{0,2}\d{1,5}[A-Z]?)", RegexOptions.IgnoreCase)]
    private static partial Regex RegexLivro();

    [GeneratedRegex(@"\b(?:Folhas?|Fls?)\b\.?\s*(?:n[º°o]\.?\s*)?[:\-–]?\s*(\d{1,4}(?:\s?(?:v|vº|verso)\b\.?)?)", RegexOptions.IgnoreCase)]
    private static partial Regex RegexFolha();

    [GeneratedRegex(@"\bTermo\b\.?\s*(?:n[º°o]\.?\s*)?[:\-–]?\s*(\d{1,7})", RegexOptions.IgnoreCase)]
    private static partial Regex RegexTermo();

    [GeneratedRegex(@"\bmatr[ií]cula\b", RegexOptions.IgnoreCase)]
    private static partial Regex RegexMatricula();

    [GeneratedRegex(@"\bselo\b.{0,6}\beletr[oô]nico\b|\bselo\s+de\s+fiscaliza|eletr[oô]nic[oa]?\s*:|\bc[oó]d\.?\s?seg", RegexOptions.IgnoreCase)]
    private static partial Regex RegexSelo();

    [GeneratedRegex(@"^[\W\d_]*$")]
    private static partial Regex SoNumerosOuSimbolos();

    [GeneratedRegex(@"^/{1,2}$|^[,.;:]$")]
    private static partial Regex TokenDeMarcacao();

    public static TermoLido Montar(IEnumerable<OcrLinha> linhasTermo, IEnumerable<IEnumerable<OcrLinha>>? areasAverbacao,
        float confiancaMinima, bool filtrarColunaPrincipal)
    {
        // Os limites da coluna são calculados com as linhas como o OCR as segmentou (antes de juntar
        // pedaços na mesma altura), para que a página vizinha não "alargue" a coluna principal.
        var todos = linhasTermo.ToList();
        var (livro, folha, termo, matricula) = ExtrairLivroFolhaTermo(todos); // antes do filtro: inclui o nº na vertical
        var verticais = todos.Where(l => l.Vertical).ToList();
        var segmentos = todos.Where(l => !l.Vertical).ToList();
        if (filtrarColunaPrincipal) segmentos = FiltrarColunaPrincipal(segmentos);
        var linhas = OrdenarEmLinhasDeLeitura(segmentos);

        // O termo começa no cabeçalho "Livro ... Folha ... Termo ...": o que está acima dele na foto
        // (teclado, mesa, número da folha) não faz parte do termo.
        var iCabecalho = linhas.FindIndex(l => ContarChaves(l.Texto) >= 2);
        // Cabeçalho só no começo da página (no meio do texto é citação de outro registro).
        if (iCabecalho > Math.Max(6, linhas.Count / 4) && !RotuloComDoisPontos().IsMatch(linhas[iCabecalho].Texto)) iCabecalho = -1;
        if (iCabecalho > 0) linhas = linhas.Skip(iCabecalho).ToList();

        var ilegiveis = 0;
        var corpoLinhas = new List<string>();
        var limiteCabecalho = Math.Max(6, linhas.Count / 4);
        for (var iLinha = 0; iLinha < linhas.Count; iLinha++)
        {
            var linha = linhas[iLinha];
            var podeSerCabecalho = iLinha <= limiteCabecalho || RotuloComDoisPontos().IsMatch(linha.Texto);
            // Linha do cabeçalho: o "Livro: X Folha: Y Termo: Z" é refeito pelo app, mas o que vem
            // depois do termo (DN, códigos) faz parte do registro e é mantido.
            if (podeSerCabecalho && ContarChaves(linha.Texto) >= 2 && RestoDoCabecalho(linha) is { } resto)
            {
                if (resto.Palavras.Count > 0) corpoLinhas.Add(TextoComIlegiveis(resto, confiancaMinima, ref ilegiveis));
                continue;
            }
            if (LinhaIgnorada(linha, podeSerCabecalho)) continue;
            corpoLinhas.Add(AcabamentoTexto.Linha(TextoComIlegiveis(linha, confiancaMinima, ref ilegiveis)));
        }

        var averbacoes = new List<string>();
        if (verticais.Count > 0)
        {
            var anotacao = AcabamentoTexto.Paragrafo(JuntarLinhas(verticais.Where(l => !LinhaIgnorada(l))
                .Select(l => AcabamentoTexto.Linha(TextoComIlegiveis(l, confiancaMinima, ref ilegiveis)))), cortarNoSubscrevo: false);
            if (anotacao.Length > 0) averbacoes.Add(anotacao);
        }
        foreach (var area in areasAverbacao ?? [])
        {
            var linhasArea = OrdenarEmLinhasDeLeitura(area).Where(l => !LinhaIgnorada(l))
                .Select(l => AcabamentoTexto.Linha(TextoComIlegiveis(l, confiancaMinima, ref ilegiveis))).ToList();
            var paragrafo = AcabamentoTexto.Paragrafo(JuntarLinhas(linhasArea), cortarNoSubscrevo: false);
            if (paragrafo.Length > 0) averbacoes.Add(paragrafo);
        }

        return new TermoLido(livro, folha, termo, AcabamentoTexto.Paragrafo(JuntarLinhas(corpoLinhas)), averbacoes, ilegiveis) { Matricula = matricula };
    }

    /// <summary>"Livro: X Folha: Y Termo: Z" — primeira linha do termo transcrito.</summary>
    public static string Cabecalho(string livro, string folha, string termo) =>
        $"Livro: {livro.Trim()} Folha: {folha.Trim()} Termo: {termo.Trim()}";

    /// <summary>Junta cabeçalho, corpo e averbações no texto do parágrafo 2 (e seguintes).</summary>
    public static string MontarTranscricao(string cabecalho, string corpo, IEnumerable<string> averbacoes)
    {
        var sb = new StringBuilder(cabecalho.Trim());
        if (corpo.Trim().Length > 0) sb.Append(' ').Append(corpo.Trim());
        foreach (var a in averbacoes.Where(a => !string.IsNullOrWhiteSpace(a)))
            sb.Append("\n\n").Append(a.Trim());
        return sb.ToString();
    }

    /// <summary>
    /// O OCR às vezes quebra uma mesma linha do livro em pedaços (colunas). Reagrupa os pedaços
    /// que estão na mesma altura e ordena de cima para baixo, da esquerda para a direita.
    /// </summary>
    public static List<OcrLinha> OrdenarEmLinhasDeLeitura(IEnumerable<OcrLinha> segmentos)
    {
        var restantes = segmentos.Where(s => s.Palavras.Count > 0).OrderBy(s => s.Caixa.CentroY).ToList();
        var linhas = new List<List<OcrLinha>>();
        foreach (var seg in restantes)
        {
            var destino = linhas.FirstOrDefault(l => MesmaAltura(l[0].Caixa, seg.Caixa));
            if (destino is null) linhas.Add([seg]); else destino.Add(seg);
        }

        return linhas
            .Select(l => new OcrLinha(l.OrderBy(s => s.Caixa.X).SelectMany(s => s.Palavras).ToList()))
            .OrderBy(l => l.Caixa.Y)
            .ToList();
    }

    private static bool MesmaAltura(Retangulo a, Retangulo b)
    {
        var sobreposicao = Math.Min(a.Base, b.Base) - Math.Max(a.Y, b.Y);
        return sobreposicao > 0.5 * Math.Min(a.Altura, b.Altura);
    }

    /// <summary>
    /// Sem área selecionada, descarta o que fica fora da coluna de texto principal: página
    /// vizinha (à esquerda ou à direita), número da folha no canto e coluna lateral com o número
    /// do termo. A coluna é definida pela margem ESQUERDA (onde as linhas do livro começam) e pela
    /// linha mais comprida que começa nessa margem — as linhas do livro têm tamanhos variados.
    /// </summary>
    public static List<OcrLinha> FiltrarColunaPrincipal(List<OcrLinha> linhas)
    {
        var longas = linhas.Where(l => l.Texto.Length >= 25).ToList();
        if (longas.Count < 3) return linhas;

        var esquerdas = longas.Select(l => (double)l.Caixa.X).OrderBy(v => v).ToList();
        var esquerda = Percentil(esquerdas, 0.5);
        var larguraTipica = Percentil(longas.Select(l => (double)l.Caixa.Largura).OrderBy(v => v).ToList(), 0.5);
        var tolerancia = Math.Max(20, 0.06 * larguraTipica);
        var direita = longas.Where(l => Math.Abs(l.Caixa.X - esquerda) <= tolerancia).Select(l => (double)l.Caixa.Direita).DefaultIfEmpty(esquerda + larguraTipica).Max();
        var margem = 0.04 * (direita - esquerda);

        return linhas
            .Select(l => new OcrLinha(l.Palavras.Where(p => p.Caixa.CentroX >= esquerda - tolerancia && p.Caixa.CentroX <= direita + margem).ToList()))
            .Where(l => l.Palavras.Count > 0)
            .ToList();
    }

    private static double Percentil(List<double> ordenados, double p) =>
        ordenados[(int)Math.Clamp(Math.Round(p * (ordenados.Count - 1)), 0, ordenados.Count - 1)];

    private static int ContarChaves(string texto) =>
        (RegexLivroTolerante().IsMatch(texto) ? 1 : 0) + (RegexFolhaTolerante().IsMatch(texto) ? 1 : 0) + (RegexTermoTolerante().IsMatch(texto) ? 1 : 0);

    /// <summary>Palavras da linha do cabeçalho que vêm depois do número do termo (ex.: "DN: 3054837050-0 AEF 85288").</summary>
    private static OcrLinha? RestoDoCabecalho(OcrLinha linha)
    {
        var p = linha.Palavras;
        for (var i = 0; i < p.Count; i++)
        {
            var junto = string.Join(' ', p.Skip(Math.Max(0, i - 2)).Take(Math.Min(3, i + 1)).Select(w => w.Texto));
            if (RegexTermoTolerante().IsMatch(junto) && p[i].Texto.Any(char.IsDigit))
                return new OcrLinha(p.Skip(i + 1).ToList());
        }
        return null;
    }

    private static bool LinhaIgnorada(OcrLinha linha, bool podeSerCabecalho = true)
    {
        var texto = linha.Texto.Trim();
        if (texto.Length == 0) return true;
        if (RegexMatricula().IsMatch(texto) || RegexSelo().IsMatch(texto) || PareceMatricula(texto)) return true;
        if (AcabamentoTexto.LinhaDeRodape(texto)) return true; // emolumentos, selo de consulta, "RASCUNHO"
        if (SoNumerosOuSimbolos().IsMatch(texto) && !texto.Contains('/')) return true; // nº da folha, nº do termo na vertical

        // Linha de cabeçalho "Livro ... Folha ... Termo ..." (os valores vão para o cabeçalho padronizado).
        var chaves = !podeSerCabecalho ? 0 :
            (RegexLivroTolerante().IsMatch(texto) ? 1 : 0) + (RegexFolhaTolerante().IsMatch(texto) ? 1 : 0) + (RegexTermoTolerante().IsMatch(texto) ? 1 : 0);
        if (chaves >= 2 && texto.Length < 90) return true;
        // Pedaço do cabeçalho lido pela metade ("... Termo: 57357"): curto, com "Livro/Folha/Termo:" e número.
        if (chaves >= 1 && texto.Length < 45 && texto.Contains(':') && texto.Any(char.IsDigit)) return true;

        // Rabisco/rubrica: linha curta e lida com muito pouca confiança.
        if (texto.Length < 15 && linha.ConfiancaMedia < 30) return true;
        return false;
    }

    private static string TextoComIlegiveis(OcrLinha linha, float confiancaMinima, ref int contador)
    {
        var partes = new List<string>();
        foreach (var palavra in linha.Palavras)
        {
            var t = palavra.Texto.Trim();
            if (t.Length == 0) continue;
            var duvidosa = palavra.Confianca < confiancaMinima && !TokenDeMarcacao().IsMatch(t);
            if (duvidosa)
            {
                if (partes.Count > 0 && partes[^1] == Ilegivel) continue; // agrupa trechos seguidos
                partes.Add(Ilegivel);
                contador++;
            }
            else
            {
                partes.Add(t);
            }
        }
        return string.Join(' ', partes);
    }

    /// <summary>Junta as linhas com espaço; palavra hifenizada na quebra de linha é reunida.</summary>
    public static string JuntarLinhas(IEnumerable<string> linhas)
    {
        var sb = new StringBuilder();
        foreach (var bruta in linhas)
        {
            var linha = bruta.Trim();
            if (linha.Length == 0) continue;
            if (sb.Length == 0) { sb.Append(linha); continue; }

            var terminaComHifen = sb.Length > 1 && sb[^1] == '-' && char.IsLetter(sb[^2]);
            if (terminaComHifen && char.IsLower(linha[0])) sb.Length--;   // "decla-" + "rante" = "declarante"
            else if (!terminaComHifen) sb.Append(' ');                    // "Horizonte-" + "MG" = "Horizonte-MG"

            sb.Append(linha);
        }
        return Regex.Replace(sb.ToString(), @"[ \t]{2,}", " ").Replace(Ilegivel + " " + Ilegivel, Ilegivel);
    }

    private static string Extrair(Regex regex, string texto)
    {
        var m = regex.Match(texto);
        return m.Success ? Regex.Replace(m.Groups[1].Value.Trim(), @"\s+", " ").ToUpperInvariant() : string.Empty;
    }

    // ---------- Livro / Folha / Termo ----------

    [GeneratedRegex(@"\b(?:Livro|Livr|Lvro|Livo|Lvo|uvo|ivro)\b\.?\s*(?:n[º°o]\.?\s*)?[:\-–]?\s*(\d{1,5}\s?-\s?[A-Z]{1,2}\b|[A-Z]{1,2}\s?-\s?\d{1,5}[A-Z]?|\d{1,5}[A-Z]?)", RegexOptions.IgnoreCase)]
    private static partial Regex RegexLivroTolerante();

    [GeneratedRegex(@"\b(?:Folhas?|Flha|Folh|olha|Fls?)\b\.?\s*(?:n[º°o]\.?\s*)?[:\-–]?\s*(\d{1,4})", RegexOptions.IgnoreCase)]
    private static partial Regex RegexFolhaTolerante();

    [GeneratedRegex(@"\b(?:Termo|Tero|Temo|Terno|ermo)\b\.?\s*(?:n[º°o]\.?\s*)?[:\-–]?\s*(\d{1,7})", RegexOptions.IgnoreCase)]
    private static partial Regex RegexTermoTolerante();

    /// <summary>Matrícula do registro civil: CNS(6) acervo(2) serviço(2) ano(4) tipo(1) livro(5) folha(3) termo(7) dígito(2).</summary>
    [GeneratedRegex(@"(\d{6})(\d{2})(\d{2})(\d{4})(\d)(\d{5})(\d{3})(\d{7})(\d{2})?")]
    private static partial Regex RegexMatriculaNumeros();

    [GeneratedRegex(@"^\D*(\d{4,7})\D*$")]
    private static partial Regex NumeroSolto();

    /// <summary>
    /// Livro, Folha e Termo aparecem em mais de um lugar da página (linha do cabeçalho, matrícula,
    /// número do termo na vertical). Cada leitura — de cada motor — é um "voto"; o valor só é
    /// preenchido quando há concordância. Sem concordância o campo fica vazio para o escrevente digitar
    /// (é melhor do que preencher um número errado).
    /// </summary>
    [GeneratedRegex(@"\b(?:Livro|Folha|Termo)\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex RotuloComDoisPontos();

    /// <summary>Linha no terço de cima da área lida (onde fica o cabeçalho do termo).</summary>
    private static Func<OcrLinha, bool> NoTopo(IReadOnlyList<OcrLinha> linhas)
    {
        var comCaixa = linhas.Where(l => l.Palavras.Count > 0).ToList();
        if (comCaixa.Count == 0) return _ => true;
        double y0 = comCaixa.Min(l => l.Caixa.Y), y1 = comCaixa.Max(l => l.Caixa.Base);
        return l => l.Palavras.Count == 0 || l.Caixa.CentroY <= y0 + (y1 - y0) * 0.35;
    }

    public static (string Livro, string Folha, string Termo, Matricula? Matricula) ExtrairLivroFolhaTermo(IReadOnlyList<OcrLinha> linhas)
    {
        var livros = new List<string>(); var folhas = new List<string>(); var termos = new List<string>();
        var textos = linhas.SelectMany(l => new[] { l.Texto }.Concat(l.Alternativas)).Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
        // "Livro/Folha/Termo" no meio do texto (ex.: óbito "conforme livro 108, folha 101, termo 26.450")
        // não é o cabeçalho: só valem as linhas do alto da página ou escritas como rótulo ("Livro:").
        var doCabecalho = linhas.Where(NoTopo(linhas)).SelectMany(l => new[] { l.Texto }.Concat(l.Alternativas))
            .Concat(textos.Where(t => RotuloComDoisPontos().IsMatch(t))).ToHashSet();

        foreach (var t in textos)
        {
            if (doCabecalho.Contains(t))
            {
                foreach (Match m in RegexLivroTolerante().Matches(t)) livros.Add(Regex.Replace(m.Groups[1].Value.Trim(), @"\s+", " ").ToUpperInvariant());
                foreach (Match m in RegexFolhaTolerante().Matches(t)) folhas.Add(m.Groups[1].Value);
                foreach (Match m in RegexTermoTolerante().Matches(t)) termos.Add(m.Groups[1].Value);
            }

            if (RegexMatricula().IsMatch(t) || PareceMatricula(t))
            {
                var digitos = new string(t.Where(char.IsDigit).ToArray());
                var mm = RegexMatriculaNumeros().Match(digitos);
                if (mm.Success)
                {
                    livros.Add(int.Parse(mm.Groups[6].Value).ToString());
                    folhas.Add(mm.Groups[7].Value);
                    termos.Add(int.Parse(mm.Groups[8].Value).ToString());
                }
            }
        }

        // Número do termo escrito na vertical (linha só com o número).
        foreach (var l in linhas)
            foreach (var t in new[] { l.Texto }.Concat(l.Alternativas))
                if (NumeroSolto().Match(t.Trim()) is { Success: true } n) termos.Add(n.Groups[1].Value);

        // A matrícula conferida pelos dígitos verificadores é a fonte mais segura.
        var termosLidos = termos.Select(t => int.TryParse(t, out var i) ? i : -1).Where(i => i > 0).ToHashSet();
        var matricula = Matricula.Encontrar(textos.Where(t => PareceMatricula(t) || RegexMatricula().IsMatch(t)), termosLidos);
        if (matricula is not null)
        {
            // Mantém a grafia do cabeçalho do livro ("183 -B", "86") quando o número confere.
            var livroCab = livros.FirstOrDefault(l => ChaveLivro(l) == matricula.Livro.ToString() && l.Any(char.IsLetter));
            var folhaCab = folhas.FirstOrDefault(f => int.TryParse(f, out var n) && n == matricula.Folha);
            return (livroCab ?? $"{matricula.Livro}-{matricula.LetraLivro}",
                    folhaCab ?? matricula.Folha.ToString(),
                    matricula.Termo.ToString(),
                    matricula);
        }

        return (Votar(livros, ChaveLivro), Votar(folhas, v => int.TryParse(v, out var i) ? i.ToString() : v), Votar(termos, v => int.TryParse(v, out var i) ? i.ToString() : v), null);
    }

    /// <summary>Linha com a sequência numérica da matrícula (≥ 30 dígitos), mesmo sem a palavra legível.</summary>
    private static bool PareceMatricula(string texto)
    {
        var digitos = texto.Count(char.IsDigit);
        return digitos >= 30 && digitos >= 0.6 * texto.Count(c => !char.IsWhiteSpace(c));
    }

    private static string ChaveLivro(string v)
    {
        var d = new string(v.Where(char.IsDigit).ToArray());
        return d.Length > 0 ? int.Parse(d).ToString() : v;
    }

    /// <summary>Valor mais votado (pela chave); exibe a grafia mais completa. Empate ou só votos isolados e divergentes → vazio.</summary>
    private static string Votar(List<string> candidatos, Func<string, string> chave)
    {
        if (candidatos.Count == 0) return string.Empty;
        var grupos = candidatos.GroupBy(chave).OrderByDescending(g => g.Count()).ToList();
        if (grupos.Count > 1 && grupos[0].Count() == grupos[1].Count()) return string.Empty;
        if (grupos.Count > 1 && grupos[0].Count() < 2) return string.Empty;
        return grupos[0].OrderByDescending(v => v.Length).ThenBy(v => v).First();
    }
}
