using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.Tests;

public class TextFormatterTests
{
    [Fact]
    public void RemoverBarras_ExemploDoCartorio()
    {
        const string entrada = "Rua Maria Inacia de Miranda, 166 / , Inga Alto, BETIM, MG // Ela é brasileira";
        const string esperado = "Rua Maria Inacia de Miranda, 166, Inga Alto, BETIM, MG Ela é brasileira";

        Assert.Equal(esperado, TextFormatter.RemoverBarras(entrada));
    }

    [Theory]
    [InlineData("nascido em 12/05/1980 / filho de", "nascido em 12/05/1980 filho de")]
    [InlineData("Processo 123/2020 // casaram", "Processo 123/2020 casaram")]
    [InlineData("metade 1/2 do imóvel", "metade 1/2 do imóvel")]
    public void RemoverBarras_PreservaDatasENumeros(string entrada, string esperado)
    {
        Assert.Equal(esperado, TextFormatter.RemoverBarras(entrada));
    }

    [Theory]
    [InlineData("/ Aos dez dias", "Aos dez dias")]
    [InlineData("do que dou fé. //", "do que dou fé.")]
    [InlineData("A  //  B   /   C", "A B C")]
    [InlineData("nome / , residente", "nome, residente")]
    [InlineData("nome , residente", "nome, residente")]
    public void RemoverBarras_InicioFimEspacos(string entrada, string esperado)
    {
        Assert.Equal(esperado, TextFormatter.RemoverBarras(entrada));
    }

    [Fact]
    public void RemoverBarras_NaoMexeEmOutrasPalavras()
    {
        const string texto = "Asevedo, Entre Rio de Minas, MG MG";
        Assert.Equal(texto, TextFormatter.RemoverBarras(texto));
    }

    [Fact]
    public void RemoverBarras_PreservaParagrafos()
    {
        var entrada = "Termo / um" + Environment.NewLine + Environment.NewLine + "Averbação // dois";
        var esperado = "Termo um" + Environment.NewLine + Environment.NewLine + "Averbação dois";
        Assert.Equal(esperado, TextFormatter.RemoverBarras(entrada));
    }

    [Fact]
    public void Paragrafos_JuntaLinhasESeparaAverbacoes()
    {
        const string bruto = "Livro: B-12 Folha: 34 Termo: 5678\nAos dez dias do mês\nde março de 1990 / \n\nAVERBAÇÃO: Por sentença\nde divórcio.\r\n\r\n\r\nAnotação: óbito.";

        var p = TextFormatter.Paragrafos(bruto);

        Assert.Equal(3, p.Count);
        Assert.Equal("Livro: B-12 Folha: 34 Termo: 5678 Aos dez dias do mês de março de 1990 /", p[0]);
        Assert.Equal("AVERBAÇÃO: Por sentença de divórcio.", p[1]);
        Assert.Equal("Anotação: óbito.", p[2]);
    }

    [Fact]
    public void MontarCertidao_AberturaTermoFechamento()
    {
        var texto = TextFormatter.MontarCertidao("ABERTURA:", "Livro: 1 Folha: 2 Termo: 3\nRua X, 10 / , Centro\n\nAVERBAÇÃO: divórcio.", "FECHAMENTO.//", removerBarras: true);

        // Como nos modelos do cartório: um parágrafo corrido; o "//" do fechamento é mantido.
        Assert.Equal("ABERTURA: Livro: 1 Folha: 2 Termo: 3 Rua X, 10, Centro AVERBAÇÃO: divórcio. FECHAMENTO.//", texto);
    }

    [Fact]
    public void MontarCertidao_SemRemoverBarrasMantemTextoDoLivro()
    {
        var texto = TextFormatter.MontarCertidao("A", "Rua X, 10 / , Centro //", "F", removerBarras: false);
        Assert.Contains("Rua X, 10 / , Centro //", texto);
    }
}
