using System.IO;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace CertidaoInteiroTeor.App.Services;

/// <summary>
/// Converte cada página de um PDF (livro escaneado) em uma imagem PNG, usando o leitor de PDF
/// do próprio Windows. As imagens ficam numa pasta temporária que deve ser apagada depois.
/// </summary>
public static class PdfParaImagens
{
    private const double Dpi = 300;
    private const double LadoMaximo = 6000;

    public static bool EhPdf(string caminho) =>
        Path.GetExtension(caminho).Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gera um PNG por página em <paramref name="pasta"/> e devolve os caminhos, na ordem.</summary>
    public static async Task<IReadOnlyList<string>> RenderizarAsync(string caminho, string pasta, IProgress<(int Pagina, int Total)>? progresso = null)
    {
        Directory.CreateDirectory(pasta);
        var nome = Path.GetFileNameWithoutExtension(caminho);
        var bytes = await File.ReadAllBytesAsync(caminho);

        using var fluxo = new InMemoryRandomAccessStream();
        using (var escritor = new DataWriter(fluxo.GetOutputStreamAt(0)))
        {
            escritor.WriteBytes(bytes);
            await escritor.StoreAsync();
            await escritor.FlushAsync();
            escritor.DetachStream();
        }
        fluxo.Seek(0);

        PdfDocument documento;
        try { documento = await PdfDocument.LoadFromStreamAsync(fluxo); }
        catch (Exception ex)
        {
            throw new InvalidDataException($"O PDF \"{Path.GetFileName(caminho)}\" não pôde ser aberto (pode estar protegido por senha ou danificado).", ex);
        }

        var arquivos = new List<string>();
        for (uint i = 0; i < documento.PageCount; i++)
        {
            progresso?.Report(((int)i + 1, (int)documento.PageCount));
            using var pagina = documento.GetPage(i);
            double escala = Dpi / 96.0;
            double largura = pagina.Size.Width * escala, altura = pagina.Size.Height * escala;
            if (Math.Max(largura, altura) > LadoMaximo)
            {
                var k = LadoMaximo / Math.Max(largura, altura);
                largura *= k; altura *= k;
            }
            var opcoes = new PdfPageRenderOptions
            {
                DestinationWidth = (uint)Math.Max(1, largura),
                DestinationHeight = (uint)Math.Max(1, altura),
                BitmapEncoderId = BitmapEncoder.PngEncoderId,
            };

            using var imagem = new InMemoryRandomAccessStream();
            await pagina.RenderToStreamAsync(imagem, opcoes);
            imagem.Seek(0);

            var destino = Path.Combine(pasta, documento.PageCount > 1 ? $"{nome} - página {i + 1}.png" : $"{nome}.png");
            await using (var arquivo = File.Create(destino))
                await imagem.AsStreamForRead().CopyToAsync(arquivo);
            arquivos.Add(destino);
        }
        return arquivos;
    }
}
