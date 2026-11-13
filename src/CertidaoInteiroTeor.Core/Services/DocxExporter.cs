using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace CertidaoInteiroTeor.Core.Services;

/// <summary>Pessoa que aparece no campo NOME da certidão.</summary>
public sealed record PessoaCertidao(string Nome, string Cpf)
{
    /// <summary>"NOME COMPLETO – CPF: 000.000.000-00" (ou só o nome, sem CPF).</summary>
    public string Linha
    {
        get
        {
            var nome = Nome.Trim().ToUpperInvariant();
            var cpf = FormatarCpf(Cpf);
            return cpf.Length == 0 ? nome : $"{nome} – CPF: {cpf}";
        }
    }

    public static string FormatarCpf(string? cpf)
    {
        var d = new string((cpf ?? "").Where(char.IsDigit).ToArray());
        return d.Length == 11 ? $"{d[..3]}.{d[3..6]}.{d[6..9]}-{d[9..]}" : (cpf ?? "").Trim();
    }
}

/// <summary>Dados para gerar a certidão completa no modelo do cartório.</summary>
public sealed record DadosCertidao(
    TipoCertidao Tipo,
    IReadOnlyList<PessoaCertidao> Pessoas,
    string Matricula,
    DateTime Data,
    string Descricao);

/// <summary>
/// Gera o .docx da certidão a partir dos modelos do cartório (mesmo layout, fontes e espaçamentos):
/// título, NOME(S) – CPF, Matrícula, DESCRIÇÃO (caixa com borda) e bloco de assinatura.
/// </summary>
public static class DocxExporter
{
    public static string Titulo(TipoCertidao tipo) => tipo switch
    {
        TipoCertidao.Casamento => "CERTIDÃO EM INTEIRO TEOR DE CASAMENTO",
        TipoCertidao.Obito => "CERTIDÃO EM INTEIRO TEOR DE ÓBITO",
        _ => "CERTIDÃO EM INTEIRO TEOR DE NASCIMENTO",
    };

    /// <summary>Formato da data como nos modelos de cada tipo.</summary>
    public static string LocalEData(TipoCertidao tipo, DateTime data) => tipo == TipoCertidao.Casamento
        ? $"{data:dd/MM/yyyy}, BETIM-MG."
        : $"BETIM – MG  {data:dd/MM/yyyy}.";

    public static void Exportar(string caminho, DadosCertidao dados)
    {
        using var ms = new MemoryStream();
        Exportar(ms, dados);
        File.WriteAllBytes(caminho, ms.ToArray());
    }

    public static void Exportar(Stream destino, DadosCertidao dados)
    {
        using var trabalho = new MemoryStream();
        using (var modelo = AbrirModelo(dados.Tipo)) modelo.CopyTo(trabalho);
        trabalho.Position = 0;

        using (var doc = WordprocessingDocument.Open(trabalho, true))
        {
            var body = doc.MainDocumentPart!.Document.Body!;
            Substituir(body, "{{TITULO}}", Titulo(dados.Tipo));
            Substituir(body, "{{MATRICULA}}", dados.Matricula.Trim());
            Substituir(body, "{{DESCRICAO}}", dados.Descricao.Trim());
            Substituir(body, "{{DATA_LOCAL}}", LocalEData(dados.Tipo, dados.Data));

            // Um parágrafo de NOME por pessoa (casamento: os dois cônjuges).
            var marcador = body.Descendants<Text>().First(t => t.Text == "{{NOME}}");
            var paragrafoNome = marcador.Ancestors<Paragraph>().First();
            var pessoas = dados.Pessoas.Where(p => !string.IsNullOrWhiteSpace(p.Nome)).ToList();
            if (pessoas.Count == 0) pessoas.Add(new PessoaCertidao("", ""));
            foreach (var pessoa in pessoas)
            {
                var copia = (Paragraph)paragrafoNome.CloneNode(true);
                var texto = copia.Descendants<Text>().First(t => t.Text == "{{NOME}}");
                texto.Text = pessoa.Linha;
                texto.Space = SpaceProcessingModeValues.Preserve;
                paragrafoNome.InsertBeforeSelf(copia);
            }
            paragrafoNome.Remove();

            doc.PackageProperties.Created = DateTime.Now;
            doc.PackageProperties.Modified = DateTime.Now;
            doc.MainDocumentPart.Document.Save();
        }

        trabalho.Position = 0;
        trabalho.CopyTo(destino);
    }

    private static Stream AbrirModelo(TipoCertidao tipo)
    {
        var nome = tipo == TipoCertidao.Casamento ? "modelos.modelo_casamento.docx" : "modelos.modelo_nascimento.docx";
        return typeof(DocxExporter).Assembly.GetManifestResourceStream(nome)
               ?? throw new InvalidOperationException("Modelo de certidão ausente: " + nome);
    }

    private static void Substituir(Body body, string marcador, string valor)
    {
        foreach (var t in body.Descendants<Text>().Where(t => t.Text.Contains(marcador)).ToList())
        {
            t.Text = t.Text.Replace(marcador, valor);
            t.Space = SpaceProcessingModeValues.Preserve;
        }
    }
}
