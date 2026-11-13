using System.Text.RegularExpressions;

namespace CertidaoInteiroTeor.Core.Services;

/// <summary>
/// Tratamento de texto feito pelo app (e não pela IA): remoção de barras,
/// normalização em parágrafos e montagem da certidão.
/// </summary>
public static partial class TextFormatter
{
    // Barra "/" ou "//" isolada: precedida por início de linha ou espaço e seguida por espaço ou fim.
    // Assim datas e frações ("12/05/1980", "1/2") não são tocadas.
    [GeneratedRegex(@"(?<=^|[ \t])/{1,2}(?=[ \t]|$)", RegexOptions.Multiline)]
    private static partial Regex BarraIsolada();

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex EspacosRepetidos();

    [GeneratedRegex(@"[ \t]+,")]
    private static partial Regex EspacoAntesDaVirgula();

    [GeneratedRegex(@"^[ \t]+|[ \t]+$", RegexOptions.Multiline)]
    private static partial Regex EspacosNasPontas();

    [GeneratedRegex(@"\r\n|\r")]
    private static partial Regex QuebraDeLinha();

    [GeneratedRegex(@"\n[ \t]*\n\s*")]
    private static partial Regex LinhaEmBranco();

    /// <summary>
    /// Remove " / " e " // ", corrige espaços duplos e troca " , " por ", ".
    /// </summary>
    public static string RemoverBarras(string texto)
    {
        if (string.IsNullOrEmpty(texto)) return texto ?? string.Empty;

        var s = BarraIsolada().Replace(texto, " ");
        s = EspacosRepetidos().Replace(s, " ");
        s = EspacoAntesDaVirgula().Replace(s, ",");
        s = EspacosRepetidos().Replace(s, " ");
        s = EspacosNasPontas().Replace(s, string.Empty);
        return s;
    }

    /// <summary>
    /// Divide o texto em parágrafos (separados por linha em branco) e junta,
    /// dentro de cada parágrafo, as quebras de linha simples com um espaço.
    /// </summary>
    public static IReadOnlyList<string> Paragrafos(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return [];

        var normalizado = QuebraDeLinha().Replace(texto.Trim(), "\n");
        return LinhaEmBranco().Split(normalizado)
            .Select(p => EspacosRepetidos().Replace(p.Replace('\n', ' ').Replace('\t', ' '), " ").Trim())
            .Where(p => p.Length > 0)
            .ToList();
    }

    /// <summary>
    /// Normaliza a resposta da IA: a linha "Livro: X Folha: Y Termo: Z" e o termo
    /// formam um parágrafo; averbações ficam em parágrafos seguintes.
    /// </summary>
    public static string NormalizarTranscricao(string textoBruto) =>
        string.Join(Environment.NewLine + Environment.NewLine, Paragrafos(textoBruto));

    /// <summary>
    /// Monta o texto da DESCRIÇÃO como nos modelos do cartório: UM parágrafo corrido com
    /// abertura, termo, averbações e fechamento.
    /// </summary>
    public static string MontarCertidao(string abertura, string transcricao, string fechamento, bool removerBarras)
    {
        var corpo = string.Join(" ", Paragrafos(transcricao));
        if (removerBarras) corpo = RemoverBarras(corpo);

        var partes = new[] { abertura?.Trim(), corpo.Trim(), fechamento?.Trim() }
            .Where(p => !string.IsNullOrWhiteSpace(p));
        return EspacosRepetidos().Replace(string.Join(" ", partes), " ");
    }
}
