using System.Windows;
using System.Windows.Media;
using CertidaoInteiroTeor.Core.Errors;
using CertidaoInteiroTeor.Core.Online;
using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Services;
using Wpf.Ui.Controls;

namespace CertidaoInteiroTeor.App.Views;

public partial class SettingsWindow : FluentWindow
{
    /// <summary>Estado de um serviço online enquanto a janela está aberta.</summary>
    private sealed class Provedor(MotorLeitura motor, ApiKeyStore chaves, string modelo, string[] modelosPadrao)
    {
        public MotorLeitura Motor { get; } = motor;
        public ApiKeyStore Chaves { get; } = chaves;
        public string Modelo { get; set; } = modelo;
        public IEnumerable<string> Modelos { get; set; } = modelosPadrao;
        public string NovaChave { get; set; } = string.Empty;
        public bool Apagar { get; set; }

        public string? ChaveParaUsar() => NovaChave.Trim() is { Length: > 0 } n ? n : (Apagar ? null : Chaves.Carregar());
    }

    private readonly ConfigService _configService;
    private readonly AppConfig _config;
    private readonly Provedor _gemini;
    private readonly Provedor _chatGpt;
    private Provedor? _atual;

    public SettingsWindow(ConfigService configService)
    {
        InitializeComponent();
        _configService = configService;
        _config = configService.Carregar();
        _gemini = new Provedor(MotorLeitura.Gemini, ApiKeyStore.Gemini(), _config.ModeloGemini, ["gemini-flash-latest"]);
        _chatGpt = new Provedor(MotorLeitura.ChatGpt, ApiKeyStore.OpenAi(), _config.ModeloChatGpt, ["gpt-4.1-mini", "gpt-4.1"]);

        Abertura.Text = _config.TextoAbertura;
        Fechamento.Text = _config.TextoFechamento;
        Confianca.Value = _config.ConfiancaMinima;
        RemoverBarrasPadrao.IsChecked = _config.RemoverBarrasPorPadrao;
        CaminhoConfig.Text = $"As configurações ficam em {configService.CaminhoArquivo}";

        MotorLocal.IsChecked = _config.MotorLeitura == MotorLeitura.Local;
        MotorGemini.IsChecked = _config.MotorLeitura == MotorLeitura.Gemini;
        MotorChatGpt.IsChecked = _config.MotorLeitura == MotorLeitura.ChatGpt;
        AoMudarMotor(this, new RoutedEventArgs());
    }

    private Provedor? Selecionado => MotorGemini.IsChecked == true ? _gemini : MotorChatGpt.IsChecked == true ? _chatGpt : null;

    private void AoMudarMotor(object sender, RoutedEventArgs e)
    {
        if (PainelOnline is null) return;
        GuardarPainel();
        _atual = Selecionado;
        PainelOnline.Visibility = _atual is null ? Visibility.Collapsed : Visibility.Visible;
        if (_atual is null) return;

        var gemini = _atual == _gemini;
        AvisoOnline.Title = gemini ? "Dados pessoais (LGPD)" : "Custo e dados pessoais (LGPD)";
        AvisoOnline.Message = gemini
            ? "As fotos, com nomes, CPFs e filiação, são enviadas ao Google. No plano GRATUITO do Gemini o Google pode usar o conteúdo para melhorar os produtos dele e pessoas podem revisá-lo. Confirme com o responsável pela LGPD do cartório."
            : "A API da OpenAI é paga por uso: é preciso colocar créditos em platform.openai.com (sem créditos, a leitura dá erro e nada é cobrado). As fotos são enviadas à OpenAI (EUA); pela política da API não são usadas para treinar modelos, mas podem ficar guardadas até 30 dias. Confirme com o responsável pela LGPD do cartório.";
        RotuloChave.Text = gemini ? "Chave do Google Gemini" : "Chave da API da OpenAI";
        DicaChave.Text = gemini
            ? "Crie de graça em aistudio.google.com → Get API key (só precisa de uma conta Google, sem cartão). Fica salva criptografada só para o seu usuário do Windows."
            : "Crie em platform.openai.com → API keys (começa com sk-). Fica salva criptografada só para o seu usuário do Windows.";
        DicaModelo.Text = gemini
            ? "Deixe “gemini-flash-latest” (sempre o mais recente). Se um modelo for desativado pelo Google, o app escolhe outro sozinho. Clique em Testar para ver a lista."
            : "“mini” é mais barato; sem “mini” é mais preciso. Clique em Testar para ver os modelos da sua conta.";
        NovaChave.Password = _atual.NovaChave;
        ModeloOnline.ItemsSource = _atual.Modelos;
        ModeloOnline.Text = _atual.Modelo;
        ResultadoTeste.Text = string.Empty;
        AtualizarChaveAtual();
    }

