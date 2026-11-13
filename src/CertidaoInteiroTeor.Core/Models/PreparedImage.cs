namespace CertidaoInteiroTeor.Core.Models;

/// <summary>Foto já tratada (rotação, formato, tamanho), mantida apenas em memória.</summary>
public sealed record PreparedImage(string NomeOriginal, byte[] Jpeg, int Largura, int Altura);

/// <summary>Retângulo em pixels da imagem.</summary>
public readonly record struct Retangulo(int X, int Y, int Largura, int Altura)
{
    public int Direita => X + Largura;
    public int Base => Y + Altura;
    public double CentroX => X + Largura / 2.0;
    public double CentroY => Y + Altura / 2.0;

    public Retangulo Limitar(int larguraMax, int alturaMax)
    {
        var x = Math.Clamp(X, 0, larguraMax);
        var y = Math.Clamp(Y, 0, alturaMax);
        return new Retangulo(x, y, Math.Clamp(Largura, 0, larguraMax - x), Math.Clamp(Altura, 0, alturaMax - y));
    }
}
