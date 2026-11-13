using CertidaoInteiroTeor.Core.Errors;
using CertidaoInteiroTeor.Core.Services;
using ImageMagick;

namespace CertidaoInteiroTeor.Tests;

public class ImagePreprocessorTests
{
    private static byte[] FotoComExif(uint largura, uint altura, Orientation orientacao)
    {
        using var img = new MagickImage(MagickColors.LightGray, largura, altura);
        img.Format = MagickFormat.Jpeg;
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, (ushort)orientacao);
        img.SetProfile(exif);
        img.Orientation = orientacao;
        var bytes = img.ToByteArray();
        using var conferencia = new MagickImage(bytes);
        Assert.Equal(orientacao, conferencia.Orientation); // garante que o EXIF foi gravado
        return bytes;
    }

    [Fact]
    public void Preparar_RedimensionaLadoMaior()
    {
        var dados = FotoComExif(4000, 3000, Orientation.TopLeft);
        var r = new ImagePreprocessor().Preparar(dados, "foto.jpg", 2000);

        Assert.Equal(2000, r.Largura);
        Assert.Equal(1500, r.Altura);
    }

    [Fact]
    public void Preparar_AplicaRotacaoExifERemoveMetadados()
    {
        // Celular em pé: pixels gravados deitados (4000x3000) + EXIF "girar 90°".
        var dados = FotoComExif(4000, 3000, Orientation.RightTop);
        var r = new ImagePreprocessor().Preparar(dados, "foto.jpg", 2000);

        Assert.Equal(1500, r.Largura);
        Assert.Equal(2000, r.Altura);

        using var saida = new MagickImage(r.Jpeg);
        Assert.Equal(MagickFormat.Jpeg, saida.Format);
        Assert.Null(saida.GetExifProfile());
    }

    [Fact]
    public void Preparar_NaoAmpliaImagemPequena()
    {
        using var img = new MagickImage(MagickColors.White, 800, 600) { Format = MagickFormat.Png };
        var r = new ImagePreprocessor().Preparar(img.ToByteArray(), "foto.png", 2000);

        Assert.Equal(800, r.Largura);
        Assert.Equal(600, r.Altura);
    }

    [Fact]
    public void Preparar_ArquivoInvalidoGeraErroAmigavel()
    {
        var ex = Assert.Throws<CertidaoException>(() =>
            new ImagePreprocessor().Preparar("isto não é imagem"u8.ToArray(), "x.jpg"));
        Assert.Equal(CertidaoErrorKind.ImagemInvalida, ex.Kind);
    }

    [Theory]
    [InlineData("a.JPG", true)]
    [InlineData("a.heic", true)]
    [InlineData("a.png", true)]
    [InlineData("a.pdf", false)]
    public void ExtensaoSuportada(string nome, bool esperado) =>
        Assert.Equal(esperado, ImagePreprocessor.ExtensaoSuportada(nome));
}

public class HeicTests
{
    [Fact]
    public void Preparar_ConverteHeicDeCelularParaJpegComRotacao()
    {
        // amostra.heic: 1200x900 com EXIF "girar 90°" (como foto de iPhone em pé).
        var heic = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Amostras", "amostra.heic"));

        var r = new ImagePreprocessor().Preparar(heic, "IMG_0001.HEIC", 2000);

        using var saida = new MagickImage(r.Jpeg);
        Assert.Equal(MagickFormat.Jpeg, saida.Format);
        Assert.Equal(900, r.Largura);
        Assert.Equal(1200, r.Altura);
    }
}
