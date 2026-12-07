using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CertidaoInteiroTeor.App.Views;
using CertidaoInteiroTeor.Core.Ocr;
using CertidaoInteiroTeor.Core.Services;
using Wpf.Ui.Appearance;

namespace CertidaoInteiroTeor.App;

public partial class App : Application
{
    /// <summary>Preparação do OCR em segundo plano (extração do motor na primeira execução).</summary>
    public static Task InicializacaoOcr { get; private set; } = Task.CompletedTask;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Datas e números sempre em português (dd/mm/aaaa), mesmo em Windows configurado em outro idioma.
        var ptBr = new System.Globalization.CultureInfo("pt-BR");
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = ptBr;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = ptBr;
        Thread.CurrentThread.CurrentCulture = ptBr;
        Thread.CurrentThread.CurrentUICulture = ptBr;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage("pt-BR")));

        base.OnStartup(e);

        // Modo de verificação usado no CI: testa imagem, OCR, docx e sai.
        if (e.Args.Contains("--selftest", StringComparer.OrdinalIgnoreCase))
        {
            var k = Array.FindIndex(e.Args, a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase));
            Shutdown(SelfTest.Executar(k + 1 < e.Args.Length ? e.Args[k + 1] : null));
            return;
        }

        ApplicationThemeManager.Apply(ApplicationTheme.Light);
        ApplicationAccentColorManager.Apply(Color.FromRgb(0x1F, 0x4E, 0x79), ApplicationTheme.Light);
        DispatcherUnhandledException += AoOcorrerErroNaoTratado;

        InicializacaoOcr = Task.Run(() => OcrRuntime.Inicializar());

        // A aba de Conferência de Mandados usa Windows Forms: ativa o visual moderno dos controles.
        System.Windows.Forms.Application.EnableVisualStyles();

        var configService = new ConfigService();
        var janela = new MainWindow(configService, configService.Carregar());
        MainWindow = janela;
        janela.Show();

        // PDFs abertos com o programa ("Abrir com…") vão direto para a Conferência de Mandados.
        var pdfs = e.Args.Where(a => !a.StartsWith("--") && System.IO.File.Exists(a)
                                     && a.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (pdfs.Length > 0)
            janela.MostrarConferencia().AbrirArquivos(pdfs);

        // Modo de captura de tela usado no CI para revisar o visual sem um Windows à mão.
        var i = Array.FindIndex(e.Args, a => a.Equals("--screenshot", StringComparison.OrdinalIgnoreCase));
        if (i >= 0 && i + 1 < e.Args.Length)
            _ = Capturas.GerarAsync(janela, configService, e.Args[i + 1]);
        else
        {
            // Atualização automática: procura versão nova no GitHub sem atrapalhar a abertura.
            Services.Atualizador.LimparVersaoAntiga();
            _ = janela.ProcurarAtualizacaoAsync();
        }
    }

    private void AoOcorrerErroNaoTratado(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Mostra apenas o tipo do erro: nunca o conteúdo das certidões. Nada é gravado em log.
        MessageBox.Show(
            $"Ocorreu um erro inesperado ({e.Exception.GetType().Name}).\n\n{e.Exception.Message}",
            "Cartório Suite", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
