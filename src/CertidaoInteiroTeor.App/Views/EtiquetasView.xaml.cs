using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using CertidaoInteiroTeor.App.Etiquetas;
using CertidaoInteiroTeor.App.ViewModels;
using CertidaoInteiroTeor.Core.Etiquetas;
using Microsoft.Win32;

namespace CertidaoInteiroTeor.App.Views;

/// <summary>
/// Aba "Etiquetas": monta o texto do comunicado a partir do modelo escolhido, junta vários na folha
/// e imprime na posição do arquivo modelo do cartório (coluna de 5,6 cm, Arial 8).
/// </summary>
public partial class EtiquetasView : UserControl
{
    private readonly EtiquetasConfigService _servico;
    private readonly EtiquetasConfig _cfg;
    private readonly ObservableCollection<CampoEtiqueta> _campos = [];
    private readonly ObservableCollection<ItemFolha> _folha = [];
    private IReadOnlyList<ModeloComunicado> _modelos = [];
    private bool _carregando;
    private int? _editando; // índice da etiqueta da folha que está sendo corrigida

    public EtiquetasView() : this(new EtiquetasConfigService()) { }

    public EtiquetasView(EtiquetasConfigService servico)
    {
        _carregando = true;
        InitializeComponent();
        _servico = servico;
        _cfg = servico.Carregar();

        Formulario.ItemsSource = _campos;
        ListaFolha.ItemsSource = _folha;
        foreach (var m in _cfg.Folha) _folha.Add(new ItemFolha(m));

        ConfigurarEditor();
        CarregarModelos(_cfg.UltimoModelo);
        CarregarImpressoras();
        InicioCm.Value = Math.Round(_cfg.InicioMm / 10, 1);
        CarregarAjuste();
        _carregando = false;
        AtualizarFolha();
    }

    private IDialogos? Dialogos => Window.GetWindow(this) as IDialogos;

    // ================= Modelos e formulário =================

    private void CarregarModelos(string? selecionar)
    {
        _modelos = ModeloComunicado.Combinar(_cfg.Modelos);
        ListaModelos.ItemsSource = _modelos;
        ListaModelos.SelectedItem = _modelos.FirstOrDefault(m => m.Nome == selecionar) ?? _modelos[0];
    }

    private ModeloComunicado? ModeloAtual => ListaModelos.SelectedItem as ModeloComunicado;

    private void AoEscolherModelo(object sender, SelectionChangedEventArgs e)
    {
        if (ModeloAtual is not { } modelo) return;
        // Mantém o que já foi digitado nos campos de mesmo nome (ex.: Livro, Folha, Termo)
        var anteriores = _campos.ToDictionary(c => c.Campo.Nome, c => c.Valor);
        foreach (var c in _campos) c.Alterado -= AoAlterarCampo;
        _campos.Clear();
        foreach (var campo in modelo.Campos)
        {
            var item = new CampoEtiqueta(campo,
                anteriores.TryGetValue(campo.Nome, out var v) && v.Length > 0 ? v : ModeloComunicado.ValorInicial(campo, DateTime.Today));
            item.Alterado += AoAlterarCampo;
            _campos.Add(item);
        }
        if (!_carregando) { _cfg.UltimoModelo = modelo.Nome; Salvar(); }
        Refazer();
    }

    private void AoAlterarCampo(object? sender, EventArgs e) => Refazer();

    private void Refazer()
    {
        if (ModeloAtual is not { } modelo) return;
        MostrarNoEditor(modelo.Montar(_campos.ToDictionary(c => c.Campo.Nome, c => c.Valor)));
    }

    private void AoRefazerTexto(object sender, RoutedEventArgs e) => Refazer();

    private void AoLimparCampos(object sender, RoutedEventArgs e)
    {
        foreach (var c in _campos) c.Valor = ModeloComunicado.ValorInicial(c.Campo, DateTime.Today);
        TerminarEdicao();
        Refazer();
    }

    private void AoEditarModelo(object sender, RoutedEventArgs e)
    {
        if (ModeloAtual is { } m) AbrirEditorDeModelo(m.Nome, m.Texto, m.Proprio);
    }

    private void AoNovoModelo(object sender, RoutedEventArgs e) =>
        AbrirEditorDeModelo("", "Aos **{Data}**, foi averbado à margem do termo ... **{Nome}** ..., conforme L: {Livro} F: {Folha} T: {Termo} {Cartório}. **{Data do comunicado}**", false);

