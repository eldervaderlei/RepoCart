using CertidaoInteiroTeor.Core.Errors;
using CertidaoInteiroTeor.Core.Models;
using ImageMagick;
using RapidOcrNet;
using SkiaSharp;
using Tesseract;

namespace CertidaoInteiroTeor.Core.Ocr;

/// <summary>
/// Leitura local com dois motores gratuitos:
/// 1. PaddleOCR (PP-OCRv5 latino) encontra cada linha do livro, mesmo inclinada ou curva perto da lombada;
/// 2. cada linha é "endireitada" e lida pelo Tesseract (português) e também pelo PaddleOCR;
/// 3. onde os dois concordam, a palavra é aceita; onde discordam, vale a leitura mais segura, e
///    se nenhum dos dois tem segurança a palavra recebe confiança baixa (vira [ilegível]).
/// Nada sai do computador.
/// </summary>
public sealed class LeitorHibrido : IDisposable
{
    /// <summary>Parâmetros de tratamento de imagem (ajustados por medição com fotos reais).</summary>
    public static class Ajustes
    {
        public static bool UniformizarIluminacao { get; set; } = Env("CIT_ILUM", false);
        public static double Escala { get; set; } = EnvD("CIT_ESCALA", 1.0);
        public static bool BinarizarLinha { get; set; } = Env("CIT_BIN", false);
        public static int AlturaLinha { get; set; } = (int)EnvD("CIT_ALTURA", 64);
        public static int LadoMaximoDeteccao { get; set; } = (int)EnvD("CIT_DET", 3200);
        public static bool Nitidez { get; set; } = Env("CIT_NITIDEZ", false);
        public static bool Endireitar { get; set; } = Env("CIT_DESKEW", false);
        /// <summary>Só para medições: caminho de outro modelo de detecção de linhas (ONNX).</summary>
        public static string? ModeloDeteccao { get; set; } = Environment.GetEnvironmentVariable("CIT_DET_MODELO");
        public static bool Resgate { get; set; } = Env("CIT_RESGATE", false);
        /// <summary>Lado maior com que a foto é lida: fotos menores são ampliadas (até 2×) até este tamanho.</summary>
        public static int LadoAlvo { get; set; } = (int)EnvD("CIT_ALVO", 3200);

        private static bool Env(string n, bool padrao) => Environment.GetEnvironmentVariable(n) is { } v ? v == "1" : padrao;
        private static double EnvD(string n, double padrao) =>
            double.TryParse(Environment.GetEnvironmentVariable(n), System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : padrao;
    }

    private static int AlturaLinhaTesseract => Ajustes.AlturaLinha;
    private static int LadoMaximoDeteccao => Ajustes.LadoMaximoDeteccao;

    private readonly object _trava = new();
    private RapidOcr? _paddle;
    private TesseractEngine? _tesseract;

    public IReadOnlyList<OcrLinha> Ler(PreparedImage imagem, Retangulo? area = null, CancellationToken cancelamento = default) =>
        Ler(imagem, area, Ajustes.Endireitar, cancelamento);

    /// <param name="endireitar">Corrige a inclinação da página antes de ler (foto tirada de lado).</param>
    public IReadOnlyList<OcrLinha> Ler(PreparedImage imagem, Retangulo? area, bool endireitar, CancellationToken cancelamento = default)
    {
        lock (_trava)
        {
            IniciarMotores();
            try
            {
                return LerInterno(imagem, area, endireitar, cancelamento);
            }
            catch (MagickException ex)
            {
                throw new CertidaoException(CertidaoErrorKind.ImagemInvalida, $"Não foi possível processar a imagem \"{imagem.NomeOriginal}\".", ex);
            }
        }
    }

