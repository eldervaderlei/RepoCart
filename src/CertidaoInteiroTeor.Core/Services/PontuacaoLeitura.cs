using System.IO.Compression;
using System.Text.RegularExpressions;
using CertidaoInteiroTeor.Core.Models;

namespace CertidaoInteiroTeor.Core.Services;

/// <summary>
/// Nota de uma leitura, para escolher entre dois leitores na MESMA página sem saber o texto certo:
/// conta as palavras que existem em português (lista do Tesseract, ~80 mil palavras e nomes) e
/// desconta trechos ilegíveis e "lixo" (ex.: "3.z", "m3.3", "©"). Medido em páginas reais:
/// leitura com 5% de acerto → 40 palavras válidas; 21% → 91; 81% → 150.
/// </summary>
public static partial class PontuacaoLeitura
{
    private static readonly Lazy<HashSet<string>> Dicionario = new(Carregar);

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex Separador();

    [GeneratedRegex(@"^\p{L}+$")]
    private static partial Regex SoLetras();

    [GeneratedRegex(@"^[\d.,:/\-ºª°]+$")]
    private static partial Regex Numero();

    private static HashSet<string> Carregar()
    {
        using var s = typeof(PontuacaoLeitura).Assembly.GetManifestResourceStream("palavras_pt.txt.gz")
            ?? throw new InvalidOperationException("Lista de palavras não encontrada.");
        using var gz = new GZipStream(s, CompressionMode.Decompress);
        using var r = new StreamReader(gz);
        var conjunto = new HashSet<string>(StringComparer.Ordinal);
        while (r.ReadLine() is { } linha) if (linha.Length > 0) conjunto.Add(linha);
        return conjunto;
    }

    /// <summary>
    /// Escolhe entre a leitura principal e a de um segundo leitor da MESMA página. A segunda só
    /// vence com folga (notas próximas = leituras parecidas; fica a principal, que marca [ilegível]
    /// com base na confiança). Livro/Folha/Termo/Matrícula que faltarem na escolhida vêm da outra.
    /// </summary>
    public static (TermoLido Escolhida, bool UsouSegunda) Escolher(TermoLido principal, TermoLido? segunda)
    {
        if (segunda is null) return (principal, false);
        var notaPrincipal = Calcular(principal);
        var notaSegunda = Calcular(segunda);
        var usarSegunda = notaSegunda > notaPrincipal + Math.Max(5, Math.Abs(notaPrincipal) * 0.05);
        var (a, b) = usarSegunda ? (segunda, principal) : (principal, segunda);
        var completa = a with
        {
            Livro = a.Livro.Length > 0 ? a.Livro : b.Livro,
            Folha = a.Folha.Length > 0 ? a.Folha : b.Folha,
            Termo = a.Termo.Length > 0 ? a.Termo : b.Termo,
            Matricula = a.Matricula ?? b.Matricula,
        };
        return (completa, usarSegunda);
    }

    public static bool Conhecida(string palavra) => Dicionario.Value.Contains(palavra.ToLowerInvariant());

    public static double Calcular(TermoLido lido) =>
        Calcular(string.Join(' ', new[] { lido.Corpo }.Concat(lido.Averbacoes)));

    public static double Calcular(string texto)
    {
        var dic = Dicionario.Value;
        double nota = 0;
        var ilegiveis = Regex.Matches(texto, @"\[ilegível\]", RegexOptions.IgnoreCase).Count;
        texto = Regex.Replace(texto, @"\[ilegível\]", " ", RegexOptions.IgnoreCase);
        foreach (var bruto in texto.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var token in Separador().Split(bruto))
            {
                if (token.Length == 0) continue;
                if (SoLetras().IsMatch(token))
                {
                    if (dic.Contains(token.ToLowerInvariant())) nota += 1;
                    else if (token.Length >= 2) nota -= 0.25;   // palavra que não existe (pode ser nome raro)
                }
                else if (!Numero().IsMatch(token)) nota -= 0.5; // mistura de letras e números: típico de leitura errada
            }
            // Símbolos soltos (©, ®, |, ~) também indicam leitura ruim.
            if (bruto.Length <= 2 && bruto.Any(c => "©®|~¢§{}<>".Contains(c))) nota -= 0.5;
        }
        return nota - 2 * ilegiveis;
    }
}