    private void AbrirEditorDeModelo(string nome, string texto, bool proprio)
    {
        var janela = new EditarModeloWindow(nome, texto, proprio, ModeloComunicado.EhPadrao(nome)) { Owner = Window.GetWindow(this) };
        if (janela.ShowDialog() != true) return;

        _cfg.Modelos.RemoveAll(x => x.Nome.Equals(nome, StringComparison.CurrentCultureIgnoreCase));
        if (janela.Excluir)
        {
            CarregarModelos(nome); // volta ao modelo padrão de mesmo nome, se houver
        }
        else
        {
            _cfg.Modelos.RemoveAll(x => x.Nome.Equals(janela.Nome, StringComparison.CurrentCultureIgnoreCase));
            _cfg.Modelos.Add(new ModeloSalvo { Nome = janela.Nome, Texto = janela.Texto });
            CarregarModelos(janela.Nome);
        }
        Salvar();
    }

    // ================= Ler PDF =================

    private async void AoLerPdf(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Escolha o PDF para fazer a etiqueta",
            Filter = "PDF ou foto (*.pdf;*.jpg;*.jpeg;*.png)|*.pdf;*.jpg;*.jpeg;*.png|Todos os arquivos (*.*)|*.*",
        };
        if (dlg.ShowDialog(Window.GetWindow(this)) == true) await LerDocumentoAsync(dlg.FileName);
    }

    /// <summary>Lê o PDF (ou foto), escolhe o tipo de comunicado e preenche os campos.</summary>
    public async Task LerDocumentoAsync(string caminho)
    {
        if (!LeitorDocumento.Aceita(caminho))
        {
            Dialogos?.Notificar("Use um arquivo PDF ou uma foto (JPG/PNG).", false);
            return;
        }
        var nomeArquivo = System.IO.Path.GetFileName(caminho);
        BotaoLerPdf.IsEnabled = false;
        BotaoLerPdf.Content = "Lendo…";
        AvisoPdf.IsOpen = false;
        try
        {
            var sugestoes = await LeitorDocumento.SugerirTodasAsync(caminho, _modelos);
            if (sugestoes.Count == 1) AplicarSugestao(sugestoes[0], nomeArquivo);
            else PorTodasNaFolha(sugestoes, nomeArquivo);
        }
        catch (Exception ex)
        {
            AvisoPdf.Title = nomeArquivo;
            AvisoPdf.Message = ex is InvalidOperationException ? ex.Message : $"Não foi possível ler o arquivo ({ex.Message}).";
            AvisoPdf.Severity = Wpf.Ui.Controls.InfoBarSeverity.Error;
            AvisoPdf.IsOpen = true;
        }
        finally
        {
            BotaoLerPdf.IsEnabled = true;
            BotaoLerPdf.Content = "Ler PDF";
        }
    }

    /// <summary>PDF com várias comunicações (lote da CRC): cada uma vira uma etiqueta na folha.</summary>
    internal void PorTodasNaFolha(IReadOnlyList<SugestaoComunicado> sugestoes, string nomeArquivo)
    {
        TerminarEdicao();
        var primeira = _folha.Count + 1;
        var linhas = new List<string>();
        var incompletas = 0;
        for (var i = 0; i < sugestoes.Count; i++)
        {
            var s = sugestoes[i];
            var modelo = _modelos.First(m => m.Nome == s.Modelo);
            var campos = modelo.Campos.ToDictionary(c => c.Nome,
                c => s.Campos.TryGetValue(c.Nome, out var v) && v.Length > 0 ? v : ModeloComunicado.ValorInicial(c, DateTime.Today));
            _folha.Add(new ItemFolha(Marcacao.Escrever(modelo.Montar(campos))));
            var faltando = modelo.Nome == "Texto livre" ? ["tipo não reconhecido"] : s.Faltando(modelo);
            if (faltando.Count > 0) incompletas++;
            linhas.Add($"{primeira + i}. {s.Modelo}" + (s.Observacao.Length > 0 ? $" — {s.Observacao}" : "") +
                       (faltando.Count > 0 ? $" FALTA: {string.Join(", ", faltando)}." : ""));
        }
        AtualizarFolha();

        AvisoPdf.Title = $"{nomeArquivo}: {sugestoes.Count} comunicações postas na folha";
        AvisoPdf.Message = (incompletas > 0
            ? $"{incompletas} etiqueta(s) com dados faltando (____): clique nela na folha para corrigir. "
            : "Confira cada etiqueta com o documento (clique nela na folha para corrigir). ") + "\n" + string.Join("\n", linhas);
        AvisoPdf.Severity = incompletas > 0 ? Wpf.Ui.Controls.InfoBarSeverity.Warning : Wpf.Ui.Controls.InfoBarSeverity.Success;
        AvisoPdf.IsOpen = true;
        Dialogos?.Notificar($"{sugestoes.Count} etiquetas na folha, uma por comunicação.");
    }

    internal void AplicarSugestao(SugestaoComunicado sugestao, string nomeArquivo)
    {
        TerminarEdicao();
        var modelo = _modelos.First(m => m.Nome == sugestao.Modelo);
        foreach (var c in _campos) c.Valor = ""; // não leva dados do comunicado anterior
        if (ModeloAtual != modelo) ListaModelos.SelectedItem = modelo;
        foreach (var c in _campos)
            c.Valor = sugestao.Campos.TryGetValue(c.Campo.Nome, out var v) && v.Length > 0 ? v : ModeloComunicado.ValorInicial(c.Campo, DateTime.Today);
        Refazer();

        var faltando = sugestao.Faltando(modelo);
        AvisoPdf.Title = $"Lido: {nomeArquivo}";
        if (modelo.Nome == "Texto livre")
        {
            AvisoPdf.Message = "Não reconheci o tipo de comunicado neste documento. Escolha o tipo na lista e preencha os campos.";
            AvisoPdf.Severity = Wpf.Ui.Controls.InfoBarSeverity.Warning;
        }
        else if (faltando.Count == 0)
        {
            AvisoPdf.Message = $"Tipo: {modelo.Nome}. Todos os campos foram preenchidos — confira com o documento antes de pôr na folha.";
            AvisoPdf.Severity = Wpf.Ui.Controls.InfoBarSeverity.Success;
        }
        else
        {
            AvisoPdf.Message = $"Tipo: {modelo.Nome}. Não encontrei: {string.Join(", ", faltando)}. Complete esses campos e confira o resto.";
            AvisoPdf.Severity = Wpf.Ui.Controls.InfoBarSeverity.Warning;
        }
        if (sugestao.Observacao.Length > 0) AvisoPdf.Message += "\n" + sugestao.Observacao;
        AvisoPdf.IsOpen = true;
    }

    // ================= Editor da etiqueta =================

    private void ConfigurarEditor()
    {
        Editor.Width = ImpressaoEtiquetas.ColunaLargura;
        Editor.Document = NovoDocumento();
        Editor.Padding = new Thickness(0);
    }

    /// <summary>A etiqueta aparece ampliada (é pequena no papel), cabendo na largura da coluna.</summary>
    private void AoRedimensionarEtiqueta(object sender, SizeChangedEventArgs e)
    {
        var largura = ImpressaoEtiquetas.ColunaLargura + Papel.Padding.Left + Papel.Padding.Right + 2;
        var escala = Math.Clamp((AreaEtiqueta.ActualWidth - 40) / largura, 1, 2.2);
        ZoomEtiqueta.ScaleX = ZoomEtiqueta.ScaleY = escala;
    }

    private static FlowDocument NovoDocumento() => new()
    {
        FontFamily = ImpressaoEtiquetas.Fonte,
        FontSize = ImpressaoEtiquetas.FonteDip,
        TextAlignment = TextAlignment.Justify,
        LineHeight = ImpressaoEtiquetas.AlturaLinha,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        PagePadding = new Thickness(ImpressaoEtiquetas.Recuo, 0, 0, 0),
        PageWidth = ImpressaoEtiquetas.ColunaLargura,
        Foreground = Brushes.Black,
    };

    private void MostrarNoEditor(IReadOnlyList<Trecho> trechos)
    {
        var doc = NovoDocumento();
        var p = new Paragraph { Margin = new Thickness(0) };
        foreach (var t in trechos)
            p.Inlines.Add(new Run(t.Texto) { FontWeight = t.Negrito ? FontWeights.Bold : FontWeights.Normal });
        doc.Blocks.Add(p);
        Editor.Document = doc;
    }

    /// <summary>Texto que está no editor (com as correções feitas à mão).</summary>
    private IReadOnlyList<Trecho> LerEditor()
    {
        var trechos = new List<Trecho>();
        var primeiro = true;
        foreach (var bloco in Editor.Document.Blocks.OfType<Paragraph>())
        {
            if (!primeiro) trechos.Add(new Trecho(" "));
            primeiro = false;
            Ler(bloco.Inlines, trechos);
        }
        var lista = Marcacao.Juntar(trechos).ToList();
        // tira espaços sobrando no começo e no fim
        if (lista.Count > 0) lista[0] = lista[0] with { Texto = lista[0].Texto.TrimStart() };
        if (lista.Count > 0) lista[^1] = lista[^1] with { Texto = lista[^1].Texto.TrimEnd() };
        return Marcacao.Juntar(lista);

        static void Ler(InlineCollection inlines, List<Trecho> destino)
        {
            foreach (var inline in inlines)
            {
                switch (inline)
                {
                    case Run r: destino.Add(new Trecho(r.Text, r.FontWeight.ToOpenTypeWeight() >= 600)); break;
                    case Span s: Ler(s.Inlines, destino); break;
                    case LineBreak: destino.Add(new Trecho(" ")); break;
                }
            }
        }
    }

    private void AoMudarSelecao(object sender, RoutedEventArgs e)
    {
        var peso = Editor.Selection.GetPropertyValue(TextElement.FontWeightProperty);
        BotaoNegrito.IsChecked = peso is FontWeight f && f.ToOpenTypeWeight() >= 600;
    }

    private void AoClicarNegrito(object sender, RoutedEventArgs e)
    {
        EditingCommands.ToggleBold.Execute(null, Editor);
        Editor.Focus();
    }

    private void AoCopiar(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(Marcacao.TextoSimples(LerEditor()));
        Dialogos?.Notificar("Texto copiado.");
    }

    // ================= Folha =================

    private async void AoAdicionarNaFolha(object sender, RoutedEventArgs e)
    {
        var trechos = LerEditor();
        if (trechos.Count == 0) return;
        if (Marcacao.TextoSimples(trechos).Contains("____") && Dialogos is { } d &&
            !await d.ConfirmarAsync("Faltam dados", "Ainda há campos em branco (____) nesta etiqueta. Colocar na folha assim mesmo?", "Pôr na folha"))
            return;

        var item = new ItemFolha(Marcacao.Escrever(trechos));
        if (_editando is int i && i < _folha.Count) _folha[i] = item;
        else _folha.Add(item);
        TerminarEdicao();
        AtualizarFolha();
        Dialogos?.Notificar(_folha.Count == 1 ? "Etiqueta na folha. Pode montar outra ou imprimir." : $"{_folha.Count} etiquetas na folha.");
    }

    private void AoSelecionarDaFolha(object sender, SelectionChangedEventArgs e)
    {
        if (ListaFolha.SelectedItem is not ItemFolha item) return;
        _editando = ListaFolha.SelectedIndex;
        MostrarNoEditor(Marcacao.Ler(item.Marcacao));
        BotaoAdicionar.Content = "Salvar na folha";
        AtualizarPrevia();
    }

    private void TerminarEdicao()
    {
        _editando = null;
        BotaoAdicionar.Content = "Pôr na folha";
        ListaFolha.SelectedItem = null;
    }

    private void AoSubir(object sender, RoutedEventArgs e) => Mover(sender, -1);
    private void AoDescer(object sender, RoutedEventArgs e) => Mover(sender, +1);

    private void Mover(object sender, int passo)
    {
        if ((sender as FrameworkElement)?.Tag is not ItemFolha item) return;
        var i = _folha.IndexOf(item);
        var j = i + passo;
        if (i < 0 || j < 0 || j >= _folha.Count) return;
        TerminarEdicao();
        _folha.Move(i, j);
        AtualizarFolha();
    }

    private void AoRemover(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ItemFolha item) return;
        TerminarEdicao();
        _folha.Remove(item);
        AtualizarFolha();
    }

    private async void AoLimparFolha(object sender, RoutedEventArgs e)
    {
        if (_folha.Count == 0) return;
        if (Dialogos is { } d && !await d.ConfirmarAsync("Limpar a folha", $"Tirar as {_folha.Count} etiqueta(s) da folha?", "Limpar")) return;
        TerminarEdicao();
        _folha.Clear();
        AtualizarFolha();
    }

    private IReadOnlyList<IReadOnlyList<Trecho>> Etiquetas() => _folha.Select(f => Marcacao.Ler(f.Marcacao)).ToList();

    private void AtualizarFolha()
    {
        if (_carregando) return;
        _cfg.Folha = _folha.Select(f => f.Marcacao).ToList();
        Salvar();
        TituloFolha.Text = _folha.Count == 0 ? "Folha para imprimir" : $"Folha para imprimir ({_folha.Count})";
        ListaFolha.Visibility = _folha.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        AtualizarPrevia();
    }

    private void AtualizarPrevia()
    {
        if (_carregando) return;
        FolhaVazia.Visibility = _folha.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var paginas = ImpressaoEtiquetas.MontarPaginas(Etiquetas(), _cfg.InicioMm, _cfg.Ajuste(ImpressoraAtual), guia: true, destacar: _editando);
        var itens = new List<UIElement>();
        for (var i = 0; i < paginas.Count && _folha.Count > 0; i++)
        {
            var pilha = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            pilha.Children.Add(new TextBlock
            {
                Text = paginas.Count > 1 ? $"Folha {i + 1} de {paginas.Count}" : "Folha A4",
                FontSize = 12, Margin = new Thickness(2, 0, 0, 4),
                Foreground = (Brush)FindResource("TextFillColorSecondaryBrush"),
            });
            pilha.Children.Add(new Border
            {
                Background = Brushes.White,
                Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 1, Opacity = 0.18 },
                Child = new Viewbox { Stretch = Stretch.Uniform, Child = paginas[i] },
            });
            itens.Add(pilha);
        }
        Previa.ItemsSource = itens;
    }

    // ================= Impressoras e posição =================

    private string? ImpressoraAtual => ListaImpressoras.SelectedItem as string;

    private void CarregarImpressoras()
    {
        var atual = ImpressoraAtual ?? _cfg.Impressora;
        var lista = ImpressaoEtiquetas.Impressoras();
        ListaImpressoras.ItemsSource = lista;
        ListaImpressoras.SelectedItem =
            lista.FirstOrDefault(n => n.Equals(atual, StringComparison.OrdinalIgnoreCase))
            ?? lista.FirstOrDefault(n => n.Equals(ImpressaoEtiquetas.ImpressoraPadrao(), StringComparison.OrdinalIgnoreCase))
            ?? lista.FirstOrDefault();
    }

    private void AoAtualizarImpressoras(object sender, RoutedEventArgs e)
    {
        CarregarImpressoras();
        Dialogos?.Notificar($"{ListaImpressoras.Items.Count} impressora(s) encontrada(s).");
    }

    private async void AoAdicionarImpressora(object sender, RoutedEventArgs e)
    {
        try { ImpressaoEtiquetas.AdicionarImpressoraDaRede(); }
        catch (Exception ex) { if (Dialogos is { } d) await d.ErroAsync("Adicionar impressora", ex.Message); return; }
        if (Dialogos is { } dlg)
            await dlg.ConfirmarAsync("Adicionar impressora da rede",
                "O Windows vai procurar as impressoras da rede — não precisa saber o IP.\n\n" +
                "Escolha a impressora na janela que abriu e conclua. Depois clique em “Atualizar lista”.\n\n" +
                "Se ela não aparecer, use “A impressora que eu quero não está na lista”.", "Atualizar lista");
        CarregarImpressoras();
    }

    /// <summary>Conecta numa impressora compartilhada por outro computador (\\COMPUTADOR\IMPRESSORA).</summary>
    private async void AoConectarCompartilhada(object sender, RoutedEventArgs e)
    {
        var caixa = new Wpf.Ui.Controls.TextBox { PlaceholderText = @"\\RECEPCAO\HP-LaserJet", Margin = new Thickness(0, 10, 0, 0) };
        var conteudo = new StackPanel();
        conteudo.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, MaxWidth = 420,
            Text = "Primeiro tente o botão de impressora com + (o Windows procura sozinho as impressoras da rede).\n\n" +
                   "Se a impressora estiver compartilhada em outro computador, digite \\\\ + o nome do computador + \\ + o nome da impressora:",
        });
        conteudo.Children.Add(caixa);
        var msg = new Wpf.Ui.Controls.MessageBox
        {
            Owner = Window.GetWindow(this), Title = "Conectar impressora da rede", Content = conteudo,
            PrimaryButtonText = "Conectar", CloseButtonText = "Cancelar",
            PrimaryButtonAppearance = Wpf.Ui.Controls.ControlAppearance.Primary,
        };
        caixa.Loaded += (_, _) => caixa.Focus();
        if (await msg.ShowDialogAsync() != Wpf.Ui.Controls.MessageBoxResult.Primary) return;
        var caminho = caixa.Text.Trim();
        if (!caminho.StartsWith(@"\\") || caminho.Trim('\\').IndexOf('\\') < 1)
        {
            Dialogos?.Notificar(@"Use o formato \\COMPUTADOR\IMPRESSORA.", false);
            return;
        }
        try
        {
            await Task.Run(() => ImpressaoEtiquetas.ConectarCompartilhada(caminho));
            _cfg.Impressora = caminho;
            CarregarImpressoras();
            if (ListaImpressoras.Items.Cast<string>().Any(n => n.Equals(caminho, StringComparison.OrdinalIgnoreCase)))
            {
                ListaImpressoras.SelectedItem = ListaImpressoras.Items.Cast<string>().First(n => n.Equals(caminho, StringComparison.OrdinalIgnoreCase));
                Dialogos?.Notificar("Impressora conectada.");
            }
            else Dialogos?.Notificar("O Windows não conseguiu conectar. Confira o nome do computador e da impressora.", false);
        }
        catch (Exception ex)
        {
            if (Dialogos is { } d) await d.ErroAsync("Conectar impressora", ex.Message);
        }
    }

    private void AoEscolherImpressora(object sender, SelectionChangedEventArgs e)
    {
        if (_carregando || ImpressoraAtual is null) return;
        _cfg.Impressora = ImpressoraAtual;
        Salvar();
        _carregando = true;
        CarregarAjuste();
        _carregando = false;
        AtualizarPrevia();
    }

    private void CarregarAjuste()
    {
        var a = _cfg.Ajuste(ImpressoraAtual);
        AjusteDireita.Value = a.DireitaMm;
        AjusteAbaixo.Value = a.AbaixoMm;
    }

    private void AoMudarPosicao(object sender, RoutedEventArgs e)
    {
        if (_carregando) return;
        _cfg.InicioMm = Math.Clamp((InicioCm.Value ?? 0) * 10, 0, 250);
        if (ImpressoraAtual is { } nome)
            _cfg.Ajustes[nome] = new AjusteImpressora { DireitaMm = AjusteDireita.Value ?? 0, AbaixoMm = AjusteAbaixo.Value ?? 0 };
        Salvar();
        AtualizarPrevia();
    }

    // ================= Imprimir / Word =================

    private void AoImprimir(object sender, RoutedEventArgs e) => Imprimir(perguntar: false);
    private void AoImprimirComOpcoes(object sender, RoutedEventArgs e) => Imprimir(perguntar: true);

    private async void Imprimir(bool perguntar)
    {
        var etiquetas = Etiquetas();
        if (etiquetas.Count == 0)
        {
            // Nada na folha: imprime só a etiqueta que está no editor
            var atual = LerEditor();
            if (atual.Count == 0) { Dialogos?.Notificar("Não há etiqueta para imprimir.", false); return; }
            etiquetas = [atual];
        }
        if (!perguntar && ImpressoraAtual is null)
        {
            Dialogos?.Notificar("Escolha a impressora (ou clique no botão de impressora com + para adicionar uma da rede).", false);
            return;
        }
        try
        {
            BotaoImprimir.IsEnabled = false;
            var doc = ImpressaoEtiquetas.MontarDocumento(etiquetas, _cfg.InicioMm, _cfg.Ajuste(ImpressoraAtual));
            var usada = ImpressaoEtiquetas.Imprimir(doc, ImpressoraAtual, perguntar);
            if (usada is null) return;
            Dialogos?.Notificar($"Enviado para {usada}.");
            if (_folha.Count > 0 && Dialogos is { } d &&
                await d.ConfirmarAsync("Impressão enviada", "Saiu tudo certo? Se sim, a folha é limpa para os próximos comunicados.\n\n" +
                    "Se a etiqueta saiu fora do lugar, use “Posição na folha” para ajustar esta impressora.", "Limpar a folha"))
            {
                TerminarEdicao();
                _folha.Clear();
                AtualizarFolha();
            }
        }
        catch (Exception ex)
        {
            if (Dialogos is { } d) await d.ErroAsync("Não foi possível imprimir", ex.Message);
        }
        finally { BotaoImprimir.IsEnabled = true; }
    }

    private async void AoSalvarWord(object sender, RoutedEventArgs e)
    {
        var etiquetas = Etiquetas();
        if (etiquetas.Count == 0 && LerEditor() is { Count: > 0 } atual) etiquetas = [atual];
        if (etiquetas.Count == 0) return;
        var dlg = new SaveFileDialog
        {
            Title = "Salvar comunicados no Word",
            Filter = "Documento do Word (*.docx)|*.docx",
            FileName = $"comunicados_{DateTime.Today:yyyy-MM-dd}.docx",
            DefaultExt = ".docx",
            AddExtension = true,
        };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            DocxEtiquetas.Exportar(dlg.FileName, etiquetas, _cfg.InicioMm);
            Dialogos?.Notificar("Arquivo do Word salvo.");
        }
        catch (Exception ex)
        {
            if (Dialogos is { } d) await d.ErroAsync("Não foi possível salvar", ex.Message);
        }
    }

    private void Salvar()
    {
        if (_carregando) return;
        try { _servico.Salvar(_cfg); }
        catch (Exception) { /* sem permissão de gravação: segue sem guardar */ }
    }

    /// <summary>Usado nas capturas de tela do CI.</summary>
    internal void Demonstrar()
    {
        ListaModelos.SelectedItem = _modelos.First(m => m.Nome == "Casamento");
        string[] valores = ["26/09/2026", "JOÃO EXEMPLO DA SILVA", "MARIA EXEMPLO DE SOUZA", "MARIA EXEMPLO DE SOUZA DA SILVA", "31 B-AUX", "97", "11653", "Divinópolis, MG", "28/09/2026"];
        for (var i = 0; i < Math.Min(valores.Length, _campos.Count - 1); i++) _campos[i].Valor = valores[i];
        AoAdicionarNaFolha(this, new RoutedEventArgs());
        ListaModelos.SelectedItem = _modelos.First(m => m.Nome.StartsWith("Óbito – foi"));
        string[] obito = ["10/11/2026", "JOSÉ EXEMPLO ANDRADE", "10/11/2026", "235 C", "211", "84722", ""];
        for (var i = 0; i < Math.Min(obito.Length, _campos.Count - 1); i++) _campos[i].Valor = obito[i];
    }
}

