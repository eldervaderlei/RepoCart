using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.Tests;

public class TermoTextBuilderTests
{
    /// <summary>Cria uma linha de OCR: palavras separadas por espaço, "~" no fim = baixa confiança.</summary>
    private static OcrLinha L(string texto, int y, int x = 100)
    {
        var palavras = new List<OcrPalavra>();
        foreach (var w in texto.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var duvidosa = w.EndsWith('~');
            var t = duvidosa ? w[..^1] : w;
            palavras.Add(new OcrPalavra(t, duvidosa ? 10 : 92, new Retangulo(x, y, t.Length * 18, 30)));
            x += t.Length * 18 + 18;
        }
        return new OcrLinha(palavras);
    }

    [Fact]
    public void ExtraiLivroFolhaTermoEIgnoraLinhasDoSistema()
    {
        var linhas = new[]
        {
            L("MATRÍCULA 012345 01 55 1980 1 00045 123 0004567 12", 50),
            L("LIVRO A-45 FLS. 123 TERMO Nº 4567", 100),
            L("Aos dez dias do mês de maio de mil", 150),
            L("novecentos e oitenta, nesta cidade //", 200),
            L("Selo Eletrônico nº ABC12345", 250),
            L("123", 300, x: 1400),
        };

        var r = TermoTextBuilder.Montar(linhas, null, 45, filtrarColunaPrincipal: false);

        Assert.Equal("A-45", r.Livro);
        Assert.Equal("123", r.Folha);
        Assert.Equal("4567", r.Termo);
        Assert.Equal("Aos dez dias do mês de maio de mil novecentos e oitenta, nesta cidade //", r.Corpo);
    }

    [Fact]
    public void LivroFolhaTermoDivergentesFicamVazios()
    {
        // Cabeçalho diz termo 4567, matrícula diz 9999: sem concordância, o escrevente digita.
        var linhas = new[]
        {
            L("LIVRO A-45 FLS. 123 TERMO Nº 4567", 100),
            L("MATRÍCULA 012345 01 55 1980 1 00045 123 0009999 12", 150),
            L("Aos dez dias do mês de maio", 200),
        };
        var r = TermoTextBuilder.Montar(linhas, null, 45, false);

        Assert.Equal("A-45", r.Livro);
        Assert.Equal("123", r.Folha);
        Assert.Equal(string.Empty, r.Termo);
    }

    [Fact]
    public void LivroComLetraDepoisDoNumero()
    {
        var linhas = new[]
        {
            L("Livro: 152 -B Folha: 087 Termo: 45678 AA000000001", 100),
            L("MATRÍCULA: 123456 01 55 2011 2 00152 087 0045678 - 07 ( FULANO )", 150),
        };
        var r = TermoTextBuilder.Montar(linhas, null, 45, false);

        Assert.Equal("152 -B", r.Livro);
        Assert.Equal("087", r.Folha);
        Assert.Equal("45678", r.Termo);
        Assert.Equal("AA000000001", r.Corpo); // o que vem depois do termo no cabeçalho é mantido
    }

    [Fact]
    public void PalavraHifenizadaNaQuebraDeLinhaEReunida()
    {
        Assert.Equal("compareceu o declarante residente",
            TermoTextBuilder.JuntarLinhas(["compareceu o decla-", "rante residente"]));
        Assert.Equal("Belo Horizonte-MG Estado", TermoTextBuilder.JuntarLinhas(["Belo Horizonte-", "MG Estado"]));
    }

    [Fact]
    public void BaixaConfiancaViraIlegivelSemInventar()
    {
        var r = TermoTextBuilder.Montar([L("filho de JOÃO~ DA~ SILVA e de MARIA", 100)], null, 45, false);

        Assert.Equal("filho de [ilegível] SILVA e de MARIA", r.Corpo);
        Assert.Equal(1, r.TrechosIlegiveis);
    }

