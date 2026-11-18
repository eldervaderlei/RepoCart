using CertidaoInteiroTeor.Core.Models;
using ImageMagick;

namespace CertidaoInteiroTeor.Core.Services;

/// <summary>Resultado da conferência de qualidade de uma foto.</summary>
public sealed record QualidadeFoto(double Nitidez, double Brilho, int LadoMaior, bool VeioDePdf)
{
    /// <summary>
    /// Abaixo disto a foto está claramente tremida/desfocada (variância do Laplaciano numa cópia de
    /// 1200 px). Medido: foto nítida ≈ 700–800; levemente borrada ≈ 50; bem borrada &lt; 10.
    /// </summary>
    public const double NitidezMinima = 25;
    /// <summary>Brilho do papel (90% mais claro da foto, 0–255). Papel bem iluminado fica acima de 180.</summary>
    public const double BrilhoMinimo = 120;
    public const int LadoMinimo = 2500;

    public bool Tremida => Nitidez < NitidezMinima;
    public bool Escura => Brilho < BrilhoMinimo;
    public bool PoucaResolucao => !VeioDePdf && LadoMaior < LadoMinimo;
    public bool Boa => !Tremida && !Escura && !PoucaResolucao;

    /// <summary>Aviso curto (para a miniatura) ou vazio se a foto está boa.</summary>
    public string Aviso => string.Join(" · ", Problemas());

    public IEnumerable<string> Problemas()
    {
        if (Tremida) yield return "parece tremida ou fora de foco";
        if (Escura) yield return "está escura";
        if (PoucaResolucao) yield return $"tem pouca resolução ({LadoMaior} px)";
    }
}

/// <summary>
/// Ferramentas para a foto chegar melhor à leitura: remover metadados sem perder qualidade,
/// conferir se a foto está boa, "melhorar" (fundo branco e texto nítido) e cortar/endireitar
/// a página como um aplicativo de digitalização.
/// </summary>
public static class MelhoriaImagem
{
    // ------------------------------------------------------------------ JPEG sem recompressão

