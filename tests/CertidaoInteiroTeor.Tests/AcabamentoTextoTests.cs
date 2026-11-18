using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.Tests;

/// <summary>Regras de acabamento combinadas com o cartório (casos tirados de páginas reais, com dados trocados).</summary>
public class AcabamentoTextoTests
{
    [Theory]
    [InlineData("residente na Rua X, 126 / Betim, MG. I/I", "residente na Rua X, 126 / Betim, MG. //")]
    [InlineData("AURORA ALVES DE JESUS II", "AURORA ALVES DE JESUS //")]
    [InlineData("Filha de FULANA DA SILVA I/", "Filha de FULANA DA SILVA //")]
    [InlineData("José Pedro, Paulo Camilo III, Betim", "José Pedro, Paulo Camilo III, Betim")] // "III" no meio: algarismo romano
    [InlineData("Betim, MG I/ natural de Betim", "Betim, MG // natural de Betim")]
    public void BarrasLidasErrado(string linha, string esperado) => Assert.Equal(esperado, AcabamentoTexto.Linha(linha));

    [Fact]
    public void TermoTerminaNoSubscrevo_SemCarimboNemRodape()
    {
        var t = "vai assinado pelo declarante. // Kátia Eu, Oficial ou (Substituto), subscrevo. Escrevente Substituta Declarante : Cod.(9101-7) - Isento";
        Assert.Equal("vai assinado pelo declarante. // Eu, Oficial ou (Substituto), subscrevo.", AcabamentoTexto.Paragrafo(t));
    }

    [Fact]
    public void OrdinalEPreenchimento()
    {
        var t = "CPF n° 147 500 856-26, conforme art.54, §4°, da LRP Aos Tres (03) de junho xxx de mil novecentos ===== e oitenta idade.xxx";
        Assert.Equal("CPF nº 147 500 856-26, conforme art.54, §4º, da LRP Aos Tres (03) de junho de mil novecentos e oitenta idade.",
            AcabamentoTexto.Paragrafo(t));
    }

    [Fact]
    public void MaquinaDeEscrever()
    {
        Assert.Equal("de CARLINDO FERREIRA e CENILSA SOARES sete (1987)",
            AcabamentoTexto.Paragrafo("de CARLINDO FERREIRA a CENILSA SOARES sete (l987)"));
        Assert.Equal("residente a Rua Tal", AcabamentoTexto.Paragrafo("residente a Rua Tal")); // "a" comum fica
    }

    [Fact]
    public void LinhasDeRodape()
    {
        Assert.True(AcabamentoTexto.LinhaDeRodape("Cod.(9101-7) - Quant:01 - Isento de Emolumentos"));
        Assert.True(AcabamentoTexto.LinhaDeRodape("*** RASCUNHO - VÁLIDO APENAS PARA CONFERÊNCIA ***"));
        Assert.True(AcabamentoTexto.LinhaDeRodape("Selo Consulta: GWA36939 - Cód.Seg: 6239"));
        Assert.False(AcabamentoTexto.LinhaDeRodape("compareceu neste Serviço Registral e declarou que no dia //"));
    }
}
