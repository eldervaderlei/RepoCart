using CertidaoInteiroTeor.Core.Errors;
using CertidaoInteiroTeor.Core.Models;
using ImageMagick;

namespace CertidaoInteiroTeor.Core.Services;

/// <summary>
/// Prepara as fotos para envio: corrige a rotação EXIF, converte HEIC/PNG para JPEG
/// e limita o lado maior. Tudo em memória; nada é gravado em disco.
/// </summary>
public sealed class ImagePreprocessor
{
    public static readonly IReadOnlySet<string> ExtensoesSuportadas =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".heic", ".heif" };

    /// <summary>Limite do arquivo original, para evitar abrir algo que não é foto.</summary>
    public const long TamanhoMaximoArquivo = 60L * 1024 * 1024;

    /// <summary>Limite por imagem aceito pela API (base64), com folga.</summary>
    private const int TamanhoMaximoJpeg = 4_500_000;

    public static bool ExtensaoSuportada(string caminho) =>
        ExtensoesSuportadas.Contains(Path.GetExtension(caminho));

    public PreparedImage Preparar(string caminho, int ladoMaximo = 2000)
    {
        var info = new FileInfo(caminho);
        var nome = info.Name;
        if (!info.Exists)
            throw new CertidaoException(CertidaoErrorKind.ImagemInvalida, $"Arquivo não encontrado: {nome}");
        if (!ExtensaoSuportada(caminho))
            throw new CertidaoException(CertidaoErrorKind.ImagemInvalida,
                $"Formato não suportado: {nome}. Use JPG, PNG ou HEIC.");
        if (info.Length > TamanhoMaximoArquivo)
            throw new CertidaoException(CertidaoErrorKind.ImagemInvalida, $"Arquivo muito grande: {nome}.");

        return Preparar(File.ReadAllBytes(caminho), nome, ladoMaximo);
    }

    public PreparedImage Preparar(byte[] dados, string nome, int ladoMaximo = 2000)
    {
        if (ladoMaximo < 500) ladoMaximo = 500;
        try
        {
            using var imagem = new MagickImage(dados);

            imagem.AutoOrient();                 // aplica a orientação EXIF (foto de celular)
            imagem.Strip();                      // remove EXIF/GPS e demais metadados
            imagem.ColorSpace = ColorSpace.sRGB;
            imagem.BackgroundColor = MagickColors.White;
            imagem.Alpha(AlphaAction.Remove);    // PNG com transparência -> fundo branco

            if (Math.Max(imagem.Width, imagem.Height) > ladoMaximo)
            {
                var geometria = new MagickGeometry((uint)ladoMaximo, (uint)ladoMaximo) { Greater = true };
                imagem.Resize(geometria);
            }

            imagem.Format = MagickFormat.Jpeg;
            imagem.Settings.Interlace = Interlace.NoInterlace;

            byte[] jpeg = [];
            foreach (var qualidade in new uint[] { 90, 85, 80, 72 })
            {
                imagem.Quality = qualidade;
                jpeg = imagem.ToByteArray();
                if (jpeg.Length <= TamanhoMaximoJpeg) break;
            }

            return new PreparedImage(nome, jpeg, (int)imagem.Width, (int)imagem.Height);
        }
        catch (MagickException ex)
        {
            throw new CertidaoException(CertidaoErrorKind.ImagemInvalida,
                $"Não foi possível abrir a imagem \"{nome}\". Verifique se o arquivo é uma foto válida (JPG, PNG ou HEIC).", ex);
        }
    }

    /// <summary>Gira a imagem 90° no sentido horário (para fotos sem EXIF que chegaram deitadas).</summary>
    public PreparedImage Girar90(PreparedImage imagem, bool horario = true)
    {
        using var img = new MagickImage(imagem.Jpeg);
        img.Rotate(horario ? 90 : -90);
        img.Quality = 90;
        return imagem with { Jpeg = img.ToByteArray(), Largura = (int)img.Width, Altura = (int)img.Height };
    }

    /// <summary>Recorta uma área da foto (para enviar só o termo/averbação à IA online).</summary>
    public byte[] Recortar(PreparedImage imagem, Retangulo area)
    {
        using var img = new MagickImage(imagem.Jpeg);
        var r = area.Limitar((int)img.Width, (int)img.Height);
        if (r.Largura < 20 || r.Altura < 20) return imagem.Jpeg;
        img.Crop(new MagickGeometry(r.X, r.Y, (uint)r.Largura, (uint)r.Altura));
        img.ResetPage();
        img.Quality = 90;
        return img.ToByteArray(MagickFormat.Jpeg);
    }
}