    private List<OcrLinha> LerInterno(PreparedImage imagem, Retangulo? area, bool endireitar, CancellationToken ct)
    {
        using var cinza = new MagickImage(imagem.Jpeg);
        if (area is { } a)
        {
            var r = a.Limitar((int)cinza.Width, (int)cinza.Height);
            if (r.Largura >= 20 && r.Altura >= 20)
            {
                cinza.Crop(new MagickGeometry(r.X, r.Y, (uint)r.Largura, (uint)r.Altura));
                cinza.ResetPage();
            }
        }

        // Tratamento da foto inteira (antes de detectar e ler).
        // Resolução é o que mais pesa na leitura (medido): fotos pequenas são ampliadas até o lado alvo.
        var ladoMaior = Math.Max(cinza.Width, cinza.Height);
        var escala = Ajustes.Escala > 1.01 ? Ajustes.Escala : Math.Clamp((double)Ajustes.LadoAlvo / ladoMaior, 1.0, 2.0);
        if (escala > 1.01) cinza.Resize(new Percentage(escala * 100));
        if (Ajustes.UniformizarIluminacao)
        {
            cinza.Grayscale();
            using var fundo = cinza.Clone();
            fundo.Resize(new Percentage(20));
            fundo.Blur(0, 10);
            fundo.Resize(cinza.Width, cinza.Height);
            cinza.Composite(fundo, CompositeOperator.DivideSrc);
            cinza.Level(new Percentage(10), new Percentage(95));
        }
        if (Ajustes.Nitidez) cinza.UnsharpMask(0, 1.2, 1.0, 0.02);
        if (endireitar)
        {
            cinza.BackgroundColor = MagickColors.White;
            cinza.Deskew(new Percentage(40));
            cinza.ResetPage();
        }

        var segmentos = Processar(cinza, 0, ct);
        return MontarLinhas(segmentos);
    }

    /// <summary>
    /// Detecta e lê as linhas da imagem. Na primeira passada, regiões em que a detecção saiu ruim
    /// (caixas com 2+ linhas grudadas ou leitura fraca — comum quando a página está inclinada ou curva)
    /// são recortadas, endireitadas pela inclinação local e lidas de novo.
    /// </summary>
    private List<Segmento> Processar(MagickImage imagem, int profundidade, CancellationToken ct)
    {
        imagem.Format = MagickFormat.Png;
        using var bmp = SKBitmap.Decode(imagem.ToByteArray())
            ?? throw new CertidaoException(CertidaoErrorKind.ImagemInvalida, "Não foi possível processar a imagem.");
        var opcoes = RapidOcrOptions.Default with
        {
            ImgResize = (int)Math.Min(LadoMaximoDeteccao, Math.Max(imagem.Width, imagem.Height)),
            ReturnWordBox = true,
        };
        var resultado = _paddle!.Detect(bmp, opcoes);
        ct.ThrowIfCancellationRequested();

        using var cinza = (MagickImage)imagem.Clone();
        cinza.Grayscale();

        var blocos = resultado.TextBlocks
            .Select(b => (Bloco: b, Pontos: b.BoxPoints.Select(p => (X: (double)p.X, Y: (double)p.Y)).ToArray()))
            .Where(b => b.Pontos.Length == 4)
            .ToList();

        // Altura típica de UMA linha: mediana das caixas lidas com segurança pelo PaddleOCR.
        var alturasBoas = blocos.Where(b => MediaPaddle(b.Bloco) >= 0.8 && (b.Bloco.Text?.Length ?? 0) >= 10)
            .Select(b => Distancia(b.Pontos[1], b.Pontos[2])).OrderBy(h => h).ToList();
        var alturaLinha = alturasBoas.Count > 0 ? alturasBoas[alturasBoas.Count / 2] : 0;

        var segmentos = new List<Segmento>();
        var fracos = new List<(double X0, double Y0, double X1, double Y1)>();
        foreach (var (bloco, pontos) in blocos)
        {
            ct.ThrowIfCancellationRequested();
            var altura = Distancia(pontos[1], pontos[2]);
            var media = MediaPaddle(bloco);
            var grudada = alturaLinha > 0 && altura >= 1.6 * alturaLinha && media < 0.8;

            if (Ajustes.Resgate && profundidade == 0 && alturaLinha > 0 && (grudada || (media < 0.6 && (bloco.Text?.Length ?? 0) >= 8)))
            {
                fracos.Add((pontos.Min(p => p.X), pontos.Min(p => p.Y), pontos.Max(p => p.X), pontos.Max(p => p.Y)));
                continue;
            }

            if (grudada)
            {
                segmentos.AddRange(LerBlocoComTesseract(cinza, pontos));
                continue;
            }

            var palavrasPaddle = (bloco.WordResults ?? [])
                .Where(w => !string.IsNullOrWhiteSpace(w.Text))
                .Select(w => new Token(w.Text.Trim(), (float)(w.Score * 100)))
                .ToList();
            if (palavrasPaddle.Count == 0 && !string.IsNullOrWhiteSpace(bloco.Text))
                palavrasPaddle = bloco.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => new Token(t, (float)(media * 100))).ToList();

            // Caixa "em pé" = texto na vertical (etiqueta na margem): testa os dois sentidos de leitura.
            var quad = pontos;
            List<Token> palavrasTesseract;
            if (Distancia(pontos[1], pontos[2]) > 2 * Distancia(pontos[0], pontos[1]))
            {
                var sobe = new[] { pontos[3], pontos[0], pontos[1], pontos[2] };   // lido de baixo para cima
                var desce = new[] { pontos[1], pontos[2], pontos[3], pontos[0] };  // lido de cima para baixo
                var tSobe = LerComTesseract(cinza, sobe, PageSegMode.SingleLine).SelectMany(l => l.Tokens).ToList();
                var tDesce = LerComTesseract(cinza, desce, PageSegMode.SingleLine).SelectMany(l => l.Tokens).ToList();
                var cSobe = tSobe.Count == 0 ? 0 : tSobe.Average(t => t.Confianca);
                var cDesce = tDesce.Count == 0 ? 0 : tDesce.Average(t => t.Confianca);
                (quad, palavrasTesseract) = cSobe >= cDesce ? (sobe, tSobe) : (desce, tDesce);
            }
            else
            {
                palavrasTesseract = LerComTesseract(cinza, pontos, PageSegMode.SingleLine).SelectMany(l => l.Tokens).ToList();
            }

            var finais = Combinar(palavrasTesseract, palavrasPaddle);
            if (finais.Count == 0) continue;
            segmentos.Add(new Segmento(quad, finais)
            {
                Brutos = [string.Join(' ', palavrasTesseract.Select(t => t.Texto)), bloco.Text ?? string.Empty],
            });
        }

