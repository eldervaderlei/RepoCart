using System.Windows;
using System.Windows.Media;
using CertidaoInteiroTeor.App.Services;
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
    private readonly Provedor _claude;
    private Provedor? _atual;
    private readonly ApiKeyStore _tokenGitHub = ApiKeyStore.GitHub();
    private bool _apagarToken;

    public SettingsWindow(ConfigService configService)
    {
        InitializeComponent();
        _configService = configService;
        _config = configService.Carregar();
        _gemini = new Provedor(MotorLeitura.Gemini, ApiKeyStore.Gemini(), _config.ModeloGemini, ["gemini-flash-latest"]);
        _chatGpt = new Provedor(MotorLeitura.ChatGpt, ApiKeyStore.OpenAi(), _config.ModeloChatGpt, ["gpt-4.1-mini", "gpt-4.1"]);
        _claude = new Provedor(MotorLeitura.Claude, ApiKeyStore.Claude(), _config.ModeloClaude, ["claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-5-5"]);

        Abertura.Text = _config.TextoAbertura;
        Fechamento.Text = _config.TextoFechamento;
        Confianca.Value = _config.ConfiancaMinima;
        RemoverBarrasPadrao.IsChecked = _config.RemoverBarrasPorPadrao;
        MelhorarFotoAuto.IsChecked = _config.MelhorarFotoAutomaticamente;
        CaminhoConfig.Text = $"As configurações ficam em {configService.CaminhoArquivo}";
        VersaoInstalada.Text = $"Versão instalada: {Atualizador.VersaoTexto}";
        ProcurarAtualizacoes.IsChecked = _config.ProcurarAtualizacoes;
        AtualizarTokenAtual();

        MotorLocal.IsChecked = _config.MotorLeitura == MotorLeitura.Local;
        MotorGemini.IsChecked = _config.MotorLeitura == MotorLeitura.Gemini;
        MotorChatGpt.IsChecked = _config.MotorLeitura == MotorLeitura.ChatGpt;
        MotorClaude.IsChecked = _config.MotorLeitura == MotorLeitura.Claude;
        AoMudarMotor(this, new RoutedEventArgs());
    }

    private Provedor? Selecionado =>
        MotorGemini.IsChecked == true ? _gemini : MotorChatGpt.IsChecked == true ? _chatGpt : MotorClaude.IsChecked == true ? _claude : null;

    private void AoMudarMotor(object sender, RoutedEventArgs e)
    {
        if (PainelOnline is null) return;
        GuardarPainel();
        _atual = Selecionado;
        PainelOnline.Visibility = _atual is null ? Visibility.Collapsed : Visibility.Visible;
        if (_atual is null) return;

        if (_atual == _gemini)
        {
            AvisoOnline.Title = "Dados pessoais (LGPD)";
            AvisoOnline.Message = "As fotos, com nomes, CPFs e filiação, são enviadas ao Google. No plano GRATUITO do Gemini o Google pode usar o conteúdo para melhorar os produtos dele e pessoas podem revisá-lo. Confirme com o responsável pela LGPD do cartório.";
            RotuloChave.Text = "Chave do Google Gemini";
            DicaChave.Text = "Crie de graça em aistudio.google.com → Get API key (só precisa de uma conta Google, sem cartão). Fica salva criptografada só para o seu usuário do Windows.";
            DicaModelo.Text = "Deixe “gemini-flash-latest” (sempre o mais recente). Se um modelo for desativado pelo Google, o app escolhe outro sozinho. Clique em Testar para ver a lista.";
        }
        else if (_atual == _claude)
        {
            AvisoOnline.Title = "Custo e dados pessoais (LGPD)";
            AvisoOnline.Message = "A API da Anthropic é paga por uso: é preciso colocar créditos no Console da Anthropic (sem créditos, a leitura dá erro e nada é cobrado). As fotos, com nomes, CPFs e filiação, são enviadas à Anthropic (EUA); pela política comercial da API, o conteúdo não é usado para treinar modelos. Confirme com o responsável pela LGPD do cartório.";
            RotuloChave.Text = "Chave da API da Anthropic (Claude)";
            DicaChave.Text = "Crie no Console da Anthropic (platform.claude.com) → API Keys (começa com sk-ant-). Atenção: a assinatura do Claude.ai (Pro/Max) não serve aqui; a API tem cobrança própria. Fica salva criptografada só para o seu usuário do Windows.";
            DicaModelo.Text = "“claude-opus-5-5” é o mais preciso (recomendado). “claude-sonnet-5-5” custa a metade e “claude-haiku-5-5” é bem mais barato. Clique em Testar para ver os modelos da sua conta.";
        }
        else
        {
            AvisoOnline.Title = "Custo e dados pessoais (LGPD)";
            AvisoOnline.Message = "A API da OpenAI é paga por uso: é preciso colocar créditos em platform.openai.com (sem créditos, a leitura dá erro e nada é cobrado). As fotos são enviadas à OpenAI (EUA); pela política da API não são usadas para treinar modelos, mas podem ficar guardadas até 30 dias. Confirme com o responsável pela LGPD do cartório.";
            RotuloChave.Text = "Chave da API da OpenAI";
            DicaChave.Text = "Crie em platform.openai.com → API keys (começa com sk-). Fica salva criptografada só para o seu usuário do Windows.";
            DicaModelo.Text = "“mini” é mais barato; sem “mini” é mais preciso. Clique em Testar para ver os modelos da sua conta.";
        }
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
            var modelos = provedor == _gemini ? await new GeminiService().TestarChaveAsync(chave)
                : provedor == _claude ? await new ClaudeService().TestarChaveAsync(chave)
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

    private string? TokenParaUsar() => NovoToken.Password.Trim() is { Length: > 0 } t ? t : (_apagarToken ? null : _tokenGitHub.Carregar());

    private void AtualizarTokenAtual()
    {
        var token = _apagarToken ? null : _tokenGitHub.Carregar();
        TokenAtual.Text = token is null ? "Nenhum token salvo." : $"Token salvo: {ApiKeyStore.Mascarar(token)}";
    }

    private void AoApagarToken(object sender, RoutedEventArgs e)
    {
        _apagarToken = true;
        NovoToken.Password = string.Empty;
        AtualizarTokenAtual();
    }

    private async void AoProcurarAtualizacao(object sender, RoutedEventArgs e)
    {
        BotaoProcurar.IsEnabled = false;
        ResultadoAtualizacao.Foreground = Brushes.Gray;
        ResultadoAtualizacao.Text = "Procurando…";
        try
        {
            // Usa o token digitado agora, mesmo antes de salvar (o download usa o salvo: salve antes de atualizar).
            var nova = await new Atualizacoes().ProcurarAsync(Atualizador.VersaoAtual, TokenParaUsar() ?? "");
            ResultadoAtualizacao.Foreground = new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32));
            if (nova is null)
                ResultadoAtualizacao.Text = $"✔ Você já está na versão mais nova ({Atualizador.VersaoTexto}).";
            else
            {
                ResultadoAtualizacao.Text = $"✔ Versão {nova.Versao.ToString(3)} disponível. Clique em Salvar e depois em “Atualizar para {nova.Versao.ToString(3)}”, no alto da janela.";
                (Owner as MainWindow)?.MostrarAtualizacao(nova);
            }
        }
        catch (InvalidOperationException ex)
        {
            ResultadoAtualizacao.Foreground = new SolidColorBrush(Color.FromRgb(0xB0, 0x1E, 0x1E));
            ResultadoAtualizacao.Text = "✖ " + ex.Message;
        }
        finally
        {
            BotaoProcurar.IsEnabled = true;
        }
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
        _config.MelhorarFotoAutomaticamente = MelhorarFotoAuto.IsChecked == true;
        _config.MotorLeitura = Selecionado?.Motor ?? MotorLeitura.Local;
        _config.ModeloGemini = string.IsNullOrWhiteSpace(_gemini.Modelo) ? AppConfig.ModeloGeminiPadrao : _gemini.Modelo.Trim();
        _config.ModeloChatGpt = string.IsNullOrWhiteSpace(_chatGpt.Modelo) ? AppConfig.ModeloChatGptPadrao : _chatGpt.Modelo.Trim();
        _config.ModeloClaude = string.IsNullOrWhiteSpace(_claude.Modelo) ? AppConfig.ModeloClaudePadrao : _claude.Modelo.Trim();
        _config.ProcurarAtualizacoes = ProcurarAtualizacoes.IsChecked == true;

        if (Selecionado is { } p && string.IsNullOrWhiteSpace(p.ChaveParaUsar()))
        {
            System.Windows.MessageBox.Show(this, $"Para usar {(p == _gemini ? "o Google Gemini" : p == _claude ? "o Claude" : "o ChatGPT")}, informe a chave.", Title,
                System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            NovaChave.Focus();
            return;
        }

        try
        {
            foreach (var prov in new[] { _gemini, _chatGpt, _claude })
            {
                if (prov.Apagar && prov.NovaChave.Trim().Length == 0) prov.Chaves.Remover();
                if (prov.NovaChave.Trim().Length > 0) prov.Chaves.Salvar(prov.NovaChave);
            }
            if (NovoToken.Password.Trim().Length > 0) _tokenGitHub.Salvar(NovoToken.Password);
            else if (_apagarToken) _tokenGitHub.Remover();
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
