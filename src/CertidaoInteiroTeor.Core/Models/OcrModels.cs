namespace CertidaoInteiroTeor.Core.Models;

public sealed record OcrPalavra(string Texto, float Confianca, Retangulo Caixa);

public sealed record OcrLinha(IReadOnlyList<OcrPalavra> Palavras)
{
    /// <summary>Leituras brutas da mesma linha por cada motor (usadas para achar Livro/Folha/Termo).</summary>
    public IReadOnlyList<string> Alternativas { get; init; } = [];

    /// <summary>Texto escrito na vertical (ex.: etiqueta de anotação colada na margem).</summary>
    public bool Vertical { get; init; }

    public Retangulo Caixa { get; } = Uniao(Palavras.Select(p => p.Caixa));
    public string Texto => string.Join(' ', Palavras.Select(p => p.Texto));
    public double ConfiancaMedia => Palavras.Count == 0 ? 0 : Palavras.Average(p => p.Confianca);

    private static Retangulo Uniao(IEnumerable<Retangulo> caixas)
    {
        var lista = caixas.ToList();
        if (lista.Count == 0) return default;
        int x0 = lista.Min(c => c.X), y0 = lista.Min(c => c.Y), x1 = lista.Max(c => c.Direita), y1 = lista.Max(c => c.Base);
        return new Retangulo(x0, y0, x1 - x0, y1 - y0);
    }
}

/// <summary>Resultado da leitura de um termo, já com as regras do cartório aplicadas.</summary>
public sealed record TermoLido(
    string Livro,
    string Folha,
    string Termo,
    string Corpo,
    IReadOnlyList<string> Averbacoes,
    int TrechosIlegiveis)
{
    /// <summary>Matrícula lida e conferida pelos dígitos verificadores (null se não encontrada).</summary>
    public CertidaoInteiroTeor.Core.Services.Matricula? Matricula { get; init; }
}
