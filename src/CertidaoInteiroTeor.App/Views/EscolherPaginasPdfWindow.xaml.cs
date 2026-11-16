using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CertidaoInteiroTeor.App.Services;
using CertidaoInteiroTeor.App.ViewModels;
using Wpf.Ui.Controls;

namespace CertidaoInteiroTeor.App.Views;

/// <summary>Página do PDF exibida como miniatura para escolha.</summary>
public sealed class MiniaturaPdf(int indice) : ObservableObject
{
    private ImageSource? _imagem;
    private bool _selecionada;
    private string _detalhe = string.Empty;

    public int Indice { get; } = indice;
    public string Titulo => $"Página {Indice + 1}";
    public ImageSource? Imagem { get => _imagem; set => Set(ref _imagem, value); }
    public bool Selecionada { get => _selecionada; set => Set(ref _selecionada, value); }
    public string Detalhe { get => _detalhe; set => Set(ref _detalhe, value); }
    public int? Folha { get; set; }
}

/// <summary>Resultado da escolha: páginas (índices a partir de 0) e, se souber, a folha correspondente.</summary>
public sealed record EscolhaPaginasPdf(IReadOnlyList<int> Paginas, IReadOnlyDictionary<int, string> Rotulos, string? Folha);

/// <summary>
/// Mostra as páginas do PDF em miniatura para o escrevente escolher quais usar. Com a folha da
/// 1ª página informada, cada página mostra o número da folha (e frente/verso) e dá para ir direto
/// a uma folha (ex.: PDF das folhas 150 a 200 → folha 151).
/// </summary>
public partial class EscolherPaginasPdfWindow : FluentWindow
{
    private const int LarguraMiniatura = 320;
    private readonly DocumentoPdf _pdf;
    private readonly ObservableCollection<MiniaturaPdf> _paginas = [];
    private readonly CancellationTokenSource _cancelamento = new();

    public EscolhaPaginasPdf? Resultado { get; private set; }

    public EscolherPaginasPdfWindow(DocumentoPdf pdf)
    {
        InitializeComponent();
        _pdf = pdf;
        Titulo.Title = $"Escolher páginas  ·  {pdf.Nome}  ·  {pdf.Paginas} páginas";
        for (var i = 0; i < pdf.Paginas; i++) _paginas.Add(new MiniaturaPdf(i));
        Lista.ItemsSource = _paginas;

        var (primeira, porFolha) = PdfParaImagens.SugerirFolhas(pdf.Nome, pdf.Paginas);
        PaginasPorFolha.SelectedIndex = porFolha - 1;
        if (primeira is not null) PrimeiraFolha.Text = primeira.Value.ToString();
        AtualizarNumeracao();
        AtualizarContagem();

        Loaded += async (_, _) =>
        {
            FolhaProcurada.Focus();
            await CarregarMiniaturasAsync(_cancelamento.Token);
        };
        Closed += (_, _) => _cancelamento.Cancel();
    }

    private async Task CarregarMiniaturasAsync(CancellationToken ct)
    {
        foreach (var p in _paginas)
        {
            if (ct.IsCancellationRequested) return;
            try
            {
                var png = await _pdf.MiniaturaAsync(p.Indice, LarguraMiniatura);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = new MemoryStream(png);
                bmp.EndInit();
                bmp.Freeze();
                p.Imagem = bmp;
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                p.Detalhe = "Não foi possível mostrar esta página";
            }
        }
    }

    private int? Primeira => int.TryParse(PrimeiraFolha?.Text?.Trim(), out var n) && n >= 0 ? n : null;
    private int PorFolha => PaginasPorFolha?.SelectedIndex == 1 ? 2 : 1;

    private void AoMudarNumeracao(object sender, RoutedEventArgs e) => AtualizarNumeracao();