/// <summary>Campo do formulário ligado à tela.</summary>
public sealed class CampoEtiqueta(CampoComunicado campo, string valor) : ObservableObject
{
    private string _valor = valor;

    public CampoComunicado Campo { get; } = campo;
    public string Rotulo => Campo.Obrigatorio ? Campo.Nome : Campo.Nome + " (opcional)";
    public string Dica => Campo.Dica;
    public IReadOnlyList<string> Opcoes => Campo.Opcoes;

    public string Valor
    {
        get => _valor;
        set { if (Set(ref _valor, value ?? "")) Alterado?.Invoke(this, EventArgs.Empty); }
    }

    public event EventHandler? Alterado;
}

/// <summary>Etiqueta já colocada na folha.</summary>
public sealed class ItemFolha(string marcacao)
{
    public string Marcacao { get; } = marcacao;
    public string Resumo { get; } = Core.Etiquetas.Marcacao.TextoSimples(Core.Etiquetas.Marcacao.Ler(marcacao));
}

/// <summary>Escolhe o jeito de mostrar cada campo (texto, lista ou texto longo).</summary>
public sealed class SeletorCampo : DataTemplateSelector
{
    public DataTemplate? Texto { get; set; }
    public DataTemplate? Opcoes { get; set; }
    public DataTemplate? Longo { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container) => item switch
    {
        CampoEtiqueta { Campo.Tipo: TipoCampo.TextoLongo } => Longo,
        CampoEtiqueta { Opcoes.Count: > 0 } => Opcoes,
        _ => Texto,
    };
}