    /// <summary>
    /// Remove EXIF/GPS/XMP/comentários de um JPEG sem recomprimir (copia os dados da imagem byte
    /// a byte). Mantém JFIF, perfil de cor (ICC) e o marcador Adobe. Devolve null se o arquivo não
    /// for um JPEG que dê para tratar assim.
    /// </summary>
    public static byte[]? RemoverMetadadosSemPerda(byte[] jpeg)
    {
        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8) return null;
        using var saida = new MemoryStream(jpeg.Length);
        saida.Write(jpeg, 0, 2);
        var i = 2;
        while (i + 4 <= jpeg.Length)
        {
            if (jpeg[i] != 0xFF) return null;
            var marcador = jpeg[i + 1];
            if (marcador == 0xFF) { i++; continue; } // bytes de preenchimento
            if (marcador == 0xDA)                    // início dos dados da imagem: copia o resto como está
            {
                saida.Write(jpeg, i, jpeg.Length - i);
                return saida.ToArray();
            }
            if (marcador is 0xD8 or 0xD9 or (>= 0xD0 and <= 0xD7) or 0x01) return null;
            var tamanho = (jpeg[i + 2] << 8) | jpeg[i + 3];
            if (tamanho < 2 || i + 2 + tamanho > jpeg.Length) return null;
            var manter = marcador switch
            {
                0xE0 or 0xE2 or 0xEE => true,        // JFIF, ICC (cores), Adobe (transformação de cor)
                >= 0xE1 and <= 0xEF => false,        // EXIF/GPS, XMP e outros metadados
                0xFE => false,                       // comentário
                _ => true,                           // tabelas e cabeçalho da imagem
            };
            if (manter) saida.Write(jpeg, i, 2 + tamanho);
            i += 2 + tamanho;
        }
        return null;
    }

    // ------------------------------------------------------------------ conferência de qualidade

    /// <summary>Mede nitidez e brilho numa cópia reduzida (rápido, alguns milissegundos).</summary>
    public static QualidadeFoto Avaliar(PreparedImage imagem, bool veioDePdf = false)
    {
        using var img = new MagickImage(imagem.Jpeg);
        var lado = (int)Math.Max(img.Width, img.Height);
        var (cinza, w, h) = Cinza(img, 1200);

        // Brilho do PAPEL: o tom no qual 90% dos pixels são mais escuros (a mesa em volta não atrapalha).
        var hist = new long[256];
        foreach (var v in cinza) hist[v]++;
        long acumulado = 0; var brilho = 255;
        for (var t = 0; t < 256; t++) { acumulado += hist[t]; if (acumulado >= 0.9 * cinza.Length) { brilho = t; break; } }

        // Variância do Laplaciano: foto nítida tem bordas fortes nas letras; tremida, não.
        double s = 0, s2 = 0; long n = 0;
        for (var y = 1; y < h - 1; y++)
            for (var x = 1; x < w - 1; x++)
            {
                var p = y * w + x;
                double l = 4 * cinza[p] - cinza[p - 1] - cinza[p + 1] - cinza[p - w] - cinza[p + w];
                s += l; s2 += l * l; n++;
            }
        var media = s / Math.Max(1, n);
        var variancia = s2 / Math.Max(1, n) - media * media;
        return new QualidadeFoto(variancia, brilho, lado, veioDePdf);
    }

    /// <summary>Cópia em tons de cinza (0–255) com o lado maior limitado.</summary>
    private static (byte[] Pixels, int Largura, int Altura) Cinza(MagickImage original, int ladoMaximo)
    {
        using var img = (MagickImage)original.Clone();
        if (Math.Max(img.Width, img.Height) > ladoMaximo)
            img.Resize(new MagickGeometry((uint)ladoMaximo, (uint)ladoMaximo) { Greater = true });
        img.Grayscale();
        var w = (int)img.Width; var h = (int)img.Height;
        var rgb = img.GetPixels().ToByteArray(PixelMapping.RGB)!;
        var cinza = new byte[w * h];
        for (var k = 0; k < cinza.Length; k++) cinza[k] = rgb[k * 3];
        return (cinza, w, h);
    }

    // ------------------------------------------------------------------ impressão matricial

    /// <summary>Acima disto, a tinta está em pontinhos soltos: texto de impressora matricial.</summary>
    public const double LimiarMatricial = 0.20; // medido: matricial 0,38–0,47; laser 0,02–0,05

    /// <summary>
    /// Fração da tinta que está em pontinhos isolados (componentes escuros bem pequenos), medida
    /// numa cópia de 2000 px. Impressora matricial: as letras são feitas de pontos → valor alto.
    /// Laser/jato de tinta/manuscrito: traços contínuos → valor baixo.
    /// </summary>
    public static double FracaoTintaEmPontos(PreparedImage imagem)
    {
        using var img = new MagickImage(imagem.Jpeg);
        img.Grayscale();
        using (var fundo = img.Clone())
        {
            fundo.Resize(new Percentage(10));
            fundo.Blur(0, 6);
            fundo.Resize(img.Width, img.Height);
            img.Composite(fundo, CompositeOperator.DivideSrc); // papel fica branco por igual
        }
        // Sempre no mesmo tamanho (2000 px, ampliando fotos pequenas): em foto de baixa resolução,
        // a compressão quebra as letras em pedacinhos que, sem ampliar, pareceriam pontos.
        if (Math.Max(img.Width, img.Height) < 2000)
            img.Resize(new MagickGeometry(2000, 2000) { Greater = false, Less = true });
        var (g, w, h) = Cinza(img, 2000);
        const int Escuro = 150;      // depois de igualar o fundo: tinta fica bem abaixo disto
        const int PontoMaximo = 12;  // pixels: maior que isto já é traço de letra
        var visto = new bool[w * h];
        var fila = new Stack<int>();
        long tintaTotal = 0, tintaEmPontos = 0;
        for (var inicio = 0; inicio < g.Length; inicio++)
        {
            if (visto[inicio] || g[inicio] >= Escuro) continue;
            var tamanho = 0;
            visto[inicio] = true; fila.Push(inicio);
            while (fila.Count > 0)
            {
                var p = fila.Pop(); tamanho++;
                int x = p % w, y = p / w;
                for (var dy = -1; dy <= 1; dy++)
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        var q = ny * w + nx;
                        if (!visto[q] && g[q] < Escuro) { visto[q] = true; fila.Push(q); }
                    }
            }
            // Componentes enormes (bordas, sombra, mesa) não são texto.
            if (tamanho > w * h / 50) continue;
            tintaTotal += tamanho;
            if (tamanho <= PontoMaximo) tintaEmPontos += tamanho;
        }
        return tintaTotal == 0 ? 0 : (double)tintaEmPontos / tintaTotal;
    }

    public static bool PareceImpressaoMatricial(PreparedImage imagem) => FracaoTintaEmPontos(imagem) >= LimiarMatricial;

    /// <summary>
    /// Une os pontinhos da impressão matricial em traços contínuos (desfoque leve, proporcional ao
    /// tamanho da foto). Medido numa página real: leitura local de 21% para 81% de acerto.
    /// </summary>
    public static PreparedImage UnirPontosMatricial(PreparedImage imagem)
    {
        using var img = new MagickImage(imagem.Jpeg);
        img.Grayscale();
        img.Blur(0, 1.5 * Math.Max(img.Width, img.Height) / 2000.0);
        img.Quality = ImagePreprocessor.QualidadeMaxima;
        return imagem with { Jpeg = img.ToByteArray(MagickFormat.Jpeg) };
    }

    // ------------------------------------------------------------------ melhorar imagem

    /// <summary>
    /// "Melhorar imagem": tons de cinza, fundo do papel uniforme e branco (tira sombra e papel
    /// amarelado), contraste nas letras, nitidez e correção de leve inclinação. Em texto de
    /// impressora matricial, apenas une os pontinhos das letras.
    /// </summary>
    public static PreparedImage Melhorar(PreparedImage imagem)
    {
        // Impressora matricial: clarear o fundo apaga os pontinhos fracos (medido: 21% → 5% de acerto).
        // O que funciona é só unir os pontos (21% → 81%).
        if (PareceImpressaoMatricial(imagem)) return UnirPontosMatricial(imagem);

        using var img = new MagickImage(imagem.Jpeg);
        img.Grayscale();
        using (var fundo = img.Clone())
        {
            fundo.Resize(new Percentage(20));
            fundo.Blur(0, 10);
            fundo.Resize(img.Width, img.Height);
            img.Composite(fundo, CompositeOperator.DivideSrc);
        }
        img.Level(new Percentage(12), new Percentage(93));
        img.UnsharpMask(0, 1.2, 1.0, 0.02);
        img.BackgroundColor = MagickColors.White;
        img.Deskew(new Percentage(40));
        img.ResetPage();
        img.Quality = ImagePreprocessor.QualidadeMaxima;
        return imagem with { Jpeg = img.ToByteArray(MagickFormat.Jpeg), Largura = (int)img.Width, Altura = (int)img.Height };
    }

    /// <summary>
    /// Melhoria automática ao abrir a foto: recorta/endireita a página (se achar a borda) e, se não
    /// for impressão matricial, uniformiza a luz, dá contraste e nitidez e corrige a inclinação.
    /// Devolve null quando não há nada a melhorar com segurança.
    /// </summary>
    public static PreparedImage? MelhorarAutomaticamente(PreparedImage imagem)
    {
        var atual = CortarEEndireitar(imagem) ?? imagem;
        if (!PareceImpressaoMatricial(atual)) atual = Melhorar(atual);
        return ReferenceEquals(atual, imagem) ? null : atual with { NomeOriginal = imagem.NomeOriginal };
    }

    // ------------------------------------------------------------------ cortar e endireitar

    /// <summary>Cantos da página encontrados na foto (em pixels da foto), no sentido horário a partir do canto superior esquerdo.</summary>
    public sealed record Cantos((double X, double Y) SuperiorEsquerdo, (double X, double Y) SuperiorDireito,
        (double X, double Y) InferiorDireito, (double X, double Y) InferiorEsquerdo);

    /// <summary>
    /// Procura a página (região clara) sobre o fundo (mesa, mais escura). Devolve null quando não
    /// dá para achar com segurança: página já ocupando a foto toda, fundo claro demais etc.
    /// </summary>
    public static Cantos? EncontrarPagina(PreparedImage imagem)
    {
        using var img = new MagickImage(imagem.Jpeg);
        const int Lado = 800;
        var (cinza, w, h) = Cinza(img, Lado);
        var k = (double)Math.Max(img.Width, img.Height) / Math.Max(w, h);

        var suave = Suavizar(cinza, w, h);
        var limiar = Otsu(suave);
        var claro = new bool[w * h];
        for (var p = 0; p < claro.Length; p++) claro[p] = suave[p] > limiar;

        // Maior região clara conectada = a página.
        var rotulo = new int[w * h];
        int melhor = 0, melhorTamanho = 0, atual = 0;
        var fila = new Queue<int>();
        for (var inicio = 0; inicio < claro.Length; inicio++)
        {
            if (!claro[inicio] || rotulo[inicio] != 0) continue;
            atual++;
            var tamanho = 0;
            rotulo[inicio] = atual; fila.Enqueue(inicio);
            while (fila.Count > 0)
            {
                var p = fila.Dequeue(); tamanho++;
                int x = p % w, y = p / w;
                void Tentar(int q) { if (claro[q] && rotulo[q] == 0) { rotulo[q] = atual; fila.Enqueue(q); } }
                if (x > 0) Tentar(p - 1);
                if (x < w - 1) Tentar(p + 1);
                if (y > 0) Tentar(p - w);
                if (y < h - 1) Tentar(p + w);
            }
            if (tamanho > melhorTamanho) { melhorTamanho = tamanho; melhor = atual; }
        }
        var fracao = (double)melhorTamanho / (w * h);
        if (melhor == 0 || fracao < 0.15) return null;

        // A página não pode encostar em quase toda a borda da foto (aí não há fundo para cortar).
        int bordaTocada = 0, bordaTotal = 0;
        for (var x = 0; x < w; x++) { bordaTotal += 2; if (rotulo[x] == melhor) bordaTocada++; if (rotulo[(h - 1) * w + x] == melhor) bordaTocada++; }
        for (var y = 0; y < h; y++) { bordaTotal += 2; if (rotulo[y * w] == melhor) bordaTocada++; if (rotulo[y * w + w - 1] == melhor) bordaTocada++; }
        if ((double)bordaTocada / bordaTotal > 0.6) return null;

        // Cantos: extremos de x+y e x−y da região.
        (int X, int Y) se = (0, 0), sd = (0, 0), id = (0, 0), ie = (0, 0);
        int minSoma = int.MaxValue, maxSoma = int.MinValue, minDif = int.MaxValue, maxDif = int.MinValue;
        for (var p = 0; p < rotulo.Length; p++)
        {
            if (rotulo[p] != melhor) continue;
            int x = p % w, y = p / w, soma = x + y, dif = x - y;
            if (soma < minSoma) { minSoma = soma; se = (x, y); }
            if (soma > maxSoma) { maxSoma = soma; id = (x, y); }
            if (dif > maxDif) { maxDif = dif; sd = (x, y); }
            if (dif < minDif) { minDif = dif; ie = (x, y); }
        }

        var areaQuad = AreaQuadrilatero(se, sd, id, ie);
        if (areaQuad < 0.15 * w * h || areaQuad > 0.97 * w * h) return null;
        // A região precisa preencher bem o quadrilátero (senão não é uma folha retangular).
        if (melhorTamanho < 0.8 * areaQuad) return null;

        (double, double) Esc((int X, int Y) c) => (c.X * k, c.Y * k);
        return new Cantos(Esc(se), Esc(sd), Esc(id), Esc(ie));
    }

    /// <summary>Corta a página e corrige a perspectiva. Null = página não encontrada (a foto fica como está).</summary>
    public static PreparedImage? CortarEEndireitar(PreparedImage imagem)
    {
        if (EncontrarPagina(imagem) is not { } c) return null;

        static double Dist((double X, double Y) a, (double X, double Y) b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
        var largura = Math.Max(Dist(c.SuperiorEsquerdo, c.SuperiorDireito), Dist(c.InferiorEsquerdo, c.InferiorDireito));
        var altura = Math.Max(Dist(c.SuperiorEsquerdo, c.InferiorEsquerdo), Dist(c.SuperiorDireito, c.InferiorDireito));
        if (largura < 200 || altura < 200) return null;

        using var img = new MagickImage(imagem.Jpeg);
        img.VirtualPixelMethod = VirtualPixelMethod.White;
        double[] argumentos =
        [
            c.SuperiorEsquerdo.X, c.SuperiorEsquerdo.Y, 0, 0,
            c.SuperiorDireito.X, c.SuperiorDireito.Y, largura, 0,
            c.InferiorDireito.X, c.InferiorDireito.Y, largura, altura,
            c.InferiorEsquerdo.X, c.InferiorEsquerdo.Y, 0, altura,
        ];
        img.Distort(new DistortSettings(DistortMethod.Perspective)
        {
            Viewport = new MagickGeometry(0, 0, (uint)Math.Round(largura), (uint)Math.Round(altura)),
        }, argumentos);
        img.ResetPage();
        img.Quality = ImagePreprocessor.QualidadeMaxima;
        return imagem with { Jpeg = img.ToByteArray(MagickFormat.Jpeg), Largura = (int)img.Width, Altura = (int)img.Height };
    }

    private static byte[] Suavizar(byte[] g, int w, int h)
    {
        // Média 5×5 (tira o texto de dentro da página, para ela virar uma região clara única).
        var tmp = new int[w * h];
        var saida = new byte[w * h];
        const int r = 2;
        for (var y = 0; y < h; y++)
        {
            int acc = 0;
            for (var x = -r; x <= r; x++) acc += g[y * w + Math.Clamp(x, 0, w - 1)];
            for (var x = 0; x < w; x++)
            {
                tmp[y * w + x] = acc;
                acc += g[y * w + Math.Min(x + r + 1, w - 1)] - g[y * w + Math.Max(x - r, 0)];
            }
        }
        for (var x = 0; x < w; x++)
        {
            int acc = 0;
            for (var y = -r; y <= r; y++) acc += tmp[Math.Clamp(y, 0, h - 1) * w + x];
            for (var y = 0; y < h; y++)
            {
                saida[y * w + x] = (byte)(acc / 25);
                acc += tmp[Math.Min(y + r + 1, h - 1) * w + x] - tmp[Math.Max(y - r, 0) * w + x];
            }
        }
        return saida;
    }

    /// <summary>Limiar de Otsu: separa automaticamente "claro" (página) de "escuro" (fundo).</summary>
    private static int Otsu(byte[] g)
    {
        var hist = new long[256];
        foreach (var v in g) hist[v]++;
        long total = g.Length; double somaTotal = 0;
        for (var t = 0; t < 256; t++) somaTotal += t * hist[t];
        double somaFundo = 0, melhorVar = -1; long pesoFundo = 0; var melhor = 128;
        for (var t = 0; t < 256; t++)
        {
            pesoFundo += hist[t];
            if (pesoFundo == 0) continue;
            var pesoFrente = total - pesoFundo;
            if (pesoFrente == 0) break;
            somaFundo += t * hist[t];
            var mFundo = somaFundo / pesoFundo;
            var mFrente = (somaTotal - somaFundo) / pesoFrente;
            var v = (double)pesoFundo * pesoFrente * (mFundo - mFrente) * (mFundo - mFrente);
            if (v > melhorVar) { melhorVar = v; melhor = t; }
        }
        return melhor;
    }

    private static double AreaQuadrilatero((int X, int Y) a, (int X, int Y) b, (int X, int Y) c, (int X, int Y) d) =>
        Math.Abs((a.X * b.Y - b.X * a.Y) + (b.X * c.Y - c.X * b.Y) + (c.X * d.Y - d.X * c.Y) + (d.X * a.Y - a.X * d.Y)) / 2.0;
}
