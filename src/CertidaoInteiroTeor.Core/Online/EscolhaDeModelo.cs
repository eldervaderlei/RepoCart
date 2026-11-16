using System.Globalization;
using System.Text.RegularExpressions;

namespace CertidaoInteiroTeor.Core.Online;

/// <summary>
/// Os serviços online aposentam modelos de tempos em tempos. Quando o modelo configurado deixa de
/// existir, o app escolhe sozinho o melhor modelo disponível para a chave.
/// </summary>
public static partial class EscolhaDeModelo
{
    [GeneratedRegex(@"(\d+(?:\.\d+)?)")]
    private static partial Regex Versao();

    private static double NumeroVersao(string modelo) =>
        Versao().Match(modelo) is { Success: true } m && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private static bool Experimental(string m) =>
        m.Contains("preview", StringComparison.OrdinalIgnoreCase) || m.Contains("exp", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gemini: prefere o apelido "flash-latest"; depois o Flash estável mais novo (não "lite").</summary>
    public static string? MelhorGemini(IReadOnlyList<string> modelos)
    {
        if (modelos.Contains("gemini-flash-latest")) return "gemini-flash-latest";
        var flash = modelos.Where(m => m.Contains("flash", StringComparison.OrdinalIgnoreCase) && !m.Contains("lite", StringComparison.OrdinalIgnoreCase)).ToList();
        var lista = flash.Count > 0 ? flash : modelos.ToList();
        return lista.OrderBy(Experimental).ThenByDescending(NumeroVersao).ThenBy(m => m.Length).FirstOrDefault();
    }

    /// <summary>ChatGPT: prefere um "mini" GPT estável e mais novo (bom custo para leitura de documentos).</summary>
    public static string? MelhorChatGpt(IReadOnlyList<string> modelos)
    {
        var gpt = modelos.Where(m => m.StartsWith("gpt-", StringComparison.OrdinalIgnoreCase) && !m.Contains("nano", StringComparison.OrdinalIgnoreCase)).ToList();
        var mini = gpt.Where(m => m.Contains("mini", StringComparison.OrdinalIgnoreCase)).ToList();
        var lista = mini.Count > 0 ? mini : gpt.Count > 0 ? gpt : modelos.ToList();
        // Sem data no nome = apelido estável (ex.: "gpt-4.1-mini" em vez de "gpt-4.1-mini-2025-04-14").
        return lista.OrderBy(Experimental).ThenByDescending(NumeroVersao).ThenBy(m => m.Length).FirstOrDefault();
    }

    /// <summary>Claude: prefere o Opus mais novo; depois o Sonnet; por último qualquer Claude (sem data no nome = apelido estável).</summary>
    public static string? MelhorClaude(IReadOnlyList<string> modelos)
    {
        foreach (var familia in new[] { "opus", "sonnet" })
        {
            var lista = modelos.Where(m => m.Contains(familia, StringComparison.OrdinalIgnoreCase)).ToList();
            if (lista.Count > 0) return lista.OrderByDescending(VersaoClaude).ThenBy(m => m.Length).First();
        }
        return modelos.OrderByDescending(VersaoClaude).ThenBy(m => m.Length).FirstOrDefault();
    }

    /// <summary>"claude-opus-5-5" → 5.5; "claude-opus-4-8" → 4.8 (ignora datas no fim do nome).</summary>
    private static double VersaoClaude(string m)
    {
        var numeros = m.Split('-').Where(p => p.Length is > 0 and <= 2 && p.All(char.IsDigit)).Take(2).ToList();
        return numeros.Count == 0 ? 0 : double.Parse(string.Join(".", numeros), CultureInfo.InvariantCulture);
    }

    /// <summary>Outros modelos Gemini para tentar quando o atual está sobrecarregado (Flash estáveis primeiro, depois "lite").</summary>
    public static IEnumerable<string> AlternativasGemini(IReadOnlyList<string> modelos, string atual) =>
        modelos.Where(m => !string.Equals(m, atual?.Trim(), StringComparison.OrdinalIgnoreCase) && m.Contains("flash", StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.Contains("lite", StringComparison.OrdinalIgnoreCase))
            .ThenBy(Experimental)
            .ThenByDescending(NumeroVersao)
            .ThenBy(m => m.Length);
}