        // Resgate das regiões ruins: recorta, endireita e lê de novo.
        foreach (var r in AgruparRegioes(fracos, alturaLinha, imagem.Width, imagem.Height))
        {
            ct.ThrowIfCancellationRequested();
            using var recorte = (MagickImage)imagem.CloneArea(new MagickGeometry((int)r.X0, (int)r.Y0, (uint)(r.X1 - r.X0), (uint)(r.Y1 - r.Y0)));
            recorte.ResetPage();
            recorte.BackgroundColor = MagickColors.White;
            recorte.Deskew(new Percentage(40));
            recorte.ResetPage();
            if (recorte.Width < 1600) recorte.Resize(new Percentage(Math.Min(200.0, 1600.0 * 100 / recorte.Width)));
            var fx = (r.X1 - r.X0) / recorte.Width;
            var fy = (r.Y1 - r.Y0) / recorte.Height;

            var lidos = Processar(recorte, 1, ct);
            segmentos.RemoveAll(sg =>
            {
                var cx = (sg.Esquerda + sg.Direita) / 2; var cy = sg.CentroEm(cx);
                return cx >= r.X0 && cx <= r.X1 && cy >= r.Y0 && cy <= r.Y1;
            });
            segmentos.AddRange(lidos.Select(sg => sg with
            {
                Pontos = sg.Pontos.Select(p => (r.X0 + p.X * fx, r.Y0 + p.Y * fy)).ToArray(),
            }));
        }

        return segmentos;
    }

