using CertidaoInteiroTeor.Core.Services;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace CertidaoInteiroTeor.Tests;

public class DocxExporterTests
{
    private const string Descricao = "CERTIFICO, revendo os arquivos deste Serviço Registral a meu cargo, que, sob a matrícula acima, consta o registro do teor seguinte: Livro: 152 -B Folha: 087 Termo: 45678 Texto do termo. Era o que continha o referido termo.//";

    private static (WordprocessingDocument Doc, MemoryStream Ms) Gerar(DadosCertidao dados)
    {
        var ms = new MemoryStream();
        DocxExporter.Exportar(ms, dados);
        ms.Position = 0;
        return (WordprocessingDocument.Open(ms, false), ms);
    }

    private static DadosCertidao Casamento() => new(
        TipoCertidao.Casamento,
        [new PessoaCertidao("Fulano de Tal", "12345678909"), new PessoaCertidao("Beltrana de Tal", "987.654.321-00")],
        "123456 01 55 2011 2 00152 087 0045678 07",
        new DateTime(2026, 11, 12),
        Descricao);

    [Fact]
    public void CasamentoSegueOModelo()
    {
        var (doc, ms) = Gerar(Casamento());
        using (doc) using (ms)
        {
            var body = doc.MainDocumentPart!.Document.Body!;
            var textos = body.Elements<Paragraph>().Select(p => p.InnerText.Trim()).Where(t => t.Length > 0).ToList();

            Assert.Equal("CERTIDÃO EM INTEIRO TEOR DE CASAMENTO", textos[0]);
            Assert.Equal("NOME", textos[1]);
            Assert.Equal("FULANO DE TAL – CPF: 123.456.789-09", textos[2]);
            Assert.Equal("BELTRANA DE TAL – CPF: 987.654.321-00", textos[3]);
            Assert.Equal("Matrícula", textos[4]);
            Assert.Equal("123456 01 55 2011 2 00152 087 0045678 07", textos[5]);
            Assert.Equal("DESCRIÇÃO", textos[6]);
            Assert.Contains(textos, t => t.EndsWith("12/11/2026, BETIM-MG."));

            // Descrição: um único parágrafo dentro da caixa (tabela 1x1 com borda).
            var tabela = Assert.Single(body.Elements<Table>());
            var celula = Assert.Single(tabela.Descendants<TableCell>());
            Assert.Equal(Descricao, Assert.Single(celula.Elements<Paragraph>()).InnerText);

            // Nada de marcadores sobrando, selo ou QR code.
            Assert.DoesNotContain("{{", body.InnerText);
            Assert.DoesNotContain("SELO", body.InnerText);
            Assert.Empty(doc.MainDocumentPart.ImageParts);
        }
    }

    [Fact]
    public void NascimentoUsaUmNomeEDataNoFormatoDoModelo()
    {
        var dados = Casamento() with { Tipo = TipoCertidao.Nascimento, Pessoas = [new PessoaCertidao("Ciclano", "")] };
        var (doc, ms) = Gerar(dados);
        using (doc) using (ms)
        {
            var textos = doc.MainDocumentPart!.Document.Body!.Elements<Paragraph>().Select(p => p.InnerText.Trim()).Where(t => t.Length > 0).ToList();
            Assert.Equal("CERTIDÃO EM INTEIRO TEOR DE NASCIMENTO", textos[0]);
            Assert.Equal("CICLANO", textos[2]);
            Assert.Equal("Matrícula", textos[3]);
            Assert.Contains(textos, t => t.EndsWith("BETIM – MG  12/11/2026."));
        }
    }

    [Fact]
    public void ObitoUsaTituloProprio()
    {
        var (doc, ms) = Gerar(Casamento() with { Tipo = TipoCertidao.Obito });
        using (doc) using (ms)
            Assert.StartsWith("CERTIDÃO EM INTEIRO TEOR DE ÓBITO", doc.MainDocumentPart!.Document.Body!.InnerText.Trim());
    }

    [Fact]
    public void ArquivoValidoPeloValidadorOpenXml()
    {
        var (doc, ms) = Gerar(Casamento());
        using (doc) using (ms)
        {
            var erros = new DocumentFormat.OpenXml.Validation.OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Microsoft365).Validate(doc).ToList();
            Assert.True(erros.Count == 0, string.Join("\n", erros.Select(e => $"{e.Path?.XPath}: {e.Description}")));
        }
    }
}
