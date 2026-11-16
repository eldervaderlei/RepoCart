using System.IO;
using System.Text.RegularExpressions;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace CertidaoInteiroTeor.App.Services;

/// <summary>
/// PDF do livro escaneado aberto com o leitor de PDF do próprio Windows. Gera miniaturas para a
/// escolha das páginas e salva as páginas escolhidas como PNG (400 dpi) numa pasta temporária,
/// que deve ser apagada depois.
/// </summary>
public sealed class DocumentoPdf : IDisposable
{
    private const double Dpi = 400; // livro escaneado: 400 dpi deixa as letras finas nítidas
    private const double LadoMaximo = 6000;

    private readonly InMemoryRandomAccessStream _fluxo;
    private readonly PdfDocument _documento;

    private DocumentoPdf(string caminho, InMemoryRandomAccessStream fluxo, PdfDocument documento)
    {
        Caminho = caminho;
        _fluxo = fluxo;
        _documento = documento;
    }

    public string Caminho { get; }
    public string Nome => Path.GetFileName(Caminho);
    public int Paginas => (int)_documento.PageCount;

    public static async Task<DocumentoPdf> AbrirAsync(string caminho)
    {
        var bytes = await File.ReadAllBytesAsync(caminho);
        var fluxo = new InMemoryRandomAccessStream();
        using (var escritor = new DataWriter(fluxo.GetOutputStreamAt(0)))
        {
            escritor.WriteBytes(bytes);
            await escritor.StoreAsync();
            await escritor.FlushAsync();
            escritor.DetachStream();
        }
        fluxo.Seek(0);
        try
        {
            return new DocumentoPdf(caminho, fluxo, await PdfDocument.LoadFromStreamAsync(fluxo));
        }
        catch (Exception ex)
        {
            fluxo.Dispose();
            throw new InvalidDataException($"O PDF \"{Path.GetFileName(caminho)}\" não pôde ser aberto (pode estar protegido por senha ou danificado).", ex);
        }
    }

    /// <summary>Miniatura PNG da página (índice a partir de 0) com a largura pedida.</summary>
    public async Task<byte[]> MiniaturaAsync(int indice, int largura)
    {
        using var pagina = _documento.GetPage((uint)indice);
        var altura = largura * pagina.Size.Height / Math.Max(1, pagina.Size.Width);
        return await RenderizarAsync(pagina, largura, altura);
    }

    /// <summary>Salva a página (índice a partir de 0) em 400 dpi como PNG e devolve o caminho.</summary>
    public async Task<string> SalvarPaginaAsync(int indice, string pasta, string? rotulo = null)
    {
        Directory.CreateDirectory(pasta);
        using var pagina = _documento.GetPage((uint)indice);
        double escala = Dpi / 96.0;
        double largura = pagina.Size.Width * escala, altura = pagina.Size.Height * escala;
        if (Math.Max(largura, altura) > LadoMaximo)
        {
            var k = LadoMaximo / Math.Max(largura, altura);
            largura *= k; altura *= k;
        }
        var nome = Path.GetFileNameWithoutExtension(Caminho);
        rotulo ??= Paginas > 1 ? $"página {indice + 1}" : null;
        var destino = Path.Combine(pasta, rotulo is null ? $"{nome}.png" : $"{nome} - {rotulo}.png");
        await File.WriteAllBytesAsync(destino, await RenderizarAsync(pagina, largura, altura));
        return destino;
    }

    private static async Task<byte[]> RenderizarAsync(PdfPage pagina, double largura, double altura)
    {
        var opcoes = new PdfPageRenderOptions
        {
            DestinationWidth = (uint)Math.Max(1, largura),
            DestinationHeight = (uint)Math.Max(1, altura),
            BitmapEncoderId = BitmapEncoder.PngEncoderId,
        };
        using var imagem = new InMemoryRandomAccessStream();
        await pagina.RenderToStreamAsync(imagem, opcoes);
        imagem.Seek(0);
        using var ms = new MemoryStream();
        await imagem.AsStreamForRead().CopyToAsync(ms);
        return ms.ToArray();
    }

    public void Dispose() => _fluxo.Dispose();
}

public static class PdfParaImagens
{
    public static bool EhPdf(string caminho) =>
        Path.GetExtension(caminho).Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gera um PNG por página (todas) e devolve os caminhos, na ordem. Usado no autoteste.</summary>
    public static async Task<IReadOnlyList<string>> RenderizarAsync(string caminho, string pasta)
    {
        using var pdf = await DocumentoPdf.AbrirAsync(caminho);
        var arquivos = new List<string>();
        for (var i = 0; i < pdf.Paginas; i++) arquivos.Add(await pdf.SalvarPaginaAsync(i, pasta));
        return arquivos;
    }

    /// <summary>
    /// Tenta descobrir pelo nome do arquivo a faixa de folhas (ex.: "Livro B-12 F 150 a 200.pdf",
    /// "fls. 150-200") e, comparando com o número de páginas, se cada folha tem frente e verso.
    /// </summary>
    public static (int? PrimeiraFolha, int PaginasPorFolha) SugerirFolhas(string nomeArquivo, int paginas)
    {
        var nome = Path.GetFileNameWithoutExtension(nomeArquivo);
        const string Prefixo = @"(?:\bf|\bfl|\bfls|\bfolhas?)\.?\s*";
        const string Faixa = @"(\d{1,4})\s*(?:a|à|ate|até|-|–|_)\s*(\d{1,4})(?!\d)";
        // 1º "F 150 a 200" / "fls. 150-200"; 2º qualquer "150 a 200"; 3º só "F 150"
        var m = Regex.Match(nome, Prefixo + Faixa, RegexOptions.IgnoreCase);
        // "150 a 200" antes de "150-200": em "Livro 12 - 150 a 200" o traço separa o livro, não as folhas
        if (!m.Success) m = Regex.Match(nome, @"(?<!\d)(\d{1,4})\s*(?:a|à|ate|até)\s*(\d{1,4})(?!\d)", RegexOptions.IgnoreCase);
        if (!m.Success) m = Regex.Match(nome, @"(?<!\d)" + Faixa, RegexOptions.IgnoreCase);
        if (m.Success)
        {
            int de = int.Parse(m.Groups[1].Value), ate = int.Parse(m.Groups[2].Value);
            if (ate >= de)
            {
                var folhas = ate - de + 1;
                return (de, paginas >= folhas * 2 - 1 && paginas > folhas ? 2 : 1);
            }
        }
        m = Regex.Match(nome, Prefixo + @"(\d{1,4})(?!\d)", RegexOptions.IgnoreCase);
        return (m.Success ? int.Parse(m.Groups[1].Value) : null, 1);
    }

    /// <summary>Folha e lado de uma página, dada a folha da 1ª página do PDF.</summary>
    public static (int Folha, bool Verso) FolhaDaPagina(int indice, int primeiraFolha, int paginasPorFolha) =>
        (primeiraFolha + indice / paginasPorFolha, paginasPorFolha == 2 && indice % 2 == 1);

    /// <summary>Índices (a partir de 0) das páginas de uma folha; vazio se a folha não está no PDF.</summary>
    public static IReadOnlyList<int> PaginasDaFolha(int folha, int primeiraFolha, int paginasPorFolha, int totalPaginas)
    {
        var inicio = (folha - primeiraFolha) * paginasPorFolha;
        return Enumerable.Range(inicio, paginasPorFolha).Where(i => i >= 0 && i < totalPaginas).ToList();
    }
}