    /// <summary>Junta caixas ruins próximas numa região retangular (com uma margem).</summary>
    private static List<(double X0, double Y0, double X1, double Y1)> AgruparRegioes(
        List<(double X0, double Y0, double X1, double Y1)> caixas, double alturaLinha, double largura, double altura)
    {
        var regioes = new List<(double X0, double Y0, double X1, double Y1)>();
        foreach (var c in caixas.OrderBy(c => c.Y0))
        {
            var i = regioes.FindIndex(r => c.Y0 <= r.Y1 + alturaLinha && c.X0 <= r.X1 && c.X1 >= r.X0);
            if (i < 0) regioes.Add(c);
            else regioes[i] = (Math.Min(regioes[i].X0, c.X0), Math.Min(regioes[i].Y0, c.Y0), Math.Max(regioes[i].X1, c.X1), Math.Max(regioes[i].Y1, c.Y1));
        }
        var m = alturaLinha * 0.6;
        return regioes
            .Select(r => (Math.Max(0, r.X0 - m), Math.Max(0, r.Y0 - m), Math.Min(largura, r.X1 + m), Math.Min(altura, r.Y1 + m)))
            .Where(r => r.Item3 - r.Item1 > 40 && r.Item4 - r.Item2 > 20)
            .ToList();
    }

    // ---------- Tesseract numa linha só ----------

    private static double MediaPaddle(TextBlock bloco) =>
        bloco.CharScores is { Length: > 0 } cs ? cs.Average() : 0;

