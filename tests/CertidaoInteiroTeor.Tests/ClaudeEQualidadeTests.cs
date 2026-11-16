using CertidaoInteiroTeor.Core.Errors;
using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Online;
using CertidaoInteiroTeor.Core.Services;
using ImageMagick;

namespace CertidaoInteiroTeor.Tests;

public class ClaudeEQualidadeTests
{
    [Theory]
    [InlineData(new[] { "claude-haiku-5-5", "claude-sonnet-5-5", "claude-opus-5-5", "claude-opus-4-8" }, "claude-opus-5-5")]
    [InlineData(new[] { "claude-sonnet-5", "claude-sonnet-5-5", "claude-haiku-5-5" }, "claude-sonnet-5-5")]
    [InlineData(new[] { "claude-opus-4-5-20251101", "claude-opus-4-8" }, "claude-opus-4-8")]
    [InlineData(new[] { "claude-haiku-5-5" }, "claude-haiku-5-5")]
    public void EscolheMelhorClaude(string[] modelos, string esperado) =>
        Assert.Equal(esperado, EscolhaDeModelo.MelhorClaude(modelos));

    [Fact]
    public void RespostaDoClaude_ViraTermoLido()
    {
        var json = """
            {"livro":"183 -B","folha":"203","termo":"57357","matricula":"",
             "texto":"Aos doze dias do mês de março / nasceu MARIA //","averbacoes":["Averbação 1"]}
            """;
        var lido = RespostaTranscricao.Interpretar(json, "Claude");

        Assert.Equal("183 -B", lido.Livro);
        Assert.Equal("203", lido.Folha);
        Assert.Equal("57357", lido.Termo);
        Assert.Contains("nasceu MARIA", lido.Corpo);
        Assert.Single(lido.Averbacoes);
    }

    [Fact]
    public void RespostaVazia_DizQualServico()
    {
        var ex = Assert.Throws<CertidaoException>(() => RespostaTranscricao.Interpretar("", "Claude"));
        Assert.Contains("Claude", ex.Message);
        Assert.Equal(CertidaoErrorKind.NenhumTextoEncontrado, ex.Kind);
    }

    [Fact]
    public void FotoDeCelular_NaoEReduzidaNoPadrao()
    {
        using var img = new MagickImage(MagickColors.LightGray, 4032, 3024) { Format = MagickFormat.Jpeg };
        var r = new ImagePreprocessor().Preparar(img.ToByteArray(), "foto.jpg", new AppConfig().LadoMaximoImagem);

        Assert.Equal(4032, r.Largura);
        Assert.Equal(3024, r.Altura);
    }

    [Fact]
    public void ParaEnvio_ImagemQueCabe_VaiSemNovaCompressao()
    {
        using var img = new MagickImage(MagickColors.White, 1000, 800) { Format = MagickFormat.Jpeg, Quality = 95 };
        var jpeg = img.ToByteArray();
        Assert.Same(jpeg, ImagePreprocessor.ParaEnvio(jpeg));
    }

    [Fact]
    public void ParaEnvio_ImagemGrande_CabeNoLimite()
    {
        // Ruído não comprime: gera um JPEG grande de verdade.
        using var img = new MagickImage("plasma:", 3000, 3000);
        img.AddNoise(NoiseType.Random);
        img.Format = MagickFormat.Jpeg;
        img.Quality = 98;
        var jpeg = img.ToByteArray();
        const int limite = 1_000_000;
        Assert.True(jpeg.Length > limite);

        var enviado = ImagePreprocessor.ParaEnvio(jpeg, limite);
        Assert.True(enviado.Length <= limite);
    }

    [Fact]
    public void ConfigAntiga_3200_PassaParaQualidadeMaxima()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "cfg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            File.WriteAllText(Path.Combine(pasta, "config.json"), """{"LadoMaximoImagem":3200}""");
            var cfg = new ConfigService(pasta).Carregar();
            Assert.Equal(AppConfig.LadoMaximoImagemPadrao, cfg.LadoMaximoImagem);
        }
        finally { Directory.Delete(pasta, true); }
    }
}
