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

    /// <summary>Qualidade do JPEG mantido em memória: alta, para não borrar as letras.</summary>
    public const uint QualidadeMaxima = 95;

    /// <summary>
    /// Limite por imagem enviada às IAs online. A Anthropic aceita até 5 MB por imagem; como a
    /// imagem vai em base64 (+33%), ficamos em ~3,7 MB de JPEG para caber em todos os serviços.
    /// </summary>
    public const int TamanhoMaximoEnvio = 3_700_000;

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

            // Foto JPEG que já está "em pé" e no tamanho permitido: fica exatamente como saiu da
            // câmera (sem recompressão). Só os metadados (EXIF/GPS) são removidos, sem tocar na imagem.
            if (imagem.Format is MagickFormat.Jpeg or MagickFormat.Jpg
                && imagem.Orientation is Orientation.TopLeft or Orientation.Undefined
                && imagem.ColorSpace is ColorSpace.sRGB or ColorSpace.RGB or ColorSpace.Gray
                && Math.Max(imagem.Width, imagem.Height) <= ladoMaximo
                && MelhoriaImagem.RemoverMetadadosSemPerda(dados) is { } original)
                return new PreparedImage(nome, original, (int)imagem.Width, (int)imagem.Height);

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

            // Uma única compressão, em qualidade alta. O limite das IAs online é tratado só no envio
            // (ParaEnvio), para que a imagem na tela e no OCR local fique sempre na melhor qualidade.
            imagem.Quality = QualidadeMaxima;
            var jpeg = imagem.ToByteArray();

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
        img.Quality = QualidadeMaxima;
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
        img.Quality = QualidadeMaxima;
        return img.ToByteArray(MagickFormat.Jpeg);
    }

    /// <summary>
    /// Imagem para enviar à IA online. Se já cabe no limite, vai exatamente como está (sem nova
    /// compressão). Se não cabe, primeiro baixa um pouco a qualidade (no máximo até 85) e só depois
    /// reduz o tamanho, aos poucos, até caber.
    /// </summary>
    public static byte[] ParaEnvio(byte[] jpeg, int limite = TamanhoMaximoEnvio)
    {
        if (jpeg.Length <= limite) return jpeg;
        using var img = new MagickImage(jpeg);
        foreach (var qualidade in new uint[] { 92, 88, 85 })
        {
            img.Quality = qualidade;
            var tentativa = img.ToByteArray(MagickFormat.Jpeg);
            if (tentativa.Length <= limite) return tentativa;
        }
        byte[] resultado = jpeg;
        for (var escala = 0.9; escala >= 0.3; escala -= 0.1)
        {
            using var menor = img.Clone();
            menor.Resize(new Percentage(escala * 100));
            menor.Quality = 88;
            resultado = menor.ToByteArray(MagickFormat.Jpeg);
            if (resultado.Length <= limite) break;
        }
        return resultado;
    }
}