    /// <summary>Bloco com várias linhas: cada linha que o Tesseract encontrar vira um segmento.</summary>
    private IEnumerable<Segmento> LerBlocoComTesseract(MagickImage cinza, (double X, double Y)[] p)
    {
        foreach (var linha in LerComTesseract(cinza, p, PageSegMode.SingleBlock))
        {
            if (linha.Tokens.Count == 0) continue;
            // Faixa da linha dentro do quadrilátero (proporção vertical no bloco endireitado).
            (double X, double Y) Lerp((double X, double Y) a, (double X, double Y) b, double f) => (a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
            var f0 = Math.Clamp(linha.Topo, 0, 1); var f1 = Math.Clamp(linha.Base, 0, 1);
            var pontos = new[] { Lerp(p[0], p[3], f0), Lerp(p[1], p[2], f0), Lerp(p[1], p[2], f1), Lerp(p[0], p[3], f1) };
            // Só o Tesseract leu: confiança limitada para pedir conferência quando fraca.
            yield return new Segmento(pontos, linha.Tokens.Select(t => t with { Confianca = Math.Min(t.Confianca, 85) }).ToList());
        }
    }

    private sealed record LinhaTesseract(List<Token> Tokens, double Topo, double Base);

    /// <summary>Endireita o quadrilátero e lê com o Tesseract. Topo/Base de cada linha são frações (0–1) da altura.</summary>
    private List<LinhaTesseract> LerComTesseract(MagickImage cinza, (double X, double Y)[] p, PageSegMode modo)
    {
        var largura = Distancia(p[0], p[1]);
        var altura = Distancia(p[1], p[2]);
        if (largura < 12 || altura < 6) return [];

        // Recorta o retângulo envolvente (barato) e então corrige a perspectiva só dessa parte.
        var x0 = (int)Math.Max(0, p.Min(q => q.X) - 2);
        var y0 = (int)Math.Max(0, p.Min(q => q.Y) - 2);
        var x1 = (int)Math.Min(cinza.Width, p.Max(q => q.X) + 2);
        var y1 = (int)Math.Min(cinza.Height, p.Max(q => q.Y) + 2);
        if (x1 - x0 < 8 || y1 - y0 < 4) return [];

        using var img = (MagickImage)cinza.CloneArea(new MagickGeometry(x0, y0, (uint)(x1 - x0), (uint)(y1 - y0)));
        img.ResetPage();
        var w = Math.Max(8, (int)largura);
        var h = Math.Max(4, (int)altura);
        img.VirtualPixelMethod = VirtualPixelMethod.White;
        img.Distort(DistortMethod.Perspective,
        [
            p[0].X - x0, p[0].Y - y0, 0, 0,
            p[1].X - x0, p[1].Y - y0, w, 0,
            p[2].X - x0, p[2].Y - y0, w, h,
            p[3].X - x0, p[3].Y - y0, 0, h,
        ]);
        img.Crop(new MagickGeometry(0, 0, (uint)w, (uint)h));
        img.ResetPage();

        // Linha única: ~64 px de altura. Bloco: escala equivalente (altura de linha ~ alturaLinha).
        var escala = modo == PageSegMode.SingleLine ? AlturaLinhaTesseract / (double)h : Math.Min(4.0, 2.2 * AlturaLinhaTesseract / Math.Max(1.0, h));
        if (modo != PageSegMode.SingleLine) escala = Math.Clamp(escala, 1.0, 4.0);
        img.Resize((uint)Math.Max(8, w * escala), (uint)Math.Max(8, h * escala));
        img.Normalize();
        if (Ajustes.BinarizarLinha)
        {
            // Preto no branco: limiar automático (Otsu) na linha já endireitada.
            img.AutoThreshold(AutoThresholdMethod.OTSU);
        }
        img.Format = MagickFormat.Png;
        var alturaFinal = (double)img.Height;

        using var pix = Pix.LoadFromMemory(img.ToByteArray());
        using var pagina = _tesseract!.Process(pix, modo);
        var linhas = new List<LinhaTesseract>();
        var atual = new List<Token>();
        double topo = 0, baseLinha = 1;
        using var it = pagina.GetIterator();
        it.Begin();
        do
        {
            if (it.IsAtBeginningOf(PageIteratorLevel.TextLine))
            {
                if (atual.Count > 0) linhas.Add(new LinhaTesseract(atual, topo, baseLinha));
                atual = [];
                if (it.TryGetBoundingBox(PageIteratorLevel.TextLine, out var r))
                {
                    topo = r.Y1 / alturaFinal; baseLinha = r.Y2 / alturaFinal;
                }
            }
            var t = it.GetText(PageIteratorLevel.Word);
            if (!string.IsNullOrWhiteSpace(t)) atual.Add(new Token(t.Trim(), it.GetConfidence(PageIteratorLevel.Word)));
        }
        while (it.Next(PageIteratorLevel.Word));
        if (atual.Count > 0) linhas.Add(new LinhaTesseract(atual, topo, baseLinha));
        return linhas;
    }

    // ---------- Combinação ----------

    private static readonly char[] ArtefatosDeMargem = ['|', '[', ']', '{', '}', '¦'];

    /// <summary>
    /// Alinha as palavras dos dois motores (maior subsequência comum) e decide cada trecho.
    /// </summary>
    public static List<Token> Combinar(IReadOnlyList<Token> tesseract, IReadOnlyList<Token> paddle)
    {
        var t = LimparArtefatos(tesseract, paddle);
        var p = paddle;
        if (t.Count == 0) return p.Select(x => x with { Confianca = Math.Min(x.Confianca, 70) }).ToList(); // só um motor leu: pede conferência se fraco
        if (p.Count == 0) return t.Select(x => x with { Confianca = Math.Min(x.Confianca, 70) }).ToList();

        // LCS sobre as palavras normalizadas.
        var n = t.Count; var m = p.Count;
        var lcs = new int[n + 1, m + 1];
        for (var i = n - 1; i >= 0; i--)
            for (var j = m - 1; j >= 0; j--)
                lcs[i, j] = Iguais(t[i].Texto, p[j].Texto) ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);

        var saida = new List<Token>();
        var bt = new List<Token>(); var bp = new List<Token>();
        int a = 0, b = 0;
        while (a < n || b < m)
        {
            if (a < n && b < m && Iguais(t[a].Texto, p[b].Texto))
            {
                Decidir(bt, bp, saida);
                // Concordância dos dois motores: texto do Tesseract (melhor em acentos), confiança alta.
                saida.Add(new Token(t[a].Texto, 99));
                a++; b++;
            }
            else if (b >= m || (a < n && lcs[a + 1, b] >= lcs[a, b + 1])) bt.Add(t[a++]);
            else bp.Add(p[b++]);
        }
        Decidir(bt, bp, saida);
        return saida;
    }

