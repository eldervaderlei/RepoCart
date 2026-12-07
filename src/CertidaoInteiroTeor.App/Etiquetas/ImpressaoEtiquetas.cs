using System.Diagnostics;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using CertidaoInteiroTeor.Core.Etiquetas;

namespace CertidaoInteiroTeor.App.Etiquetas;

/// <summary>
/// Monta as folhas A4 com os comunicados (mesma posição e letra do arquivo modelo do Word)
/// e envia para a impressora escolhida — local ou da rede, desde que esteja instalada no Windows.
/// </summary>
internal static class ImpressaoEtiquetas
{
    private const double DipPorTw = 96.0 / 1440;
    private const double DipPorMm = 96 / 25.4;

    public static double PaginaLargura => LayoutEtiqueta.PaginaLarguraTw * DipPorTw;
    public static double PaginaAltura => LayoutEtiqueta.PaginaAlturaTw * DipPorTw;
    public static double ColunaLargura => LayoutEtiqueta.LarguraTextoTw * DipPorTw;
    public static double Recuo => LayoutEtiqueta.RecuoEsquerdoTw * DipPorTw;
    public static double FonteDip => LayoutEtiqueta.FontePt * 96 / 72;

    public static readonly FontFamily Fonte = new(LayoutEtiqueta.Fonte);

    /// <summary>Altura de linha igual à do Word com entrelinhas 1,15 em Arial.</summary>
    public static double AlturaLinha => FonteDip * Fonte.LineSpacing * LayoutEtiqueta.Entrelinhas;

    public static TextBlock CriarTexto(IReadOnlyList<Trecho> trechos)
    {
        var tb = new TextBlock
        {
            FontFamily = Fonte,
            FontSize = FonteDip,
            TextAlignment = TextAlignment.Justify,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = AlturaLinha,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            Foreground = Brushes.Black,
            Width = ColunaLargura - Recuo,
        };
        TextOptions.SetTextFormattingMode(tb, TextFormattingMode.Ideal);
        foreach (var t in trechos)
            tb.Inlines.Add(new Run(t.Texto) { FontWeight = t.Negrito ? FontWeights.Bold : FontWeights.Normal });
        return tb;
    }

