using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using CertidaoInteiroTeor.App.ViewModels;
using CertidaoInteiroTeor.Core.Models;

namespace CertidaoInteiroTeor.App.Controls;

/// <summary>
/// Foto com zoom (Ctrl + roda, botões, duplo clique), arraste para mover e, no modo de seleção,
/// marcação de áreas (termo e averbações) em coordenadas de pixel da foto.
/// </summary>
public partial class ZoomImageViewer : UserControl
{
    private const double ZoomMinimo = 0.05, ZoomMaximo = 6;
    private static readonly Brush CorArea = new SolidColorBrush(Color.FromRgb(0x1F, 0x4E, 0x79));
    private static readonly Brush PreenchimentoArea = new SolidColorBrush(Color.FromArgb(0x26, 0x1F, 0x4E, 0x79));

    private Point? _inicioArraste;
    private Point _deslocamentoInicial;
    private Point? _inicioSelecao;
    private Rectangle? _retanguloNovo;
    private bool _ajustarAutomaticamente = true;
    private ObservableCollection<AreaSelecionada>? _areasObservadas;

    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(BitmapSource), typeof(ZoomImageViewer),
        new PropertyMetadata(null, (d, _) => ((ZoomImageViewer)d).AoTrocarImagem()));

    public static readonly DependencyProperty AreasProperty = DependencyProperty.Register(
        nameof(Areas), typeof(ObservableCollection<AreaSelecionada>), typeof(ZoomImageViewer),
        new PropertyMetadata(null, (d, _) => ((ZoomImageViewer)d).AoTrocarAreas()));

    public static readonly DependencyProperty ModoSelecaoProperty = DependencyProperty.Register(
        nameof(ModoSelecao), typeof(bool), typeof(ZoomImageViewer),
        new PropertyMetadata(false, (d, _) => ((ZoomImageViewer)d).AoTrocarModo()));

    public BitmapSource? Source { get => (BitmapSource?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public ObservableCollection<AreaSelecionada>? Areas { get => (ObservableCollection<AreaSelecionada>?)GetValue(AreasProperty); set => SetValue(AreasProperty, value); }
    public bool ModoSelecao { get => (bool)GetValue(ModoSelecaoProperty); set => SetValue(ModoSelecaoProperty, value); }

    public ZoomImageViewer()
    {
        InitializeComponent();
    }

    /// <summary>Pixels da foto por unidade WPF (a foto é exibida com 1 unidade = 1 pixel).</summary>
    private double TamanhoImagemLargura => Source?.PixelWidth ?? 0;
    private double TamanhoImagemAltura => Source?.PixelHeight ?? 0;

    private void AoTrocarImagem()
    {
        Imagem.Source = Source;
        Imagem.Width = CamadaAreas.Width = TamanhoImagemLargura;
        Imagem.Height = CamadaAreas.Height = TamanhoImagemAltura;
        Conteudo.Visibility = Source is null ? Visibility.Collapsed : Visibility.Visible;
        _ajustarAutomaticamente = true;
        Dispatcher.BeginInvoke(Ajustar, System.Windows.Threading.DispatcherPriority.Loaded);
        DesenharAreas();
    }

    private void AoTrocarAreas()
    {
        if (_areasObservadas is not null) _areasObservadas.CollectionChanged -= AoMudarAreas;
        _areasObservadas = Areas;
        if (_areasObservadas is not null) _areasObservadas.CollectionChanged += AoMudarAreas;
        DesenharAreas();
    }

    private void AoMudarAreas(object? sender, NotifyCollectionChangedEventArgs e) => DesenharAreas();

    private void AoTrocarModo()
    {
        DicaSelecao.Visibility = ModoSelecao ? Visibility.Visible : Visibility.Collapsed;
        Rolagem.Cursor = ModoSelecao ? Cursors.Cross : null;
    }

    private void DesenharAreas()
    {
        CamadaAreas.Children.Clear();
        if (Areas is null || Source is null) return;
        var espessura = 3 / Math.Max(ZoomAtual, 0.05);

        foreach (var area in Areas)
        {
            var r = area.Pixels;
            var ret = new Rectangle
            {
                Width = r.Largura, Height = r.Altura,
                Stroke = CorArea, StrokeThickness = espessura, Fill = PreenchimentoArea,
                ToolTip = $"{area.Rotulo} — botão direito para apagar",
                Tag = area,
            };
            ret.MouseRightButtonUp += (_, e) => { Areas.Remove(area); e.Handled = true; };
            Canvas.SetLeft(ret, r.X);
            Canvas.SetTop(ret, r.Y);
            CamadaAreas.Children.Add(ret);

            var rotulo = new Border
            {
                Background = CorArea,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 2, 8, 2),
                Child = new TextBlock { Text = area.Rotulo, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold },
                LayoutTransform = new ScaleTransform(1 / Math.Max(ZoomAtual, 0.05), 1 / Math.Max(ZoomAtual, 0.05)),
                IsHitTestVisible = false,
            };
            Canvas.SetLeft(rotulo, r.X);
            Canvas.SetTop(rotulo, Math.Max(0, r.Y - 28 / Math.Max(ZoomAtual, 0.05)));
            CamadaAreas.Children.Add(rotulo);
        }
    }

    private double ZoomAtual => Escala.ScaleX;

    /// <summary>
    /// Escala de tela do Windows (1,25 = 125%). A imagem é posicionada em unidades do WPF; para que
    /// "100%" seja 1 pixel da foto = 1 pixel da tela (nítido), o zoom real é dividido por esta escala.
    /// </summary>
    private double EscalaTela => Math.Max(1, VisualTreeHelper.GetDpi(this).DpiScaleX);

    private double ZoomUmParaUm => 1 / EscalaTela;

    private void DefinirZoom(double zoom, Point? pontoFixo = null)
    {
        zoom = Math.Clamp(zoom, ZoomMinimo, ZoomMaximo);
        var anterior = ZoomAtual;
        var ponto = pontoFixo ?? new Point(Rolagem.ViewportWidth / 2, Rolagem.ViewportHeight / 2);
        var conteudoX = (Rolagem.HorizontalOffset + ponto.X) / anterior;
        var conteudoY = (Rolagem.VerticalOffset + ponto.Y) / anterior;

        Escala.ScaleX = Escala.ScaleY = zoom;
        Percentual.Text = $"{zoom * EscalaTela * 100:0}%";
        Rolagem.UpdateLayout();
        Rolagem.ScrollToHorizontalOffset(conteudoX * zoom - ponto.X);
        Rolagem.ScrollToVerticalOffset(conteudoY * zoom - ponto.Y);
        DesenharAreas();
    }

    private void Ajustar()
    {
        if (Source is null || Rolagem.ActualWidth <= 0 || TamanhoImagemLargura <= 0) return;
        var zoom = Math.Min((Rolagem.ActualWidth - 40) / TamanhoImagemLargura, (Rolagem.ActualHeight - 40) / TamanhoImagemAltura);
        DefinirZoom(Math.Min(zoom, ZoomUmParaUm));
        _ajustarAutomaticamente = true;
    }

    private void AoRolarMouse(object sender, MouseWheelEventArgs e)
    {
        if (Source is null || (Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        _ajustarAutomaticamente = false;
        DefinirZoom(ZoomAtual * (e.Delta > 0 ? 1.15 : 1 / 1.15), e.GetPosition(Rolagem));
        e.Handled = true;
    }

    private void AoPressionarMouse(object sender, MouseButtonEventArgs e)
    {
        if (Source is null) return;
        var naFoto = e.OriginalSource == Imagem || e.OriginalSource == CamadaAreas || e.OriginalSource is Rectangle;
        if (!naFoto) return;

        if (ModoSelecao)
        {
            _inicioSelecao = Limitar(e.GetPosition(CamadaAreas));
            _retanguloNovo = new Rectangle
            {
                Stroke = CorArea, StrokeThickness = 3 / ZoomAtual, StrokeDashArray = [4, 2], Fill = PreenchimentoArea,
                IsHitTestVisible = false,
            };
            CamadaAreas.Children.Add(_retanguloNovo);
            Rolagem.CaptureMouse();
            e.Handled = true;
            return;
        }

        if (e.ClickCount == 2)
        {
            _ajustarAutomaticamente = false;
            if (ZoomAtual < ZoomUmParaUm * 0.99) DefinirZoom(ZoomUmParaUm, e.GetPosition(Rolagem)); else Ajustar();
            e.Handled = true;
            return;
        }
        _inicioArraste = e.GetPosition(Rolagem);
        _deslocamentoInicial = new Point(Rolagem.HorizontalOffset, Rolagem.VerticalOffset);
        Rolagem.CaptureMouse();
        Rolagem.Cursor = Cursors.SizeAll;
        e.Handled = true;
    }

    private void AoMoverMouse(object sender, MouseEventArgs e)
    {
        if (_inicioSelecao is { } inicio && _retanguloNovo is not null)
        {
            var atual = Limitar(e.GetPosition(CamadaAreas));
            var r = new Rect(inicio, atual);
            Canvas.SetLeft(_retanguloNovo, r.X);
            Canvas.SetTop(_retanguloNovo, r.Y);
            _retanguloNovo.Width = r.Width;
            _retanguloNovo.Height = r.Height;
            return;
        }

        if (_inicioArraste is not { } origem) return;
        var p = e.GetPosition(Rolagem);
        Rolagem.ScrollToHorizontalOffset(_deslocamentoInicial.X - (p.X - origem.X));
        Rolagem.ScrollToVerticalOffset(_deslocamentoInicial.Y - (p.Y - origem.Y));
    }

    private void AoSoltarMouse(object sender, MouseButtonEventArgs e)
    {
        if (_inicioSelecao is { } inicio)
        {
            var fim = Limitar(e.GetPosition(CamadaAreas));
            _inicioSelecao = null;
            if (_retanguloNovo is not null) CamadaAreas.Children.Remove(_retanguloNovo);
            _retanguloNovo = null;
            Rolagem.ReleaseMouseCapture();

            var r = new Rect(inicio, fim);
            if (r.Width >= 30 && r.Height >= 20 && Areas is not null)
                Areas.Add(new AreaSelecionada(new Retangulo((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height)));
            return;
        }

        if (_inicioArraste is null) return;
        _inicioArraste = null;
        Rolagem.ReleaseMouseCapture();
        Rolagem.Cursor = ModoSelecao ? Cursors.Cross : null;
    }

    private Point Limitar(Point p) =>
        new(Math.Clamp(p.X, 0, TamanhoImagemLargura), Math.Clamp(p.Y, 0, TamanhoImagemAltura));

    private void AoMudarTamanho(object sender, SizeChangedEventArgs e)
    {
        if (_ajustarAutomaticamente) Ajustar();
    }

    private void AoAumentar(object sender, RoutedEventArgs e) { _ajustarAutomaticamente = false; DefinirZoom(ZoomAtual * 1.25); }
    private void AoDiminuir(object sender, RoutedEventArgs e) { _ajustarAutomaticamente = false; DefinirZoom(ZoomAtual / 1.25); }
    private void AoAjustar(object sender, RoutedEventArgs e) => Ajustar();
}