    /// <summary>Trecho em que os motores discordam.</summary>
    private static void Decidir(List<Token> bt, List<Token> bp, List<Token> saida)
    {
        if (bt.Count == 0 && bp.Count == 0) return;

        // Divergência só na barra ("/" × "//"): a barra dupla fina costuma ser lida como simples.
        if (bt.Count == 1 && bp.Count == 1 && SoBarras(bt[0].Texto) && SoBarras(bp[0].Texto))
        {
            saida.Add(new Token(bt[0].Texto.Length >= bp[0].Texto.Length ? bt[0].Texto : bp[0].Texto, 90));
            bt.Clear(); bp.Clear();
            return;
        }
        var confT = bt.Count == 0 ? 0 : bt.Min(x => x.Confianca);
        var confP = bp.Count == 0 ? 0 : bp.Min(x => x.Confianca);

        // Um leitor "cortou" o trecho (leu bem menos texto que o outro): vale a leitura completa.
        var charsT = bt.Sum(x => x.Texto.Length); var charsP = bp.Sum(x => x.Texto.Length);
        if (charsT < 0.5 * charsP && charsP >= 6 && bp.Average(x => x.Confianca) >= 70)
        {
            saida.AddRange(bp.Select(x => x with { Confianca = Math.Min(x.Confianca, 85) }));
            bt.Clear(); bp.Clear();
            return;
        }
        if (charsP < 0.5 * charsT && charsT >= 6 && bt.Average(x => x.Confianca) >= 70)
        {
            saida.AddRange(bt.Select(x => x with { Confianca = Math.Min(x.Confianca, 85) }));
            bt.Clear(); bp.Clear();
            return;
        }

        if (bp.Count == 0)
        {
            // Só o Tesseract viu: mantém se for confiante (o Paddle às vezes "come" palavras curtas),
            // exceto tracinhos/sinais soltos, que costumam ser sujeira da foto.
            if (confT >= 60) saida.AddRange(bt.Where(t => !SoSujeira(t.Texto)));
        }
        else if (bt.Count == 0)
        {
            if (confP >= 85) saida.AddRange(bp);
        }
        else if (confT >= 80 && confT / 100 >= confP / 100 - 0.1) saida.AddRange(bt);
        else if (confP >= 90) saida.AddRange(bp);
        else if (confT >= confP) saida.AddRange(bt.Select(x => x with { Confianca = Math.Min(x.Confianca, Math.Max(confT, confP) * 0.6f) }));
        else saida.AddRange(bp.Select(x => x with { Confianca = Math.Min(x.Confianca, Math.Max(confT, confP) * 0.6f) }));

        bt.Clear(); bp.Clear();
    }

    /// <summary>
    /// A linha vertical da margem do livro costuma virar "|", "[" ou uma letra grudada no início
    /// ("Jem", "Ineste"). Remove esse artefato quando o PaddleOCR mostra que ele não existe.
    /// </summary>
    private static List<Token> LimparArtefatos(IReadOnlyList<Token> tesseract, IReadOnlyList<Token> paddle)
    {
        var lista = tesseract.Select(x => x with { Texto = x.Texto.Trim(ArtefatosDeMargem).Trim() })
                             .Where(x => x.Texto.Length > 0).ToList();
        if (lista.Count == 0 || paddle.Count == 0) return lista;

        var primeiro = lista[0].Texto;
        var referencia = paddle[0].Texto;
        if (primeiro.Length > 1 && "JIl1!ij".Contains(primeiro[0]) && !Iguais(primeiro, referencia) &&
            string.Equals(Normalizar(primeiro[1..]), Normalizar(referencia), StringComparison.OrdinalIgnoreCase))
            lista[0] = lista[0] with { Texto = referencia }; // "Jem" → "Em", "lo" → "O" (grafia do PaddleOCR)
        return lista;
    }

    private static bool SoBarras(string t) => t.Length is 1 or 2 && t.All(c => c == '/');

    private static bool SoSujeira(string t) => t.All(c => "—–-_~'\"`´^¨*•·|".Contains(c));

