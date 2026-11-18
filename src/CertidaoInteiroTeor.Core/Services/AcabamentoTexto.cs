using System.Text.RegularExpressions;

namespace CertidaoInteiroTeor.Core.Services;

/// <summary>
/// Regras de acabamento da transcrição de inteiro teor, iguais para a leitura local e para as IAs
/// (combinadas com o cartório):
/// - o termo termina em "Eu, Oficial ou (Substituto), subscrevo."; depois disso só vêm assinaturas,
///   carimbos, "Declarante:", "=====" e a linha de emolumentos, que não entram;
/// - não entram: carimbo do escrevente, linha de emolumentos/selo de consulta, "RASCUNHO";
/// - sinais de preenchimento ("=====", "xxx") não são transcritos;
/// - erros típicos do OCR que não mudam o texto do livro são corrigidos ("I/" → "//", "n°" → "nº").
/// </summary>
public static partial class AcabamentoTexto
{
    // "//" lido como "II", "I/I", "I/", "/I", "l/", "ll", "|/"... no fim de uma linha do livro.
    [GeneratedRegex(@"^(?:[Il|/\\]{2,3}|[Il|]/[Il|]?|/[Il|])[.,]?$")]
    private static partial Regex BarraDuplaLida();

    [GeneratedRegex(@"\b([nN]\.?)\s?°")]
    private static partial Regex NumeroOrdinal();

    [GeneratedRegex(@"§\s?(\d+)\s?°")]
    private static partial Regex ParagrafoOrdinal();

    // Sinais de preenchimento: "xxx", "XXX", "×x×" (sozinhos ou grudados depois de pontuação) e "=====".
    [GeneratedRegex(@"(?<=[.,;)\]""'])\s?[xX×]{2,}\b|(?<![\p{L}\d])[xX×]{3,}(?![\p{L}\d])|={2,}")]
    private static partial Regex Preenchimento();

    // Fim do termo: "Eu, Oficial ou (Substituto), subscrevo." (tolerante a erros do OCR).
    [GeneratedRegex(@"\bsubscrev\w{0,2}\.?", RegexOptions.IgnoreCase)]
    private static partial Regex Subscrevo();

    // Nome do carimbo que o OCR grudou antes de "Eu, Oficial" (ex.: "... declarante. // Kátia Eu, Oficial").
    [GeneratedRegex(@"(?<=(?://|\.|/)\s)((?:[A-ZÀ-Ý][\p{L}]*\s){1,4})(?=Eu,?\s+Oficial)")]
    private static partial Regex NomeCarimboAntesDoEu();

    // Carimbo do escrevente/oficial ("Escrevente Substituta", "Escrevente Juramentado"...).
    [GeneratedRegex(@"\s*\b(?:Escrevente|Escrevente\s+Autorizad[ao])\s+(?:Substitut\w*|Juramentad\w*|Autorizad\w*|Subalter\w*|Substit\w*)\b\.?", RegexOptions.IgnoreCase)]
    private static partial Regex CarimboEscrevente();

    // Máquina de escrever: o "e" sai parecido com "a" ("CARLINDO FERREIRA a CENILSA" → "e").
    [GeneratedRegex(@"(?<=\b[A-ZÀ-Ý]{2,}[.,]?\s)a(?=\s[A-ZÀ-Ý]{2,}\b)")]
    private static partial Regex ConjuncaoLidaComoA();

    // "l" ou "I" no meio de números ("(l987)", "1l", "2O26") → algarismo.
    [GeneratedRegex(@"(?<![\p{L}])\(?[\dlIO]{2,}\)?(?![\p{L}])")]
    private static partial Regex NumeroComLetra();

    // Linhas que não fazem parte do termo.
    [GeneratedRegex(@"\bC[oó]d\.?\s?\(|Emolumento|Selo\s+Consulta|Ato\(s\)\s+Praticado|\bRASCUNHO\b|V[ÁA]LIDO\s+APENAS", RegexOptions.IgnoreCase)]
    private static partial Regex Rodape();

    /// <summary>Linha que não faz parte do termo (rodapé de emolumentos, selo de consulta, "RASCUNHO").</summary>
    public static bool LinhaDeRodape(string linha) => Rodape().IsMatch(linha);

    /// <summary>Correções em UMA linha do livro (o fim da linha é onde ficam as barras).</summary>
    public static string Linha(string linha)
    {
        var tokens = linha.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (tokens.Count == 0) return string.Empty;
        if (BarraDuplaLida().IsMatch(tokens[^1])) tokens[^1] = "//";
        else if (tokens[^1] is "|" or "l") tokens[^1] = "/";
        // "I/" e "/I" no meio da linha também são barras (nenhuma palavra se escreve assim).
        for (var i = 0; i < tokens.Count - 1; i++)
            if (tokens[i] is "I/" or "/I" or "I/I" or "l/" or "/l" or "|/" or "/|") tokens[i] = "//";
        return string.Join(' ', tokens);
    }

    /// <summary>Correções no texto já em parágrafo (corpo do termo ou averbação).</summary>
    public static string Paragrafo(string texto, bool cortarNoSubscrevo = true)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
        texto = NumeroOrdinal().Replace(texto, "$1º");
        texto = ParagrafoOrdinal().Replace(texto, "§$1º");
        texto = Preenchimento().Replace(texto, " ");
        texto = CarimboEscrevente().Replace(texto, " ");
        texto = ConjuncaoLidaComoA().Replace(texto, "e");
        texto = NumeroComLetra().Replace(texto, m =>
            m.Value.Count(char.IsDigit) >= 2 ? m.Value.Replace('l', '1').Replace('I', '1').Replace('O', '0') : m.Value);

        if (cortarNoSubscrevo && Subscrevo().Match(texto) is { Success: true } m)
            texto = texto[..m.Index] + "subscrevo.";
        texto = NomeCarimboAntesDoEu().Replace(texto, string.Empty);

        texto = Regex.Replace(texto, @"\s{2,}", " ");
        return texto.Trim();
    }
}
