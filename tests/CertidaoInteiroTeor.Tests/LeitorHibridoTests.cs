using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Ocr;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.Tests;

/// <summary>OCR de ponta a ponta (PaddleOCR + Tesseract) numa foto sintética, com dados fictícios.</summary>
public class LeitorHibridoTests
{
    private static PreparedImage Amostra() =>
        new ImagePreprocessor().Preparar(Path.Combine(AppContext.BaseDirectory, "Amostras", "pagina_sintetica.jpg"), 3200);

    [Fact]
    public void LePaginaAplicandoAsRegrasDoCartorio()
    {
        Assert.True(OcrFixture.Disponivel, "Tesseract indisponível: instale tesseract-ocr e libleptonica-dev.");
        using var ocr = new LeitorHibrido();

        var linhas = ocr.Ler(Amostra());
        var r = TermoTextBuilder.Montar(linhas, null, confiancaMinima: 45, filtrarColunaPrincipal: true);
        var texto = TermoTextBuilder.MontarTranscricao(TermoTextBuilder.Cabecalho(r.Livro, r.Folha, r.Termo), r.Corpo, r.Averbacoes);
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "cit-ocr-saida.txt"), texto + $"\n\n(ilegíveis: {r.TrechosIlegiveis})");

        Assert.Equal("B-112", r.Livro);
        Assert.Equal("045", r.Folha);
        Assert.Equal("21345", r.Termo);
        Assert.StartsWith("Livro: B-112 Folha: 045 Termo: 21345 Aos doze dias do mês de março", texto);

        // Erros do livro preservados, barras mantidas na transcrição bruta.
        Assert.Contains("ASEVEDO", texto);
        Assert.Contains("Entre Rio de Minas, MG MG", texto);
        Assert.Contains("166 / ,", texto);

        // Ignorados: matrícula, selo, página vizinha, nº da folha e coluna lateral.
        Assert.DoesNotContain("MATRÍCULA", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Selo", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("termo anterior", texto);
        Assert.DoesNotContain("\n", texto); // um único parágrafo (sem averbações)
        Assert.EndsWith("Lúcia Ferreira. //", texto);
    }

    [Fact]
    public void LeSomenteAreaSelecionada()
    {
        Assert.True(OcrFixture.Disponivel);
        using var ocr = new LeitorHibrido();
        var img = Amostra();

        // Faixa com as linhas da filiação (aprox. no meio da página).
        var area = new Retangulo(150, img.Altura * 52 / 100, img.Largura * 75 / 100, img.Altura * 12 / 100);
        var linhas = ocr.Ler(img, area);
        var texto = string.Join(" ", linhas.Select(l => l.Texto));

        Assert.DoesNotContain("Aos doze dias", texto);
        Assert.DoesNotContain("Selo", texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CombinarAceitaConcordanciaEDesconfiaDaDiscordancia()
    {
        var t = new List<Token> { new("Rua", 90), new("Maria", 88), new("lnacia", 40), new("de", 91) };
        var p = new List<Token> { new("Rua", 99), new("Maria", 99), new("Inacia", 70), new("de", 99) };

        var r = LeitorHibrido.Combinar(t, p);

        Assert.Equal(["Rua", "Maria", "Inacia", "de"], r.Select(x => x.Texto));
        Assert.Equal(99, r[0].Confianca);
        Assert.True(r[2].Confianca < 45, "palavra em que os motores discordam, ambos inseguros, deve virar [ilegível]");
    }

    [Fact]
    public void CombinarPrefereLeituraMuitoConfiante()
    {
        var t = new List<Token> { new("Registr", 50), new("Cvil,", 45) };
        var p = new List<Token> { new("Registro", 97), new("Civil,", 96) };

        Assert.Equal(["Registro", "Civil,"], LeitorHibrido.Combinar(t, p).Select(x => x.Texto));
    }

    [Fact]
    public void CombinarRemoveArtefatoDaMargem()
    {
        var t = new List<Token> { new("Jem", 80), new("oito(08)", 90) };
        var p = new List<Token> { new("Em", 95), new("oito(08)", 95) };

        Assert.Equal(["Em", "oito(08)"], LeitorHibrido.Combinar(t, p).Select(x => x.Texto));
    }

    [Fact]
    public void CombinarPrefereLeituraCompletaQuandoUmMotorCorta()
    {
        var t = new List<Token> { new("218", 95) };
        var p = new List<Token> { new("218/CNJ/2026,", 92), new("anoto", 95), new("o", 99), new("CPF", 97) };
        Assert.Equal(["218/CNJ/2026,", "anoto", "o", "CPF"], LeitorHibrido.Combinar(t, p).Select(x => x.Texto));
    }

    [Fact]
    public void CombinarFicaComBarraDupla()
    {
        var t = new List<Token> { new("Pinto", 95), new("/", 90) };
        var p = new List<Token> { new("Pinto", 97), new("//", 80) };
        Assert.Equal(["Pinto", "//"], LeitorHibrido.Combinar(t, p).Select(x => x.Texto));
    }
}