    private static bool Iguais(string a, string b) =>
        string.Equals(Normalizar(a), Normalizar(b), StringComparison.Ordinal);

    /// <summary>Ignora diferenças irrelevantes entre motores (º/°, aspas).</summary>
    private static string Normalizar(string s) => s.Replace('°', 'º').Replace('’', '\'').Replace('“', '"').Replace('”', '"');

    // ---------- Linhas na ordem de leitura ----------

    private sealed record Segmento((double X, double Y)[] Pontos, List<Token> Palavras)
    {
        public IReadOnlyList<string> Brutos { get; init; } = [];

        /// <summary>Linha escrita na vertical (a direção do texto aponta para cima/baixo na foto).</summary>
        public bool Vertical
        {
            get
            {
                var dx = Pontos[1].X - Pontos[0].X; var dy = Pontos[1].Y - Pontos[0].Y;
                return Math.Abs(dy) > 1.5 * Math.Abs(dx);
            }
        }

        public double Esquerda => Pontos.Min(p => p.X);
        public double Direita => Pontos.Max(p => p.X);
        public double Altura => (Distancia(Pontos[1], Pontos[2]) + Distancia(Pontos[0], Pontos[3])) / 2;

        /// <summary>Altura (y) da linha central do segmento na posição x (considera a inclinação).</summary>
        public double CentroEm(double x)
        {
            var esq = ((Pontos[0].X + Pontos[3].X) / 2, (Pontos[0].Y + Pontos[3].Y) / 2);
            var dir = ((Pontos[1].X + Pontos[2].X) / 2, (Pontos[1].Y + Pontos[2].Y) / 2);
            var dx = dir.Item1 - esq.Item1;
            return Math.Abs(dx) < 1 ? esq.Item2 : esq.Item2 + (dir.Item2 - esq.Item2) * (x - esq.Item1) / dx;
        }
    }

