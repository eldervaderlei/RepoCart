using System.Collections.ObjectModel;
using System.IO;
using CertidaoInteiroTeor.Core.Errors;
using CertidaoInteiroTeor.Core.Online;
using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Ocr;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.App.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly ConfigService _configService;
    private readonly ImagePreprocessor _imagens = new();
    private readonly LeitorHibrido _ocr = new();
    private readonly ChatGptService _chatGpt = new();
    private readonly ClaudeService _claude = new();
    private readonly GeminiService _gemini = new();
    private readonly IDialogos _dialogos;

    private AppConfig _config;
    private PaginaViewModel? _paginaSelecionada;
    private string _texto = string.Empty;
    private string _livro = string.Empty, _folha = string.Empty, _termo = string.Empty;
    /// <summary>Folha escolhida na janela de páginas do PDF (usada se a leitura não achar a folha).</summary>
    private string? _folhaDoPdf;
    private string _corpo = string.Empty;
    private IReadOnlyList<string> _averbacoes = [];
    private Matricula? _matricula;
    private DadosCertidao? _ultimosDados;
    private bool _temLeitura;
    private string _ultimoTextoGerado = string.Empty;
    private bool _removerBarras;
    private bool _ocupado;
    private bool _selecionandoArea;
    private int _trechosIlegiveis;
    private string _status = string.Empty;
    private CancellationTokenSource? _cancelamento;

    public MainViewModel(ConfigService configService, AppConfig config, IDialogos dialogos)
    {
        _configService = configService;
        _config = config;
        _dialogos = dialogos;
        _removerBarras = config.RemoverBarrasPorPadrao;
        Paginas.CollectionChanged += (_, _) => OnPropertyChanged(nameof(TemFotos));

        AdicionarFotosCommand = new RelayCommand(() => _ = AdicionarArquivosAsync(_dialogos.EscolherFotos()), () => !Ocupado);
        RemoverFotoCommand = new RelayCommand(RemoverSelecionada, () => !Ocupado && PaginaSelecionada is not null);
        LimparCommand = new RelayCommand(() => _ = LimparAsync(), () => !Ocupado && (Paginas.Count > 0 || Texto.Length > 0));
        MoverAcimaCommand = new RelayCommand(() => Mover(-1), () => !Ocupado && PaginaSelecionada is not null && Paginas.IndexOf(PaginaSelecionada) > 0);
        MoverAbaixoCommand = new RelayCommand(() => Mover(1), () => !Ocupado && PaginaSelecionada is not null && Paginas.IndexOf(PaginaSelecionada) < Paginas.Count - 1);
        GirarCommand = new RelayCommand(Girar, () => !Ocupado && PaginaSelecionada is not null);
        CortarPaginaCommand = new RelayCommand(() => _ = CortarPaginaAsync(), () => !Ocupado && PaginaSelecionada is not null);
        MelhorarImagemCommand = new RelayCommand(() => _ = MelhorarImagemAsync(), () => !Ocupado && PaginaSelecionada is not null);
        RestaurarOriginalCommand = new RelayCommand(RestaurarOriginal, () => !Ocupado && PaginaSelecionada?.Modificada == true);
        LimparAreasCommand = new RelayCommand(() => PaginaSelecionada?.Areas.Clear(), () => !Ocupado && PaginaSelecionada?.Areas.Count > 0);
        LerCommand = new RelayCommand(() => _ = LerAsync(), () => !Ocupado && Paginas.Count > 0);
        CancelarCommand = new RelayCommand(() => _cancelamento?.Cancel(), () => Ocupado);
        CopiarCommand = new RelayCommand(Copiar, () => !string.IsNullOrWhiteSpace(Texto));
        ExportarCommand = new RelayCommand(Exportar, () => !string.IsNullOrWhiteSpace(Texto));
        ConfiguracoesCommand = new RelayCommand(AbrirConfiguracoes, () => !Ocupado);
    }

    public ObservableCollection<PaginaViewModel> Paginas { get; } = [];
    public bool TemFotos => Paginas.Count > 0;

    public PaginaViewModel? PaginaSelecionada
    {
        get => _paginaSelecionada;
        set => Set(ref _paginaSelecionada, value);
    }

    /// <summary>Texto da certidão exibido no editor (editável pelo escrevente).</summary>
    public string Texto
    {
        get => _texto;
        set { if (Set(ref _texto, value)) OnPropertyChanged(nameof(TemTexto)); }
    }

    public bool TemTexto => Texto.Length > 0;

    public string Livro { get => _livro; set => AtualizarCampo(ref _livro, value); }
    public string Folha { get => _folha; set => AtualizarCampo(ref _folha, value); }
    public string Termo { get => _termo; set => AtualizarCampo(ref _termo, value); }

    public bool RemoverBarras
    {
        get => _removerBarras;
        set
        {
            if (_removerBarras == value) return;
            if (_temLeitura && Texto != _ultimoTextoGerado)
            {
                OnPropertyChanged(); // mantém o estado até o escrevente confirmar
                _ = ConfirmarTrocaDeBarrasAsync(value);
                return;
            }
            _removerBarras = value;
            OnPropertyChanged();
            RegerarTexto();
        }
    }

    public bool SelecionandoArea { get => _selecionandoArea; set => Set(ref _selecionandoArea, value); }

    public int TrechosIlegiveis { get => _trechosIlegiveis; private set => Set(ref _trechosIlegiveis, value); }

    public bool Ocupado
    {
        get => _ocupado;
        private set { if (Set(ref _ocupado, value)) OnPropertyChanged(nameof(Livre)); }
    }

    public bool Livre => !Ocupado;

    public bool UsaOnline => _config.MotorLeitura != MotorLeitura.Local;

    public string AvisoPrivacidade => _config.MotorLeitura switch
    {
        MotorLeitura.Gemini => "Leitura pelo Google Gemini: as fotos são enviadas ao Google.",
        MotorLeitura.ChatGpt => "Leitura pelo ChatGPT: as fotos são enviadas à OpenAI.",
        MotorLeitura.Claude => "Leitura pelo Claude: as fotos são enviadas à Anthropic.",
        _ => "Tudo é lido neste computador. Nada é enviado para a internet.",
    };

    public string DescricaoMotor => _config.MotorLeitura switch
    {
        MotorLeitura.Gemini => $"Leitura: Google Gemini ({_config.ModeloGemini})",
        MotorLeitura.ChatGpt => $"Leitura: ChatGPT ({_config.ModeloChatGpt})",
        MotorLeitura.Claude => $"Leitura: Claude ({_config.ModeloClaude})",
        _ => "Leitura: neste computador",
    };
    public string Status { get => _status; private set => Set(ref _status, value); }

    public RelayCommand AdicionarFotosCommand { get; }
    public RelayCommand RemoverFotoCommand { get; }
    public RelayCommand LimparCommand { get; }
    public RelayCommand MoverAcimaCommand { get; }
    public RelayCommand MoverAbaixoCommand { get; }
    public RelayCommand GirarCommand { get; }
    public RelayCommand CortarPaginaCommand { get; }
    public RelayCommand MelhorarImagemCommand { get; }
    public RelayCommand RestaurarOriginalCommand { get; }
    public RelayCommand LimparAreasCommand { get; }
    public RelayCommand LerCommand { get; }
    public RelayCommand CancelarCommand { get; }
    public RelayCommand CopiarCommand { get; }
    public RelayCommand ExportarCommand { get; }
    public RelayCommand ConfiguracoesCommand { get; }

    public async Task AdicionarArquivosAsync(IEnumerable<string> caminhos)
    {
        var lista = caminhos.ToList();
        if (lista.Count == 0 || Ocupado) return;

        var ignorados = lista.Where(c => !ImagePreprocessor.ExtensaoSuportada(c) && !Services.PdfParaImagens.EhPdf(c))
                             .Select(Path.GetFileName).ToList();
        var erros = new List<string>();
        var pequenas = new List<string>();
        var ruins = new List<string>();
        // Páginas de PDF viram imagens temporárias; a pasta é apagada logo depois (podem ter dados pessoais).
        var pastaPdf = Path.Combine(Path.GetTempPath(), "CartorioSuite", Guid.NewGuid().ToString("N"));
        Ocupado = true;
        try
        {
            foreach (var arquivo in lista)
            {
                IReadOnlyList<string> imagens;
                var ehPdf = Services.PdfParaImagens.EhPdf(arquivo);
                if (ehPdf)
                {
                    Status = $"Abrindo o PDF {Path.GetFileName(arquivo)}…";
                    try
                    {
                        using var pdf = await Services.DocumentoPdf.AbrirAsync(arquivo);
                        if (pdf.Paginas == 0)
                        {
                            erros.Add($"O PDF \"{pdf.Nome}\" não tem páginas.");
                            continue;
                        }
                        // Livro escaneado com várias folhas: o escrevente escolhe a(s) página(s) da folha desejada.
                        var escolha = pdf.Paginas == 1
                            ? new Views.EscolhaPaginasPdf([0], new Dictionary<int, string>(), null)
                            : _dialogos.EscolherPaginasPdf(pdf);
                        if (escolha is null) continue;
                        var salvas = new List<string>();
                        foreach (var indice in escolha.Paginas)
                        {
                            Status = $"Abrindo {pdf.Nome}: página {indice + 1} ({salvas.Count + 1} de {escolha.Paginas.Count})…";
                            salvas.Add(await pdf.SalvarPaginaAsync(indice, pastaPdf, escolha.Rotulos.GetValueOrDefault(indice)));
                        }
                        imagens = salvas;
                        if (escolha.Folha is not null)
                        {
                            _folhaDoPdf = escolha.Folha;
                            if (Folha.Length == 0) Folha = escolha.Folha;
                        }
                    }
                    catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
                    {
                        erros.Add(ex.Message);
                        continue;
                    }
                }
                else if (ImagePreprocessor.ExtensaoSuportada(arquivo))
                {
                    imagens = [arquivo];
                    if (Paginas.Count == 0) _folhaDoPdf = null; // começou com foto comum: folha vem da leitura
                }
                else continue;

                foreach (var caminho in imagens)
                {
                    Status = $"Abrindo {Path.GetFileName(caminho)}…";
                    try
                    {
                        var lado = _config.LadoMaximoImagem;
                        var preparada = await Task.Run(() => _imagens.Preparar(caminho, lado));
                        var qualidade = await Task.Run(() => MelhoriaImagem.Avaliar(preparada, ehPdf));
                        AdicionarImagem(preparada);
                        Paginas[^1].AvisoQualidade = qualidade.Boa ? string.Empty : "A foto " + qualidade.Aviso + ".";
                        if (qualidade.PoucaResolucao) pequenas.Add(preparada.NomeOriginal);
                        if (qualidade.Tremida || qualidade.Escura)
                            ruins.Add($"\"{preparada.NomeOriginal}\" {string.Join(" e ", qualidade.Problemas().Where(p => !p.StartsWith("tem pouca")))}");
                    }
                    catch (CertidaoException ex) { erros.Add(ex.Message); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        erros.Add($"Não foi possível abrir \"{Path.GetFileName(caminho)}\": {ex.Message}");
                    }
                }
            }
        }
        finally
        {
            Status = string.Empty;
            Ocupado = false;
            try { if (Directory.Exists(pastaPdf)) Directory.Delete(pastaPdf, true); } catch { /* o Windows limpa a pasta temporária depois */ }
        }

        var houveFalha = erros.Count > 0 || ignorados.Count > 0;
        if (ignorados.Count > 0) erros.Add("Formato não suportado: " + string.Join(", ", ignorados));
        if (pequenas.Count > 0)
            erros.Add($"Foto com pouca resolução ({string.Join(", ", pequenas)}). A leitura fica bem pior. " +
                      "Use a foto ORIGINAL da câmera: o WhatsApp reduz e comprime as fotos. Passe pelo cabo USB, Google Fotos/Drive, " +
                      "e-mail, ou no WhatsApp envie como \"Documento\" (não como foto).");
        if (ruins.Count > 0)
            erros.Add(string.Join("\n", ruins.Select(r => "• " + r + ".")) +
                      "\nO ideal é tirar a foto de novo: celular paralelo à página, luz forte sem flash, tocar na tela para focar e segurar firme. " +
                      "Se não der, use “Melhorar imagem” (acima da foto).");
        if (erros.Count > 0)
            await _dialogos.ErroAsync(houveFalha ? "Alguns arquivos não foram abertos" : "Atenção à qualidade da foto", string.Join("\n\n", erros));
    }

    public void AdicionarImagem(PreparedImage imagem)
    {
        var pagina = new PaginaViewModel(imagem);
        Paginas.Add(pagina);
        Renumerar();
        PaginaSelecionada = pagina;
    }

    public async Task LerAsync()
    {
        if (_temLeitura && Texto != _ultimoTextoGerado &&
            !await _dialogos.ConfirmarAsync("Ler novamente?", "O texto atual, com as suas edições, será substituído por uma nova leitura.", "Ler novamente"))
            return;

        Ocupado = true;
        SelecionandoArea = false;
        _cancelamento = new CancellationTokenSource();
        var token = _cancelamento.Token;
        try
        {
            var paginas = Paginas.Select(p => (p.Imagem, Areas: p.Areas.Select(a => a.Pixels).ToList())).ToList();
            var lidos = new List<TermoLido>();

            if (_config.MotorLeitura is MotorLeitura.ChatGpt or MotorLeitura.Gemini or MotorLeitura.Claude)
            {
                var motor = _config.MotorLeitura;
                var nome = motor switch { MotorLeitura.Gemini => "Google Gemini", MotorLeitura.Claude => "Claude", _ => "ChatGPT" };
                var chave = (motor switch
                {
                    MotorLeitura.Gemini => ApiKeyStore.Gemini(),
                    MotorLeitura.Claude => ApiKeyStore.Claude(),
                    _ => ApiKeyStore.OpenAi(),
                }).Carregar();
                if (string.IsNullOrWhiteSpace(chave))
                    throw new CertidaoException(CertidaoErrorKind.SemChave,
                        $"A leitura está configurada para o {nome}, mas não há chave salva. Abra Configurações.");

                Status = $"Enviando as fotos ao {nome}…";
                var imagens = await Task.Run(() => MontarImagensOnline(paginas), token);
                // Se o modelo configurado foi aposentado pelo serviço, o app troca sozinho e guarda a escolha.
                void TrocarModelo(string novo)
                {
                    switch (motor)
                    {
                        case MotorLeitura.Gemini: _config.ModeloGemini = novo; break;
                        case MotorLeitura.Claude: _config.ModeloClaude = novo; break;
                        default: _config.ModeloChatGpt = novo; break;
                    }
                    try { _configService.Salvar(_config); } catch (IOException) { }
                    OnPropertyChanged(nameof(DescricaoMotor));
                    Status = $"Modelo atualizado para {novo}. Lendo…";
                }

                var andamento = new Progress<string>(m => Status = m);
                lidos.Add(motor switch
                {
                    MotorLeitura.Gemini => await _gemini.LerAsync(chave, _config.ModeloGemini, imagens, token, TrocarModelo, andamento),
                    MotorLeitura.Claude => await _claude.LerAsync(chave, _config.ModeloClaude, imagens, token, TrocarModelo, andamento),
                    _ => await _chatGpt.LerAsync(chave, _config.ModeloChatGpt, imagens, token, TrocarModelo, andamento),
                });
            }
            else
            {
                Status = "Preparando o leitor de texto…";
                await App.InicializacaoOcr;
                var confianca = _config.ConfiancaMinima;
                _paginasPeloWindows = 0;
                for (var i = 0; i < paginas.Count; i++)
                {
                    Status = paginas.Count == 1 ? "Lendo a foto…" : $"Lendo a foto {i + 1} de {paginas.Count}…";
                    var (img, areas) = paginas[i];
                    lidos.Add(await Task.Run(() => LerPagina(img, areas, confianca, token), token));
                }
            }

            var corpo = TermoTextBuilder.JuntarLinhas(lidos.Select(l => l.Corpo));
            if (corpo.Length == 0 && lidos.All(l => l.Averbacoes.Count == 0))
                throw new CertidaoException(CertidaoErrorKind.NenhumTextoEncontrado,
                    "Nenhum texto foi encontrado nas fotos. Confira se a foto está nítida e iluminada, ou marque a área do termo.");

            _corpo = corpo;
            _averbacoes = lidos.SelectMany(l => l.Averbacoes).ToList();
            _livro = lidos.Select(l => l.Livro).FirstOrDefault(v => v.Length > 0) ?? string.Empty;
            // A folha escolhida na janela do PDF vale mais que a lida pelo OCR (o número pequeno do
            // cabeçalho costuma ser lido errado: em páginas reais saiu 247 para a folha 42).
            _folha = _folhaDoPdf ?? lidos.Select(l => l.Folha).FirstOrDefault(v => v.Length > 0) ?? string.Empty;
            _termo = lidos.Select(l => l.Termo).FirstOrDefault(v => v.Length > 0) ?? string.Empty;
            _matricula = lidos.Select(l => l.Matricula).FirstOrDefault(m => m is not null);
            OnPropertyChanged(nameof(Livro));
            OnPropertyChanged(nameof(Folha));
            OnPropertyChanged(nameof(Termo));
            TrechosIlegiveis = lidos.Sum(l => l.TrechosIlegiveis);
            _temLeitura = true;
            RegerarTexto();

            var aviso = Livro.Length == 0 || Folha.Length == 0 || Termo.Length == 0
                ? "Leitura concluída. Preencha Livro, Folha e Termo e confira o texto com a foto."
                : _matricula is not null
                    ? "Leitura concluída. Matrícula conferida pelos dígitos verificadores. Confira o texto com a foto."
                    : "Leitura concluída. Confira o texto palavra por palavra com a foto.";
            if (_config.MotorLeitura == MotorLeitura.Local && _paginasPeloWindows > 0)
                aviso += " (O leitor do Windows leu melhor e foi usado.)";
            _dialogos.Notificar(aviso);
        }
        catch (OperationCanceledException)
        {
            _dialogos.Notificar("Leitura cancelada.", sucesso: false);
        }
        catch (CertidaoException ex)
        {
            await _dialogos.ErroAsync("Não foi possível ler o texto", ex.Message);
        }
        finally
        {
            Status = string.Empty;
            _cancelamento.Dispose();
            _cancelamento = null;
            Ocupado = false;
        }
    }

    /// <summary>Fotos (ou só as áreas marcadas) na ordem de leitura, com legenda para a IA online.</summary>
    private List<ImagemOnline> MontarImagensOnline(List<(PreparedImage Imagem, List<Retangulo> Areas)> paginas)
    {
        var lista = new List<ImagemOnline>();
        for (var i = 0; i < paginas.Count; i++)
        {
            var (img, areas) = paginas[i];
            if (areas.Count == 0)
            {
                lista.Add(new ImagemOnline(ImagePreprocessor.ParaEnvio(img.Jpeg), paginas.Count > 1 ? $"Foto {i + 1} de {paginas.Count}:" : null));
                continue;
            }
            for (var a = 0; a < areas.Count; a++)
                lista.Add(new ImagemOnline(ImagePreprocessor.ParaEnvio(_imagens.Recortar(img, areas[a])),
                    a == 0 ? $"Foto {i + 1} — recorte com o TEXTO DO TERMO:" : $"Foto {i + 1} — recorte com a AVERBAÇÃO {a}:"));
        }
        return lista;
    }

    private TermoLido LerPagina(PreparedImage img, List<Retangulo> areas, int confianca, CancellationToken token)
    {
        // Livro de impressora matricial (letras feitas de pontinhos): une os pontos antes de ler.
        // Só para a leitura; a foto na tela continua a mesma. Medido numa página real: 21% → 81% de acerto.
        if (MelhoriaImagem.PareceImpressaoMatricial(img)) img = MelhoriaImagem.UnirPontosMatricial(img);

        var principal = LerPaginaPrincipal(img, areas, confianca, token);
        // Segundo leitor offline (OCR do Windows): fica a leitura com mais palavras reais em português.
        var windows = Services.LeitorWindows.Ler(img, areas, confianca, token);
        var (escolhida, usouWindows) = PontuacaoLeitura.Escolher(principal, windows);
        if (usouWindows) Interlocked.Increment(ref _paginasPeloWindows);
        return escolhida;
    }

    private int _paginasPeloWindows;

    private TermoLido LerPaginaPrincipal(PreparedImage img, List<Retangulo> areas, int confianca, CancellationToken token)
    {

        if (areas.Count == 0)
            return TermoTextBuilder.Montar(_ocr.Ler(img, null, token), null, confianca, filtrarColunaPrincipal: true);

        var termo = _ocr.Ler(img, areas[0], token);
        var averbacoes = areas.Skip(1).Select(a => _ocr.Ler(img, a, token)).ToList();
        return TermoTextBuilder.Montar(termo, averbacoes, confianca, filtrarColunaPrincipal: false);
    }

    private string CabecalhoAtual => TermoTextBuilder.Cabecalho(Livro, Folha, Termo);

    private void RegerarTexto()
    {
        if (!_temLeitura) return;
        var transcricao = TermoTextBuilder.MontarTranscricao(CabecalhoAtual, _corpo, _averbacoes);
        _ultimoTextoGerado = TextFormatter.MontarCertidao(_config.TextoAbertura, transcricao, _config.TextoFechamento, RemoverBarras);
        Texto = _ultimoTextoGerado;
    }

    /// <summary>Livro/Folha/Termo alterados: atualiza o cabeçalho sem perder edições manuais.</summary>
    private void AtualizarCampo(ref string campo, string valor, [System.Runtime.CompilerServices.CallerMemberName] string? nome = null)
    {
        valor = (valor ?? string.Empty).Trim();
        if (campo == valor) return;
        var cabecalhoAnterior = CabecalhoAtual;
        campo = valor;
        OnPropertyChanged(nome);
        if (!_temLeitura) return;

        if (Texto == _ultimoTextoGerado) RegerarTexto();
        else if (Texto.Contains(cabecalhoAnterior))
        {
            Texto = Texto.Replace(cabecalhoAnterior, CabecalhoAtual);
            _ultimoTextoGerado = _ultimoTextoGerado.Replace(cabecalhoAnterior, CabecalhoAtual);
        }
    }

    private async Task ConfirmarTrocaDeBarrasAsync(bool valor)
    {
        if (!await _dialogos.ConfirmarAsync("Refazer o texto?",
                "O texto foi editado. Ao mudar esta opção, ele será refeito a partir da leitura original e as edições serão perdidas.",
                "Refazer texto"))
            return;
        _removerBarras = valor;
        OnPropertyChanged(nameof(RemoverBarras));
        RegerarTexto();
    }

    private void RemoverSelecionada()
    {
        if (PaginaSelecionada is null) return;
        var indice = Paginas.IndexOf(PaginaSelecionada);
        Paginas.Remove(PaginaSelecionada);
        Renumerar();
        PaginaSelecionada = Paginas.Count == 0 ? null : Paginas[Math.Min(indice, Paginas.Count - 1)];
        if (Paginas.Count == 0) _folhaDoPdf = null; // sem fotos, a folha do PDF anterior não vale mais
    }

    private void Mover(int delta)
    {
        if (PaginaSelecionada is null) return;
        var i = Paginas.IndexOf(PaginaSelecionada);
        var j = i + delta;
        if (j < 0 || j >= Paginas.Count) return;
        var pagina = PaginaSelecionada;
        Paginas.Move(i, j);
        Renumerar();
        PaginaSelecionada = pagina;
    }

    private void Girar()
    {
        if (PaginaSelecionada is null) return;
        PaginaSelecionada.Imagem = _imagens.Girar90(PaginaSelecionada.Imagem);
    }

    /// <summary>Acha a folha na foto, corta a mesa em volta e corrige a perspectiva (como um app de digitalização).</summary>
    private async Task CortarPaginaAsync()
    {
        if (PaginaSelecionada is not { } pagina) return;
        Ocupado = true;
        Status = "Procurando a borda da página…";
        try
        {
            var cortada = await Task.Run(() => MelhoriaImagem.CortarEEndireitar(pagina.Imagem));
            if (cortada is null)
            {
                await _dialogos.ErroAsync("Cortar e endireitar",
                    "Não encontrei a borda da página nesta foto. Isso acontece quando a página já ocupa a foto inteira " +
                    "ou quando o fundo (mesa) é claro como o papel. Dica: fotografe sobre uma superfície escura. " +
                    "Você também pode usar “Marcar área” para indicar o termo.");
                return;
            }
            pagina.Imagem = cortada;
            _dialogos.Notificar("Página cortada e endireitada. Se não ficou bom, use “Voltar à foto original”.");
        }
        finally
        {
            Status = string.Empty;
            Ocupado = false;
        }
    }

    /// <summary>Fundo branco uniforme, letras com mais contraste e nitidez, leve correção de inclinação.</summary>
    private async Task MelhorarImagemAsync()
    {
        if (PaginaSelecionada is not { } pagina) return;
        Ocupado = true;
        Status = "Melhorando a imagem…";
        try
        {
            pagina.Imagem = await Task.Run(() => MelhoriaImagem.Melhorar(pagina.Imagem));
            pagina.AvisoQualidade = string.Empty;
            _dialogos.Notificar("Imagem melhorada. Confira se as letras ficaram legíveis; se piorou, use “Voltar à foto original”.");
        }
        catch (ImageMagick.MagickException)
        {
            await _dialogos.ErroAsync("Melhorar imagem", "Não foi possível melhorar esta imagem.");
        }
        finally
        {
            Status = string.Empty;
            Ocupado = false;
        }
    }

    private void RestaurarOriginal()
    {
        if (PaginaSelecionada is { Modificada: true } pagina) pagina.Imagem = pagina.Original;
    }

    private void Renumerar()
    {
        for (var i = 0; i < Paginas.Count; i++) Paginas[i].Ordem = i + 1;
    }

    /// <summary>Descarta fotos e textos da memória.</summary>
    private async Task LimparAsync()
    {
        if (Texto.Length > 0 &&
            !await _dialogos.ConfirmarAsync("Começar nova certidão?", "As fotos e o texto atual serão descartados.", "Descartar"))
            return;

        Paginas.Clear();
        PaginaSelecionada = null;
        _temLeitura = false;
        _corpo = string.Empty;
        _averbacoes = [];
        _ultimoTextoGerado = string.Empty;
        _livro = _folha = _termo = string.Empty;
        _folhaDoPdf = null;
        _matricula = null;
        _ultimosDados = null;
        OnPropertyChanged(nameof(Livro));
        OnPropertyChanged(nameof(Folha));
        OnPropertyChanged(nameof(Termo));
        TrechosIlegiveis = 0;
        SelecionandoArea = false;
        Texto = string.Empty;
    }

    private void Copiar()
    {
        try
        {
            _dialogos.CopiarParaAreaDeTransferencia(Texto);
            _dialogos.Notificar("Texto copiado. Cole no sistema de certidões.");
        }
        catch (Exception ex)
        {
            _ = _dialogos.ErroAsync("Não foi possível copiar", ex.Message);
        }
    }

    private void Exportar()
    {
        // Sugestão: tipo e matrícula vindos da leitura; nomes da última exportação desta certidão.
        var tipo = _matricula?.Tipo ?? _ultimosDados?.Tipo ?? TipoCertidao.Nascimento;
        var sugestao = new DadosCertidao(
            tipo,
            _ultimosDados?.Pessoas ?? [],
            _matricula?.Formatada ?? _ultimosDados?.Matricula ?? string.Empty,
            DateTime.Today,
            Texto);
        var dados = _dialogos.PedirDadosCertidao(sugestao);
        if (dados is null) return;
        _ultimosDados = dados;

        var primeiro = dados.Pessoas.FirstOrDefault()?.Nome.Trim() ?? "";
        var sufixo = primeiro.Length > 0 ? string.Join("_", primeiro.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(3)) : DateTime.Now.ToString("yyyyMMdd_HHmm");
        var nomeArquivo = $"INTEIRO_TEOR_{dados.Tipo.ToString().ToUpperInvariant()}_{sufixo}.docx";
        foreach (var c in Path.GetInvalidFileNameChars()) nomeArquivo = nomeArquivo.Replace(c, '_');

        var destino = _dialogos.EscolherDestinoDocx(nomeArquivo);
        if (destino is null) return;
        try
        {
            DocxExporter.Exportar(destino, dados);
            _dialogos.Notificar($"Arquivo salvo: {Path.GetFileName(destino)}");
        }
        catch (IOException ex)
        {
            _ = _dialogos.ErroAsync("Não foi possível salvar", $"O arquivo pode estar aberto no Word.\n\n{ex.Message}");
        }
        catch (UnauthorizedAccessException)
        {
            _ = _dialogos.ErroAsync("Não foi possível salvar", "Sem permissão para salvar nesta pasta. Escolha outro local.");
        }
    }

    private void AbrirConfiguracoes()
    {
        if (!_dialogos.AbrirConfiguracoes()) return;

        var anterior = _config;
        _config = _configService.Carregar();
        OnPropertyChanged(nameof(UsaOnline));
        OnPropertyChanged(nameof(AvisoPrivacidade));
        OnPropertyChanged(nameof(DescricaoMotor));
        if (_temLeitura && Texto == _ultimoTextoGerado &&
            (anterior.TextoAbertura != _config.TextoAbertura || anterior.TextoFechamento != _config.TextoFechamento))
            RegerarTexto();
    }

    public void Dispose() => _ocr.Dispose();
}
