using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.Tests;

public class MatriculaTests
{
    // Matrículas fictícias, no formato real e com dígitos verificadores válidos.
    [Theory]
    [InlineData("123456 01 55 1980 1 00077 041 0012345 03")]
    [InlineData("123456 01 55 2005 2 00098 015 0034567 09")]
    [InlineData("123456 01 55 2011 2 00152 087 0045678 07")]
    public void DigitosVerificadoresConferem(string m) => Assert.NotNull(Matricula.Ler(m));

    [Fact]
    public void LeituraErradaDoOcrNaoPassa() =>
        Assert.Null(Matricula.Ler("123456 01 55 2011 2 00152 087 0045578 07")); // 5 lido como 6

    [Fact]
    public void ExtraiLivroFolhaTermoETipo()
    {
        var m = Matricula.Ler("MATRÍCULA: 123456 01 55 2011 2 00152 087 0045678 - 07 ( FULANO )")!;
        Assert.Equal(152, m.Livro);
        Assert.Equal("087", m.FolhaTexto);
        Assert.Equal(45678, m.Termo);
        Assert.Equal("B", m.LetraLivro);
        Assert.Equal(TipoCertidao.Casamento, m.Tipo);
        Assert.Equal("123456 01 55 2011 2 00152 087 0045678 07", m.Formatada);
    }

    [Fact]
    public void CorrigeUmDigitoConfirmadoPorOutraFonte()
    {
        var m = Matricula.Encontrar(["123456 01 55 2011 2 00152 087 0045578 - 07"], termosConfirmados: [45678]);
        Assert.Equal("123456 01 55 2011 2 00152 087 0045678 07", m?.Formatada);
    }

    [Fact]
    public void NaoCorrigeSemConfirmacao() =>
        Assert.Null(Matricula.Encontrar(["123456 01 55 2011 2 00152 087 0045578 - 07"]));

    [Fact]
    public void CalculaDigitosVerificadores() =>
        Assert.Equal("12345601551980100077041001234503", Matricula.ComDigitosVerificadores("123456015519801000770410012345"));
}