    /// <summary>
    /// Agrupa pedaços da mesma linha do livro (ex.: "... MG /" e o "e" lá no fim) usando a
    /// inclinação de cada linha, e devolve as linhas de cima para baixo. As caixas devolvidas
    /// usam o x real (para o filtro de coluna) e um y sequencial que preserva essa ordem.
    /// </summary>
    private static List<OcrLinha> MontarLinhas(List<Segmento> segmentos)
    {
        // Duas caixas lendo a MESMA linha (o detector às vezes sobrepõe caixas): fica a leitura mais confiante.
        var unicos = new List<Segmento>();
        foreach (var s in segmentos.OrderByDescending(s => s.Palavras.Average(p => p.Confianca)))
        {
            var cx = (s.Esquerda + s.Direita) / 2;
            var duplicado = unicos.Any(u =>
            {
                var sobreposicao = Math.Min(u.Direita, s.Direita) - Math.Max(u.Esquerda, s.Esquerda);
                return sobreposicao > 0.6 * Math.Max(u.Direita - u.Esquerda, s.Direita - s.Esquerda)
                       && Math.Abs(u.CentroEm(cx) - s.CentroEm(cx)) < 0.2 * Math.Min(u.Altura, s.Altura);
            });
            if (!duplicado) unicos.Add(s);
        }
        segmentos = unicos;
        var verticais = segmentos.Where(s => s.Vertical).ToList();
        segmentos = segmentos.Where(s => !s.Vertical).ToList();

        var linhas = new List<List<Segmento>>();
        foreach (var s in segmentos.OrderByDescending(s => s.Direita - s.Esquerda))
        {
            var cx = (s.Esquerda + s.Direita) / 2;
            var destino = linhas
                .Select(l => (l, d: Math.Abs(l[0].CentroEm(cx) - s.CentroEm(cx))))
                .Where(x => x.d < 0.45 * x.l[0].Altura
                            && x.l.All(o => o.Direita <= s.Esquerda + 5 || o.Esquerda >= s.Direita - 5)
                            // vão muito grande = outra coluna/página vizinha, não continuação da linha
                            && x.l.Min(o => Math.Max(o.Esquerda - s.Direita, s.Esquerda - o.Direita)) < 2.5 * x.l[0].Altura)
                .OrderBy(x => x.d)
                .Select(x => x.l)
                .FirstOrDefault();
            if (destino is null) linhas.Add([s]); else destino.Add(s);
        }

        // Ordena pela altura no centro da página (robusto à inclinação).
        var centroPagina = segmentos.Count == 0 ? 0 : segmentos.Average(s => (s.Esquerda + s.Direita) / 2);
        var ordenadas = linhas.OrderBy(l => l.OrderByDescending(s => s.Direita - s.Esquerda).First().CentroEm(centroPagina)).ToList();

        var resultado = new List<OcrLinha>();
        for (var i = 0; i < ordenadas.Count; i++)
        {
            var palavras = new List<OcrPalavra>();
            foreach (var s in ordenadas[i].OrderBy(s => s.Esquerda))
            {
                // Distribui as palavras ao longo do segmento, proporcionalmente ao tamanho do texto.
                var total = Math.Max(1, s.Palavras.Sum(p => p.Texto.Length + 1));
                var larguraSeg = s.Direita - s.Esquerda;
                var acumulado = 0;
                foreach (var p in s.Palavras)
                {
                    var x = s.Esquerda + larguraSeg * acumulado / total;
                    var w = Math.Max(1, larguraSeg * p.Texto.Length / total);
                    palavras.Add(new OcrPalavra(p.Texto, p.Confianca, new Retangulo((int)x, i * 100, (int)w, 50)));
                    acumulado += p.Texto.Length + 1;
                }
            }
            resultado.Add(new OcrLinha(palavras) { Alternativas = ordenadas[i].SelectMany(s => s.Brutos).ToList() });
        }

        // Texto na vertical (etiqueta/anotação na margem): vem depois, da esquerda para a direita
        // (texto que sobe: a 1ª linha é a mais à esquerda).
        var y = ordenadas.Count * 100;
        foreach (var s in verticais.OrderBy(s => (s.Esquerda + s.Direita) / 2))
        {
            y += 100;
            resultado.Add(new OcrLinha(s.Palavras.Select(p => new OcrPalavra(p.Texto, p.Confianca, new Retangulo((int)s.Esquerda, y, 10, 50))).ToList())
            {
                Vertical = true,
                Alternativas = s.Brutos,
            });
        }
        return resultado;
    }

    private static double Distancia((double X, double Y) a, (double X, double Y) b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // ---------- Motores ----------

    private void IniciarMotores()
    {
        if (_paddle is not null && _tesseract is not null) return;
        try
        {
            if (_paddle is null)
            {
                var m = OcrRuntime.PastaModelosPaddle;
                var paddle = new RapidOcr();
                paddle.InitModels(
                    Ajustes.ModeloDeteccao ?? Path.Combine(m, "ch_PP-OCRv5_mobile_det.onnx"),
                    Path.Combine(m, "ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx"),
                    Path.Combine(m, "latin_PP-OCRv5_rec_mobile_infer.onnx"),
                    Path.Combine(m, "ppocrv5_latin_dict.txt"));
                _paddle = paddle;
            }
            if (_tesseract is null)
            {
                _tesseract = new TesseractEngine(OcrRuntime.PastaTessdata, "por", EngineMode.LstmOnly);
                _tesseract.SetVariable("preserve_interword_spaces", "0");
            }
        }
        catch (Exception ex) when (ex is not CertidaoException and not OutOfMemoryException)
        {
            throw new CertidaoException(CertidaoErrorKind.OcrIndisponivel,
                "O leitor de texto (OCR) não pôde ser iniciado neste computador. " +
                "Se o problema continuar, instale o \"Microsoft Visual C++ Redistributable (x64)\".", ex);
        }
    }

    public void Dispose()
    {
        lock (_trava)
        {
            _paddle?.Dispose();
            _tesseract?.Dispose();
            _paddle = null;
            _tesseract = null;
        }
    }
}

/// <summary>Palavra lida por um dos motores, com confiança de 0 a 100.</summary>
public sealed record Token(string Texto, float Confianca);
