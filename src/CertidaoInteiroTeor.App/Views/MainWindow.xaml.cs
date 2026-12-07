using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CertidaoInteiroTeor.App.Services;
using CertidaoInteiroTeor.App.ViewModels;
using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Services;
using Microsoft.Win32;
using Wpf.Ui.Controls;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace CertidaoInteiroTeor.App.Views;

public partial class MainWindow : FluentWindow, IDialogos
{
    private readonly ConfigService _configService;

    public MainWindow(ConfigService configService, AppConfig config)
    {
        InitializeComponent();
        // A versão no título: para saber qual está instalada sem abrir as Configurações
        BarraTitulo.Title = $"Cartório Suite {Atualizador.VersaoTexto}  ·  Registro Civil de Betim/MG";
        _configService = configService;
        ViewModel = new MainViewModel(configService, config, this);
        DataContext = ViewModel;
        Closed += (_, _) => ViewModel.Dispose();
        // A Conferência de Mandados é a primeira aba: já abre nela.
        Loaded += (_, _) => AtualizarAba();
    }

    public MainViewModel ViewModel { get; }

    private ConferenciaMandado.JanelaPrincipal? _conferencia;

    /// <summary>Mostra a aba de Conferência de Mandados, criando-a na primeira vez.</summary>
    public ConferenciaMandado.JanelaPrincipal MostrarConferencia()
    {
        Abas.SelectedItem = AbaConferencia;
        if (_conferencia is null)
            HospedeConferencia.Child = ConferenciaMandado.PainelEmbutido.Criar(out _conferencia);
        return _conferencia;
    }