    [Fact]
    public void BarrasNuncaViramIlegivel()
    {
        var linha = new OcrLinha([
            new OcrPalavra("Centro", 90, new Retangulo(0, 0, 100, 30)),
            new OcrPalavra("//", 5, new Retangulo(120, 0, 30, 30)),
        ]);
        Assert.Equal("Centro //", TermoTextBuilder.Montar([linha], null, 45, false).Corpo);
    }

    [Fact]
    public void ReagrupaPedacosDaMesmaLinha()
    {
        // O OCR devolveu a mesma linha em dois pedaços, fora de ordem.
        var linhas = new[] { L("do mês de março", 100, x: 600), L("Aos doze dias", 102, x: 100), L("de mil novecentos", 150) };
        var ordenadas = TermoTextBuilder.OrdenarEmLinhasDeLeitura(linhas);

        Assert.Equal(["Aos doze dias do mês de março", "de mil novecentos"], ordenadas.Select(l => l.Texto));
    }

    [Fact]
    public void FiltroDeColunaDescartaPaginaVizinhaEColunaLateral()
    {
        var linhas = new List<OcrLinha>
        {
            L("21345", 400, x: 10),                                   // termo na vertical, à esquerda
            L("Aos doze dias do mês de março do ano de", 100),
            L("mil novecentos e noventa, nesta cidade de", 150),
            L("Betim, Estado de Minas Gerais, em Cartório", 200),
            L("termo anterior", 100, x: 1500),                        // página vizinha
        };

        var r = TermoTextBuilder.Montar(linhas, null, 45, filtrarColunaPrincipal: true);

        Assert.DoesNotContain("anterior", r.Corpo);
        Assert.DoesNotContain("21345", r.Corpo);
        Assert.StartsWith("Aos doze dias", r.Corpo);
    }

    [Fact]
    public void AverbacoesViramParagrafosSeparados()
    {
        var r = TermoTextBuilder.Montar([L("Texto do termo.", 100)], [[L("AVERBAÇÃO: Por sentença de", 10), L("divórcio.", 60)]], 45, false);
        var transcricao = TermoTextBuilder.MontarTranscricao(TermoTextBuilder.Cabecalho("B-1", "2", "3"), r.Corpo, r.Averbacoes);

        Assert.Equal("Livro: B-1 Folha: 2 Termo: 3 Texto do termo.\n\nAVERBAÇÃO: Por sentença de divórcio.", transcricao);
    }

    [Fact]
    public void EtiquetaVerticalViraAverbacaoNoFim()
    {
        var linhas = new List<OcrLinha>
        {
            L("Livro: 77 -A Folha: 41 Termo: 12345", 100),
            L("Aos quatro dias do mês de julho //", 150),
            L("nasceu uma criança //", 200),
            new(L("Em 01/01/2026, anoto o CPF nº 000.000.000-00", 175, x: 1800).Palavras) { Vertical = true },
            new(L("à margem do termo de nascimento.", 175, x: 1850).Palavras) { Vertical = true },
        };
        var r = TermoTextBuilder.Montar(linhas, null, 45, filtrarColunaPrincipal: true);

        Assert.Equal("Aos quatro dias do mês de julho // nasceu uma criança //", r.Corpo);
        Assert.Equal(["Em 01/01/2026, anoto o CPF nº 000.000.000-00 à margem do termo de nascimento."], r.Averbacoes);
    }

    [Fact]
    public void MantemRestoDoCabecalhoEDescartaOQueVemAntes()
    {
        var linhas = new[]
        {
            L("Ctrl AltGr Fn Insert", 20),                                     // teclado na foto
            L("Livro: 77 -A Folha: 41 Termo: 12345 DN: 1234567890-1 ABC 123", 100),
            L("Aos quatro dias do mês de julho //", 150),
        };
        var r = TermoTextBuilder.Montar(linhas, null, 45, false);

        Assert.Equal("77 -A", r.Livro);
        Assert.Equal("DN: 1234567890-1 ABC 123 Aos quatro dias do mês de julho //", r.Corpo);
    }
}
