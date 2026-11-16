using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.Tests;

public class PontuacaoLeituraTests
{
    private static TermoLido Lido(string corpo, string livro = "", string folha = "", string termo = "") =>
        new(livro, folha, termo, corpo, [], System.Text.RegularExpressions.Regex.Matches(corpo, @"\[ilegível\]").Count);

    private const string Boa = "Aos quatorze de setembro de mil novecentos e noventa e quatro compareceu neste cartório e declarou que nasceu uma criança";
    private const string Ruim = "Certaracos que neste cartorão foa lavrado termo de nancamentes [ilegível] m3.3 0Ve [ilegível] Bet3.m 1.4 de 50tembr0 ©";

    [Fact]
    public void LeituraBoa_TemNotaMaior()
    {
        Assert.True(PontuacaoLeitura.Calcular(Boa) > PontuacaoLeitura.Calcular(Ruim) + 10);
    }

    [Fact]
    public void ConheceTermosDeCartorioEAcentos()
    {
        Assert.True(PontuacaoLeitura.Conhecida("cartório"));
        Assert.True(PontuacaoLeitura.Conhecida("compareceu"));
        Assert.True(PontuacaoLeitura.Conhecida("NASCIMENTO"));
        Assert.False(PontuacaoLeitura.Conhecida("cartorão"));
    }

    [Fact]
    public void SegundoLeitorSoVenceComFolga_ECompletaCabecalho()
    {
        var principal = Lido(Ruim, termo: "86357");
        var segunda = Lido(Boa, livro: "116A", folha: "116");
        var (escolhida, usou) = PontuacaoLeitura.Escolher(principal, segunda);
        Assert.True(usou);
        Assert.Equal(Boa, escolhida.Corpo);
        Assert.Equal("116A", escolhida.Livro);
        Assert.Equal("86357", escolhida.Termo); // veio da leitura principal

        // Notas parecidas: fica a principal.
        var (mesma, usouOutra) = PontuacaoLeitura.Escolher(Lido(Boa), Lido(Boa + " e"));
        Assert.False(usouOutra);
        Assert.Equal(Boa, mesma.Corpo);
    }

    [Fact]
    public void SemSegundoLeitor_FicaAPrincipal()
    {
        var p = Lido(Boa);
        Assert.Same(p, PontuacaoLeitura.Escolher(p, null).Escolhida);
    }
}