    private void AoTrocarAba(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, Abas) && IsLoaded) AtualizarAba();
    }

    private void AtualizarAba()
    {
        var conferencia = Abas.SelectedItem == AbaConferencia;
        // O motor de leitura e as Configurações são da Certidão de Inteiro Teor
        FerramentasInteiroTeor.Visibility = Abas.SelectedItem == AbaInteiroTeor ? Visibility.Visible : Visibility.Collapsed;
        if (conferencia) MostrarConferencia();
    }

    private void AoArrastarSobre(object sender, DragEventArgs e)
    {
        if (Abas.SelectedItem == AbaEtiquetas)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
            return;
        }
        if (Abas.SelectedItem != AbaInteiroTeor) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && ViewModel.Livre ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void AoSoltarArquivos(object sender, DragEventArgs e)
    {
        // Etiquetas: o PDF solto na aba já vira etiqueta
        if (Abas.SelectedItem == AbaEtiquetas && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } docs)
        {
            await Etiquetas.LerDocumentoAsync(docs[0]);
            return;
        }
        if (Abas.SelectedItem == AbaInteiroTeor && e.Data.GetData(DataFormats.FileDrop) is string[] arquivos)
            await ViewModel.AdicionarArquivosAsync(arquivos.OrderBy(a => a, StringComparer.CurrentCultureIgnoreCase));
    }

    private void AoClicarZonaSoltar(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel.AdicionarFotosCommand.CanExecute(null)) ViewModel.AdicionarFotosCommand.Execute(null);
    }

    public async Task<bool> ConfirmarAsync(string titulo, string mensagem, string botaoSim = "Continuar")
    {
        var caixa = new MessageBox
        {
            Owner = this,
            Title = titulo,
            Content = mensagem,
            PrimaryButtonText = botaoSim,
            PrimaryButtonAppearance = ControlAppearance.Primary,
            CloseButtonText = "Cancelar",
        };
        return await caixa.ShowDialogAsync() == MessageBoxResult.Primary;
    }

    public async Task ErroAsync(string titulo, string mensagem)
    {
        var caixa = new MessageBox { Owner = this, Title = titulo, Content = mensagem, CloseButtonText = "OK" };
        await caixa.ShowDialogAsync();
    }

    public void Notificar(string mensagem, bool sucesso = true)
    {
        var aviso = new Snackbar(Avisos)
        {
            Title = sucesso ? "Pronto" : "Aviso",
            Content = mensagem,
            Appearance = sucesso ? ControlAppearance.Success : ControlAppearance.Caution,
            Icon = new SymbolIcon(sucesso ? SymbolRegular.CheckmarkCircle24 : SymbolRegular.Warning24),
            Timeout = TimeSpan.FromSeconds(4),
        };
        aviso.Show();
    }

    public IReadOnlyList<string> EscolherFotos()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Selecione as fotos ou o PDF da página do livro",
            Filter = "Fotos e PDF (*.jpg;*.jpeg;*.png;*.heic;*.heif;*.pdf)|*.jpg;*.jpeg;*.png;*.heic;*.heif;*.pdf|PDF (*.pdf)|*.pdf|Todos os arquivos (*.*)|*.*",
            Multiselect = true,
        };
        return dlg.ShowDialog(this) == true ? dlg.FileNames : [];
    }

    public EscolhaPaginasPdf? EscolherPaginasPdf(Services.DocumentoPdf pdf)
    {
        var janela = new EscolherPaginasPdfWindow(pdf) { Owner = this };
        return janela.ShowDialog() == true ? janela.Resultado : null;
    }

    public string? EscolherDestinoDocx(string nomeSugerido)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Exportar certidão",
            Filter = "Documento do Word (*.docx)|*.docx",
            FileName = nomeSugerido,
            AddExtension = true,
            DefaultExt = ".docx",
            OverwritePrompt = true,
        };
        return dlg.ShowDialog(this) == true ? dlg.FileName : null;
    }

    public DadosCertidao? PedirDadosCertidao(DadosCertidao sugestao)
    {
        var janela = new DadosCertidaoWindow(sugestao) { Owner = this };
        return janela.ShowDialog() == true ? janela.Resultado : null;
    }

    private VersaoPublicada? _novaVersao;

    /// <summary>Ao abrir: procura versão nova em segundo plano. Sem internet ou sem acesso, não incomoda.</summary>
    public async Task ProcurarAtualizacaoAsync()
    {
        if (!Atualizador.Disponivel || !_configService.Carregar().ProcurarAtualizacoes) return;
        try { MostrarAtualizacao(await Atualizador.ProcurarAsync()); }
        catch (Exception) { /* tenta de novo na próxima abertura */ }
    }

    /// <summary>Mostra (ou esconde) o botão “Atualizar” no alto da janela.</summary>
    public void MostrarAtualizacao(VersaoPublicada? versao)
    {
        _novaVersao = versao;
        BotaoAtualizar.Visibility = versao is null ? Visibility.Collapsed : Visibility.Visible;
        if (versao is null) return;
        BotaoAtualizar.Content = $"Atualizar para {versao.Versao.ToString(3)}";
        BotaoAtualizar.ToolTip = $"Há uma versão nova do Cartório Suite (você está na {Atualizador.VersaoTexto}).";
        BotaoAtualizar.IsEnabled = true;
    }

    private async void AoClicarAtualizar(object sender, RoutedEventArgs e)
    {
        if (_novaVersao is not { } versao) return;
        var notas = versao.Notas.Trim();
        if (notas.Length > 700) notas = notas[..700] + "…";
        var mensagem = $"Versão nova: {versao.Versao.ToString(3)} (você está na {Atualizador.VersaoTexto}).\n\n" +
                       (notas.Length > 0 ? $"O que mudou:\n{notas}\n\n" : "") +
                       $"O programa vai baixar a versão nova ({versao.Tamanho / 1_048_576.0:0} MB), fechar e abrir de novo já atualizado. " +
                       "Antes, termine e salve o que estiver fazendo. As configurações, modelos e impressoras continuam como estão.";
        if (!await ConfirmarAsync("Atualizar o Cartório Suite", mensagem, "Atualizar agora")) return;

        BotaoAtualizar.IsEnabled = false;
        var progresso = new Progress<double>(p => BotaoAtualizar.Content = $"Baixando… {p:P0}");
        try
        {
            await Atualizador.InstalarAsync(versao, progresso);
        }
        catch (Exception ex)
        {
            MostrarAtualizacao(versao);
            await ErroAsync("Não foi possível atualizar", ex is InvalidOperationException ? ex.Message : $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    public bool AbrirConfiguracoes() => new SettingsWindow(_configService) { Owner = this }.ShowDialog() == true;

    public void CopiarParaAreaDeTransferencia(string texto) => Clipboard.SetText(texto);
}