    /// <summary>Monta as páginas. <paramref name="guia"/> desenha a coluna em cinza (só na prévia da tela).</summary>
    public static List<FixedPage> MontarPaginas(IReadOnlyList<IReadOnlyList<Trecho>> etiquetas, double inicioMm,
        AjusteImpressora ajuste, bool guia, int? destacar = null)
    {
        var paginas = new List<FixedPage>();
        double esquerda = LayoutEtiqueta.MargemEsquerdaTw * DipPorTw + Recuo + ajuste.DireitaMm * DipPorMm;
        double topoPadrao = LayoutEtiqueta.MargemTopoTw * DipPorTw + ajuste.AbaixoMm * DipPorMm;
        double limite = PaginaAltura - LayoutEtiqueta.MargemInferiorTw * DipPorTw + ajuste.AbaixoMm * DipPorMm;
        double espaco = LayoutEtiqueta.EspacoDepoisTw * DipPorTw;

        FixedPage NovaPagina(double topo)
        {
            var p = new FixedPage { Width = PaginaLargura, Height = PaginaAltura, Background = Brushes.White };
            if (guia)
            {
                var coluna = new Rectangle
                {
                    Width = ColunaLargura, Height = Math.Max(0, limite - topo),
                    Fill = new SolidColorBrush(Color.FromRgb(0xF3, 0xF6, 0xFA)),
                    Stroke = new SolidColorBrush(Color.FromRgb(0xC9, 0xD4, 0xE3)), StrokeThickness = 0.6,
                    StrokeDashArray = [4, 3],
                };
                FixedPage.SetLeft(coluna, esquerda - Recuo);
                FixedPage.SetTop(coluna, topo);
                p.Children.Add(coluna);
            }
            paginas.Add(p);
            return p;
        }

        double y = topoPadrao + inicioMm * DipPorMm;
        var pagina = NovaPagina(y);
        for (var i = 0; i < etiquetas.Count; i++)
        {
            var tb = CriarTexto(etiquetas[i]);
            tb.Measure(new Size(tb.Width, double.PositiveInfinity));
            var altura = tb.DesiredSize.Height;
            // Um comunicado nunca é cortado entre duas folhas
            if (y + altura > limite && y > topoPadrao + 0.5)
            {
                y = topoPadrao;
                pagina = NovaPagina(y);
            }
            if (destacar == i)
            {
                var fundo = new Rectangle { Width = ColunaLargura + 6, Height = altura + 4, Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xF4, 0xC2)) };
                FixedPage.SetLeft(fundo, esquerda - Recuo - 3);
                FixedPage.SetTop(fundo, y - 2);
                pagina.Children.Add(fundo);
            }
            FixedPage.SetLeft(tb, esquerda);
            FixedPage.SetTop(tb, y);
            pagina.Children.Add(tb);
            y += altura + espaco;
        }
        return paginas;
    }

    public static FixedDocument MontarDocumento(IReadOnlyList<IReadOnlyList<Trecho>> etiquetas, double inicioMm, AjusteImpressora ajuste)
    {
        var doc = new FixedDocument();
        doc.DocumentPaginator.PageSize = new Size(PaginaLargura, PaginaAltura);
        foreach (var p in MontarPaginas(etiquetas, inicioMm, ajuste, guia: false))
        {
            p.Measure(new Size(PaginaLargura, PaginaAltura));
            p.Arrange(new Rect(0, 0, PaginaLargura, PaginaAltura));
            var conteudo = new PageContent();
            ((System.Windows.Markup.IAddChild)conteudo).AddChild(p);
            doc.Pages.Add(conteudo);
        }
        return doc;
    }

    // ---------- Impressoras ----------

    /// <summary>Impressoras instaladas no Windows (inclui as compartilhadas da rede).</summary>
    public static List<string> Impressoras()
    {
        var nomes = new List<string>();
        try
        {
            foreach (string nome in System.Drawing.Printing.PrinterSettings.InstalledPrinters) nomes.Add(nome);
        }
        catch { /* serviço de impressão parado: lista vazia */ }
        return nomes.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static string? ImpressoraPadrao()
    {
        try
        {
            var ps = new System.Drawing.Printing.PrinterSettings();
            return ps.IsDefaultPrinter ? ps.PrinterName : null;
        }
        catch { return null; }
    }

    /// <summary>Abre a fila de impressão pelo nome (ex.: "HP LaserJet" ou "\\servidor\impressora").</summary>
    public static PrintQueue AbrirFila(string nome)
    {
        if (nome.StartsWith(@"\\"))
        {
            var barra = nome.IndexOf('\\', 2);
            if (barra > 2)
            {
                try { return new PrintServer(nome[..barra]).GetPrintQueue(nome[(barra + 1)..]); }
                catch (Exception) { /* tenta pela lista local abaixo */ }
            }
        }
        var local = new LocalPrintServer();
        try { return local.GetPrintQueue(nome); }
        catch (Exception)
        {
            var fila = local.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections])
                .FirstOrDefault(q => string.Equals(q.FullName, nome, StringComparison.OrdinalIgnoreCase)
                                  || string.Equals(q.Name, nome, StringComparison.OrdinalIgnoreCase));
            return fila ?? throw new InvalidOperationException($"A impressora \"{nome}\" não foi encontrada. Clique em atualizar a lista.");
        }
    }

    /// <summary>Imprime em A4, retrato. Com <paramref name="perguntar"/>, mostra a janela de impressão do Windows
    /// (cópias, bandeja…). Devolve o nome da impressora usada, ou null se cancelou.</summary>
    public static string? Imprimir(FixedDocument documento, string? impressora, bool perguntar)
    {
        var dlg = new PrintDialog { UserPageRangeEnabled = false };
        if (!string.IsNullOrEmpty(impressora))
        {
            dlg.PrintQueue = AbrirFila(impressora);
            dlg.PrintTicket = dlg.PrintQueue.UserPrintTicket ?? dlg.PrintQueue.DefaultPrintTicket;
        }
        if (perguntar || dlg.PrintQueue is null)
        {
            if (dlg.ShowDialog() != true) return null;
        }
        var ticket = dlg.PrintTicket ?? new PrintTicket();
        ticket.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA4, PaginaLargura, PaginaAltura);
        ticket.PageOrientation = PageOrientation.Portrait;
        ticket.PageScalingFactor = 100;
        dlg.PrintTicket = ticket;
        dlg.PrintDocument(documento.DocumentPaginator, "Comunicados – Cartório Suite");
        return dlg.PrintQueue?.FullName ?? impressora;
    }

    /// <summary>Abre o assistente do Windows que procura impressoras na rede (não precisa saber o IP).</summary>
    public static void AdicionarImpressoraDaRede()
    {
        try
        {
            Process.Start(new ProcessStartInfo("rundll32.exe", "printui.dll,PrintUIEntry /il") { UseShellExecute = true });
        }
        catch
        {
            Process.Start(new ProcessStartInfo("ms-settings:printers") { UseShellExecute = true });
        }
    }

    /// <summary>Conecta direto numa impressora compartilhada (ex.: \\SERVIDOR\HP-Recepcao).</summary>
    public static void ConectarCompartilhada(string caminho)
    {
        using var p = Process.Start(new ProcessStartInfo("rundll32.exe", $"printui.dll,PrintUIEntry /in /n \"{caminho}\"") { UseShellExecute = true });
        p?.WaitForExit(60000);
    }
}