    /// <summary>Guarda o que foi digitado no painel para o serviço que estava selecionado.</summary>
    private void GuardarPainel()
    {
        if (_atual is null) return;
        _atual.NovaChave = NovaChave.Password;
        _atual.Modelo = ModeloOnline.Text;
    }

    private void AtualizarChaveAtual()
    {
        if (_atual is null) return;
        var chave = _atual.Apagar ? null : _atual.Chaves.Carregar();
        ChaveAtual.Text = chave is null ? "Nenhuma chave salva." : $"Chave salva: {ApiKeyStore.Mascarar(chave)}";
    }

    private async void AoTestarChave(object sender, RoutedEventArgs e)
    {
        if (_atual is not { } provedor) return;
        GuardarPainel();
        BotaoTestar.IsEnabled = false;
        ResultadoTeste.Foreground = Brushes.Gray;
        ResultadoTeste.Text = "Testando…";
        try
        {
            var chave = provedor.ChaveParaUsar() ?? "";
            var modelos = provedor == _gemini
                ? await new GeminiService().TestarChaveAsync(chave)
                : await new ChatGptService().TestarChaveAsync(chave);
            var atual = ModeloOnline.Text;
            if (modelos.Count > 0) { provedor.Modelos = modelos; ModeloOnline.ItemsSource = modelos; }
            ModeloOnline.Text = atual;
            ResultadoTeste.Foreground = new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32));
            ResultadoTeste.Text = modelos.Contains(atual.Trim())
                ? $"✔ Chave válida. Modelo “{atual}” disponível."
                : $"✔ Chave válida. Atenção: o modelo “{atual}” não está na lista — escolha um da lista.";
        }
        catch (CertidaoException ex)
        {
            ResultadoTeste.Foreground = new SolidColorBrush(Color.FromRgb(0xB0, 0x1E, 0x1E));
            ResultadoTeste.Text = "✖ " + ex.Message;
        }
        finally
        {
            BotaoTestar.IsEnabled = true;
        }
    }

    private void AoApagarChave(object sender, RoutedEventArgs e)
    {
        if (_atual is null) return;
        _atual.Apagar = true;
        _atual.NovaChave = string.Empty;
        NovaChave.Password = string.Empty;
        AtualizarChaveAtual();
    }

    private void AoMudarConfianca(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ValorConfianca is not null) ValorConfianca.Text = $"{e.NewValue:0}";
    }

    private void AoRestaurarAbertura(object sender, RoutedEventArgs e) => Abertura.Text = AppConfig.TextoAberturaPadrao;
    private void AoRestaurarFechamento(object sender, RoutedEventArgs e) => Fechamento.Text = AppConfig.TextoFechamentoPadrao;
    private void AoCancelar(object sender, RoutedEventArgs e) => DialogResult = false;

    private void AoSalvar(object sender, RoutedEventArgs e)
    {
        GuardarPainel();
        _config.TextoAbertura = Abertura.Text.Trim();
        _config.TextoFechamento = Fechamento.Text.Trim();
        _config.ConfiancaMinima = (int)Confianca.Value;
        _config.RemoverBarrasPorPadrao = RemoverBarrasPadrao.IsChecked == true;
        _config.MotorLeitura = Selecionado?.Motor ?? MotorLeitura.Local;
        _config.ModeloGemini = string.IsNullOrWhiteSpace(_gemini.Modelo) ? AppConfig.ModeloGeminiPadrao : _gemini.Modelo.Trim();
        _config.ModeloChatGpt = string.IsNullOrWhiteSpace(_chatGpt.Modelo) ? AppConfig.ModeloChatGptPadrao : _chatGpt.Modelo.Trim();

        if (Selecionado is { } p && string.IsNullOrWhiteSpace(p.ChaveParaUsar()))
        {
            System.Windows.MessageBox.Show(this, $"Para usar {(p == _gemini ? "o Google Gemini" : "o ChatGPT")}, informe a chave.", Title,
                System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            NovaChave.Focus();
            return;
        }

        try
        {
            foreach (var prov in new[] { _gemini, _chatGpt })
            {
                if (prov.Apagar && prov.NovaChave.Trim().Length == 0) prov.Chaves.Remover();
                if (prov.NovaChave.Trim().Length > 0) prov.Chaves.Salvar(prov.NovaChave);
            }
            _configService.Salvar(_config);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, "Não foi possível salvar as configurações: " + ex.Message, Title,
                System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
    }
}