    private void AtualizarNumeracao()
    {
        if (_paginas is null || PaginasPorFolha is null) return;
        var primeira = Primeira;
        foreach (var p in _paginas)
        {
            if (primeira is null) { p.Folha = null; p.Detalhe = string.Empty; continue; }
            var (folha, verso) = PdfParaImagens.FolhaDaPagina(p.Indice, primeira.Value, PorFolha);
            p.Folha = folha;
            p.Detalhe = PorFolha == 2 ? $"Folha {folha} · {(verso ? "verso" : "frente")}" : $"Folha {folha}";
        }
        if (primeira is not null)
        {
            var ultima = PdfParaImagens.FolhaDaPagina(_paginas.Count - 1, primeira.Value, PorFolha).Folha;
            Aviso.Text = $"Este PDF vai da folha {primeira} à folha {ultima}. Digite a folha que procura e clique em “Selecionar folha”, ou clique nas páginas.";
        }
    }

    private void AoTeclarFolha(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        IrParaFolha();
    }

    private void AoIrParaFolha(object sender, RoutedEventArgs e) => IrParaFolha();

    internal async void IrParaFolha()
    {
        if (!int.TryParse(FolhaProcurada.Text.Trim(), out var folha))
        {
            await Avisar("Digite o número da folha (ex.: 151).");
            return;
        }
        if (Primeira is not { } primeira)
        {
            await Avisar("Informe primeiro a “Folha da 1ª página do PDF” (ex.: se o PDF é das folhas 150 a 200, a 1ª página é a folha 150).");
            PrimeiraFolha.Focus();
            return;
        }
        var indices = PdfParaImagens.PaginasDaFolha(folha, primeira, PorFolha, _paginas.Count);
        if (indices.Count == 0)
        {
            var ultima = PdfParaImagens.FolhaDaPagina(_paginas.Count - 1, primeira, PorFolha).Folha;
            await Avisar($"A folha {folha} não está neste PDF (ele vai da folha {primeira} à {ultima}). Confira a folha da 1ª página.");
            return;
        }
        foreach (var p in _paginas) p.Selecionada = indices.Contains(p.Indice);
        AtualizarContagem();
        Rolar(indices[0]);
    }

    private void Rolar(int indice)
    {
        Lista.UpdateLayout();
        if (Lista.ItemContainerGenerator.ContainerFromIndex(indice) is FrameworkElement item)
            item.BringIntoView();
    }

    private async Task Avisar(string mensagem)
    {
        var caixa = new Wpf.Ui.Controls.MessageBox { Owner = this, Title = "Escolher folha", Content = mensagem, CloseButtonText = "OK" };
        await caixa.ShowDialogAsync();
    }

    private void AoClicarPagina(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MiniaturaPdf p)
        {
            p.Selecionada = !p.Selecionada;
            AtualizarContagem();
        }
    }

    private void AoLimparSelecao(object sender, RoutedEventArgs e)
    {
        foreach (var p in _paginas) p.Selecionada = false;
        AtualizarContagem();
    }

    private void AtualizarContagem()
    {
        var n = _paginas.Count(p => p.Selecionada);
        Contagem.Text = n switch
        {
            0 => "Nenhuma página marcada",
            1 => "1 página marcada",
            _ => $"{n} páginas marcadas",
        };
        BotaoUsar.IsEnabled = n > 0;
    }

    private void AoUsarMarcadas(object sender, RoutedEventArgs e) => Concluir(_paginas.Where(p => p.Selecionada).ToList());

    private void AoUsarTodas(object sender, RoutedEventArgs e) => Concluir(_paginas.ToList());

    private void Concluir(List<MiniaturaPdf> escolhidas)
    {
        if (escolhidas.Count == 0) return;
        var rotulos = escolhidas.ToDictionary(p => p.Indice, p => p.Detalhe.Length > 0
            ? $"{p.Titulo.ToLowerInvariant()} ({p.Detalhe.Replace(" · ", " ").ToLowerInvariant()})"
            : p.Titulo.ToLowerInvariant());
        var folhas = escolhidas.Select(p => p.Folha).Distinct().ToList();
        var folha = folhas.Count == 1 && folhas[0] is int f ? f.ToString() : null;
        Resultado = new EscolhaPaginasPdf(escolhidas.Select(p => p.Indice).ToList(), rotulos, folha);
        DialogResult = true;
    }

    private void AoCancelar(object sender, RoutedEventArgs e) => DialogResult = false;
}
