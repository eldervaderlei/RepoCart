using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Services;
using ImageMagick;
using ImageMagick.Drawing;

namespace CertidaoInteiroTeor.Tests;

public class MelhoriaImagemTests
{
    /// <summary>Página branca com "linhas de texto" pretas (sem depender de fontes instaladas).</summary>
    private static MagickImage Pagina(uint largura, uint altura)
    {
        var img = new MagickImage(MagickColors.White, largura, altura);
        var d = new Drawables().FillColor(MagickColors.Black);
        // "Letras": traços finos de 3 px, como texto escrito/impresso.
        for (var y = 120; y < altura - 120; y += 60)
            for (var x = 100; x < largura - 160; x += 90)
                for (var t = 0; t < 60; t += 10)
                    d.Rectangle(x + t, y, x + t + 3, y + 18);
        d.Draw(img);
        return img;
    }

    private static PreparedImage Preparada(MagickImage img)
    {
        img.Format = MagickFormat.Jpeg;
        img.Quality = 92;
        return new ImagePreprocessor().Preparar(img.ToByteArray(), "foto.jpg", 6000);
    }

    [Fact]
    public void FotoJpegEmPe_FicaSemRecompressao_ESemExif()
    {
        using var img = Pagina(2000, 2600);
        img.Format = MagickFormat.Jpeg;
        img.Quality = 93;
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Make, "Celular");
        exif.SetValue(ExifTag.GPSLatitudeRef, "S");
        img.SetProfile(exif);
        var original = img.ToByteArray();

        var r = new ImagePreprocessor().Preparar(original, "foto.jpg", 6000);

        using var saida = new MagickImage(r.Jpeg);
        Assert.Null(saida.GetExifProfile());
        Assert.True(r.Jpeg.Length < original.Length);
        // Os dados da imagem (do fim do arquivo para trás) são exatamente os mesmos bytes: nenhuma recompressão.
        Assert.Equal(original[^5000..], r.Jpeg[^5000..]);
    }

    [Fact]
    public void FotoNitida_NaoTemAviso_EFotoBorrada_Tem()
    {
        using var nitida = Pagina(2800, 3600);
        var boa = MelhoriaImagem.Avaliar(Preparada(nitida));
        Assert.True(boa.Boa, boa.Aviso);

        using var borrada = Pagina(2800, 3600);
        borrada.Blur(0, 8);
        var ruim = MelhoriaImagem.Avaliar(Preparada(borrada));
        Assert.True(ruim.Tremida, $"nitidez={ruim.Nitidez}");
    }

    [Fact]
    public void FotoEscura_TemAviso()
    {
        using var img = Pagina(2800, 3600);
        img.Evaluate(Channels.All, EvaluateOperator.Multiply, 0.35);
        var q = MelhoriaImagem.Avaliar(Preparada(img));
        Assert.True(q.Escura, $"brilho={q.Brilho}");
    }

    [Fact]
    public void PaginaSobreAMesa_ECortadaEEndireitada()
    {
        using var mesa = new MagickImage(new MagickColor("#4a3a2a"), 3000, 2400);
        using var pagina = Pagina(1400, 1800);
        pagina.BackgroundColor = MagickColors.None;
        pagina.Rotate(7);
        mesa.Composite(pagina, 700, 250, CompositeOperator.Over);
        var foto = Preparada(mesa);

        var cortada = MelhoriaImagem.CortarEEndireitar(foto);

        Assert.NotNull(cortada);
        // A página tem 1400×1800: o corte deve ficar perto disso (e bem menor que a foto com a mesa).
        Assert.InRange(cortada!.Largura, 1250, 1550);
        Assert.InRange(cortada.Altura, 1650, 1950);
    }

    [Fact]
    public void PaginaOcupandoAFotoToda_NaoECortada()
    {
        using var img = Pagina(2400, 3200);
        Assert.Null(MelhoriaImagem.CortarEEndireitar(Preparada(img)));
    }

    [Fact]
    public void Melhorar_DeixaFundoBranco()
    {
        using var img = Pagina(2000, 2600);
        img.Evaluate(Channels.All, EvaluateOperator.Multiply, 0.75); // papel acinzentado
        var melhorada = MelhoriaImagem.Melhorar(Preparada(img));
        Assert.True(MelhoriaImagem.Avaliar(melhorada).Brilho > 240);
    }
}
