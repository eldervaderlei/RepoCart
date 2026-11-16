using System.IO;
using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Services;
using ImageMagick;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace CertidaoInteiroTeor.App.Services;

/// <summary>
/// Segundo leitor offline: o OCR que já vem no Windows 10/11 (o mesmo da Conferência de Mandados).
/// Não informa a confiança de cada palavra; por isso a escolha entre ele e o leitor principal é
/// feita pela <see cref="PontuacaoLeitura"/>.
/// </summary>
public static class LeitorWindows
{
    private static OcrEngine? _motor;
    private static bool _tentou;
    private static readonly object Trava = new();

    /// <summary>Idioma do OCR do Windows (ex.: "pt-BR"); vazio se indisponível.</summary>
    public static string Idioma { get; private set; } = string.Empty;

    /// <summary>Confiança atribuída às palavras (o OCR do Windows não informa): acima do limite de [ilegível].</summary>
    private const float ConfiancaPadrao = 90f;

    private static OcrEngine? Motor()
    {
        lock (Trava)
        {
            if (_tentou) return _motor;
            _tentou = true;
            try
            {
                foreach (var tag in new[] { "pt-BR", "pt-PT", "pt" })
                {
                    var idioma = new Language(tag);
                    if (!OcrEngine.IsLanguageSupported(idioma)) continue;
                    _motor = OcrEngine.TryCreateFromLanguage(idioma);
                    if (_motor is not null) break;
                }
                // Sem o pacote de português, outro idioma leria mal os acentos: melhor não usar.
                if (_motor is not null) Idioma = _motor.RecognizerLanguage.LanguageTag;
            }
            catch (Exception)
            {
                _motor = null; // Windows antigo ou recurso desativado: segue só com o leitor principal
            }
            return _motor;
        }
    }

    public static bool Disponivel => Motor() is not null;

    /// <summary>Lê a página (ou as áreas marcadas) e aplica as mesmas regras do cartório. Null se indisponível ou falhar.</summary>
    public static TermoLido? Ler(PreparedImage imagem, IReadOnlyList<Retangulo> areas, int confiancaMinima, CancellationToken ct)
    {
        if (Motor() is not { } motor) return null;
        try
        {
            if (areas.Count == 0)
                return TermoTextBuilder.Montar(LerLinhas(motor, imagem, null, ct), null, confiancaMinima, filtrarColunaPrincipal: true);
            var termo = LerLinhas(motor, imagem, areas[0], ct);
            var averbacoes = areas.Skip(1).Select(a => LerLinhas(motor, imagem, a, ct)).ToList();
            return TermoTextBuilder.Montar(termo, averbacoes, confiancaMinima, filtrarColunaPrincipal: false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception)
        {
            return null; // o leitor principal continua valendo
        }
    }

    private static List<OcrLinha> LerLinhas(OcrEngine motor, PreparedImage imagem, Retangulo? area, CancellationToken ct)
    {
        using var img = new MagickImage(imagem.Jpeg);
        int x0 = 0, y0 = 0;
        if (area is { } r0)
        {
            var r = r0.Limitar((int)img.Width, (int)img.Height);
            if (r.Largura >= 20 && r.Altura >= 20)
            {
                img.Crop(new MagickGeometry(r.X, r.Y, (uint)r.Largura, (uint)r.Altura));
                img.ResetPage();
                x0 = r.X; y0 = r.Y;
            }
        }
        // O OCR do Windows tem tamanho máximo de imagem: reduz se precisar e converte as posições de volta.
        var maximo = (double)OcrEngine.MaxImageDimension;
        var escala = Math.Min(1.0, maximo / Math.Max(img.Width, img.Height));
        if (escala < 1.0) img.Resize(new Percentage(escala * 100));
        img.Format = MagickFormat.Png;
        var png = img.ToByteArray();

        var resultado = Task.Run(async () =>
        {
            using var fluxo = new InMemoryRandomAccessStream();
            using (var escritor = new DataWriter(fluxo.GetOutputStreamAt(0)))
            {
                escritor.WriteBytes(png);
                await escritor.StoreAsync();
                await escritor.FlushAsync();
                escritor.DetachStream();
            }
            fluxo.Seek(0);
            var decodificador = await BitmapDecoder.CreateAsync(fluxo);
            using var bitmap = await decodificador.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            return await motor.RecognizeAsync(bitmap);
        }, ct).GetAwaiter().GetResult();
        ct.ThrowIfCancellationRequested();

        var linhas = new List<OcrLinha>();
        foreach (var linha in resultado.Lines)
        {
            var palavras = linha.Words.Select(p => new OcrPalavra(p.Text, ConfiancaPadrao, new Retangulo(
                x0 + (int)(p.BoundingRect.X / escala), y0 + (int)(p.BoundingRect.Y / escala),
                Math.Max(1, (int)(p.BoundingRect.Width / escala)), Math.Max(1, (int)(p.BoundingRect.Height / escala))))).ToList();
            if (palavras.Count > 0) linhas.Add(new OcrLinha(palavras) { Alternativas = [linha.Text] });
        }
        return linhas;
    }
}
