using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CertidaoInteiroTeor.App.ViewModels;
using CertidaoInteiroTeor.App.Views;
using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.App;

/// <summary>
/// "--screenshot pasta": abre o programa com a página de demonstração (fictícia), lê o texto e
/// salva imagens das telas. Serve para revisar o visual no CI do GitHub.
/// </summary>
internal static class Capturas
{
    public static async Task GerarAsync(MainWindow janela, ConfigService config, string pasta)
    {
        var codigo = 0;
        try
        {
            Directory.CreateDirectory(pasta);
            janela.WindowState = WindowState.Normal;
            janela.Width = 1366;
            janela.Height = 768;
            janela.Left = 0;
            janela.Top = 0;
            janela.Topmost = true;
            await Esperar(2500);
            // A Conferência de Mandados é Windows Forms: só aparece numa cópia da tela de verdade.
            SalvarTela(janela, Path.Combine(pasta, "00-conferencia.png"));

            // Etiquetas: formulário, etiqueta, prévia da folha e a folha como sai na impressora
            janela.Abas.SelectedItem = janela.AbaEtiquetas;
            await Esperar(1000);
            janela.Etiquetas.Demonstrar();
            await Esperar(1200);
            Salvar(janela, Path.Combine(pasta, "00b-etiquetas.png"));
            SalvarFolhaEtiquetas(Path.Combine(pasta, "00c-folha-etiquetas.png"));

            // Etiqueta a partir de PDF: lê as amostras do repositório (fictícias) e registra o que foi preenchido
            var amostras = Path.GetFullPath(Path.Combine("tests", "ConferenciaMandado", "amostras"));
            if (Directory.Exists(amostras))
            {
                var relatorio = new System.Text.StringBuilder();
                var modelos = Core.Etiquetas.ModeloComunicado.Padrao;
                foreach (var arquivoPdf in Directory.GetFiles(amostras, "*.pdf").OrderBy(f => f))
                {
                    try
                    {
                        foreach (var sug in await Etiquetas.LeitorDocumento.SugerirTodasAsync(arquivoPdf, modelos))
                        {
                            var modelo = modelos.First(m => m.Nome == sug.Modelo);
                            relatorio.AppendLine($"== {Path.GetFileName(arquivoPdf)} → {sug.Modelo}")
                                     .AppendLine(Core.Etiquetas.Marcacao.Escrever(modelo.Montar(sug.Campos)))
                                     .AppendLine(sug.Observacao)
                                     .AppendLine("Faltando: " + string.Join(", ", sug.Faltando(modelo))).AppendLine();
                        }
                    }
                    catch (Exception ex) { relatorio.AppendLine($"== {Path.GetFileName(arquivoPdf)}: ERRO {ex.Message}").AppendLine(); }
                }
                File.WriteAllText(Path.Combine(pasta, "00d-etiquetas-de-pdf.txt"), relatorio.ToString());
                var digital = Path.Combine(amostras, "mandado-digital.pdf");
                if (File.Exists(digital))
                {
                    await janela.Etiquetas.LerDocumentoAsync(digital);
                    await Esperar(1200);
                    Salvar(janela, Path.Combine(pasta, "00d-etiqueta-de-pdf.png"));
                }
                // Lote da CRC Nacional: várias comunicações num PDF, uma etiqueta para cada
                var lote = Path.Combine(amostras, "crc-lote-comunicacoes.pdf");
                if (File.Exists(lote))
                {
                    await janela.Etiquetas.LerDocumentoAsync(lote);
                    await Esperar(1200);
                    Salvar(janela, Path.Combine(pasta, "00e-etiquetas-lote-crc.png"));
                }
            }

            janela.Abas.SelectedItem = janela.AbaInteiroTeor; // as próximas capturas são da Certidão
            await Esperar(1500);
            Salvar(janela, Path.Combine(pasta, "01-inicio.png"));

            // Relatório do segundo leitor offline (OCR do Windows) nesta máquina do CI.
            var demo = new ImagePreprocessor().Preparar(Recursos.PaginaDemo(), "pagina_demo.jpg", 3200);
            var lidoWindows = await Task.Run(() => Services.LeitorWindows.Ler(demo, [], 45, CancellationToken.None));
            File.WriteAllText(Path.Combine(pasta, "leitor-windows.txt"),
                $"Disponível: {Services.LeitorWindows.Disponivel} ({Services.LeitorWindows.Idioma})\n" +
                (lidoWindows is null ? "(sem leitura)" : $"Livro={lidoWindows.Livro} Folha={lidoWindows.Folha} Termo={lidoWindows.Termo}\nNota={PontuacaoLeitura.Calcular(lidoWindows):0.0}\n{lidoWindows.Corpo}"));

            var vm = janela.ViewModel;
            vm.AdicionarImagem(new ImagePreprocessor().Preparar(Recursos.PaginaDemo(), "pagina_demo.jpg", 3200));
            await Esperar(1200);
            Salvar(janela, Path.Combine(pasta, "02-foto.png"));

            var img = vm.PaginaSelecionada!.Imagem;
            vm.SelecionandoArea = true;
            vm.PaginaSelecionada.Areas.Add(new AreaSelecionada(new Retangulo(img.Largura * 11 / 100, img.Altura * 15 / 100, img.Largura * 70 / 100, img.Altura * 52 / 100)));
            await Esperar(800);
            Salvar(janela, Path.Combine(pasta, "03-area.png"));
            vm.PaginaSelecionada.Areas.Clear();
            vm.SelecionandoArea = false;

            await vm.LerAsync();
            await Esperar(1500);
            Salvar(janela, Path.Combine(pasta, "04-texto.png"));
            File.WriteAllText(Path.Combine(pasta, "04-texto.txt"), vm.Texto);

            var dados = new DadosCertidaoWindow(new DadosCertidao(TipoCertidao.Casamento,
                [new PessoaCertidao("João Exemplo da Silva", "12345678909")],
                "123456 01 55 2011 2 00152 087 0045678 07", DateTime.Today, vm.Texto)) { Owner = janela };
            dados.Show();
            await Esperar(1200);
            Salvar(dados, Path.Combine(pasta, "05-dados-certidao.png"));
            dados.Close();
            DocxExporter.Exportar(Path.Combine(pasta, "certidao_demo.docx"), new DadosCertidao(TipoCertidao.Casamento,
                [new PessoaCertidao("João Exemplo da Silva", "12345678909"), new PessoaCertidao("Maria Exemplo", "")],
                "123456 01 55 2011 2 00152 087 0045678 07", DateTime.Today, vm.Texto));

            var cfg = new SettingsWindow(config) { Owner = janela };
            cfg.Show();
            await Esperar(1200);
            Salvar(cfg, Path.Combine(pasta, "06-configuracoes.png"));
            cfg.MotorGemini.IsChecked = true;
            await Esperar(800);
            Salvar(cfg, Path.Combine(pasta, "07-configuracoes-gemini.png"));
            cfg.MotorChatGpt.IsChecked = true;
            await Esperar(800);
            Salvar(cfg, Path.Combine(pasta, "08-configuracoes-chatgpt.png"));
            cfg.MotorClaude.IsChecked = true;
            await Esperar(800);
            Salvar(cfg, Path.Combine(pasta, "08b-configuracoes-claude.png"));
            cfg.MotorLocal.IsChecked = true;
            cfg.ResultadoAtualizacao.BringIntoView();
            await Esperar(800);
            Salvar(cfg, Path.Combine(pasta, "08c-configuracoes-atualizacoes.png"));
            cfg.Close();

            // Botão de atualização no alto da janela (versão fictícia, só para ver o visual)
            janela.MostrarAtualizacao(new CertidaoInteiroTeor.Core.Services.VersaoPublicada(new Version(9, 9, 9), "v9.9.9", "", "", 0, ""));
            await Esperar(600);
            Salvar(janela, Path.Combine(pasta, "08d-botao-atualizar.png"));
            janela.MostrarAtualizacao(null);

            // PDF na Certidão de Inteiro Teor: janela de escolha das páginas/folhas (amostra fictícia do repositório)
            var pdf = Path.GetFullPath(Path.Combine("tests", "ConferenciaMandado", "amostras", "mandado-escaneado.pdf"));
            if (File.Exists(pdf))
            {
                using var doc = await Services.DocumentoPdf.AbrirAsync(pdf);
                var escolha = new EscolherPaginasPdfWindow(doc) { Owner = janela };
                escolha.Show();
                escolha.PrimeiraFolha.Text = "150";
                escolha.FolhaProcurada.Text = "151";
                escolha.IrParaFolha();
                await Esperar(2500);
                Salvar(escolha, Path.Combine(pasta, "09-escolher-paginas-pdf.png"));
                escolha.Close();
            }
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(pasta, "erro.txt"), ex.ToString());
            codigo = 1;
        }
        Application.Current.Shutdown(codigo);
    }

    private static void SalvarFolhaEtiquetas(string arquivo)
    {
        var etiquetas = new[]
        {
            "Em 26/09/2026, **JOÃO EXEMPLO DA SILVA** casou-se com: **MARIA EXEMPLO DE SOUZA**, sem alteração nos nomes, conforme L: 31 B-AUX F: 97 T: 11653 do Cartório de Divinópolis, MG, registrado aos 28/09/2026. **05/10/2026**",
            "Aos 10/11/2026, foi registrado o óbito de **JOSÉ EXEMPLO ANDRADE**, ocorrido em 10/11/2026 conforme: **L: 235 C F: 211 T: 84722** deste cartório. **11/11/2026**",
            "Em 28/02/2025, nos termos do provimento nº 63/2017 do CNJ, averbo o CPF nº 123 456 789-09, à margem do termo do nascimento. C-1754/25",
        }.Select(m => Core.Etiquetas.Marcacao.Ler(m)).ToList();
        var pagina = Etiquetas.ImpressaoEtiquetas.MontarPaginas(etiquetas, 0, new Core.Etiquetas.AjusteImpressora(), guia: false)[0];
        var tamanho = new Size(Etiquetas.ImpressaoEtiquetas.PaginaLargura, Etiquetas.ImpressaoEtiquetas.PaginaAltura);
        pagina.Measure(tamanho);
        pagina.Arrange(new Rect(tamanho));
        pagina.UpdateLayout();
        var rtb = new RenderTargetBitmap((int)(tamanho.Width * 2), (int)(tamanho.Height * 2), 192, 192, PixelFormats.Pbgra32);
        rtb.Render(pagina);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(rtb));
        using var f = File.Create(arquivo);
        png.Save(f);
        Core.Etiquetas.DocxEtiquetas.Exportar(Path.ChangeExtension(arquivo, ".docx"), etiquetas);
    }

    private static async Task Esperar(int ms)
    {
        await Task.Delay(ms);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void SalvarTela(Window janela, string arquivo)
    {
        janela.Activate();
        var dpi = VisualTreeHelper.GetDpi(janela);
        int x = (int)(janela.Left * dpi.DpiScaleX), y = (int)(janela.Top * dpi.DpiScaleY);
        int w = (int)(janela.ActualWidth * dpi.DpiScaleX), h = (int)(janela.ActualHeight * dpi.DpiScaleY);
        using var bmp = new System.Drawing.Bitmap(w, h);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
            g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(w, h));
        bmp.Save(arquivo, System.Drawing.Imaging.ImageFormat.Png);
    }

    private static void Salvar(Window janela, string arquivo)
    {
        var elemento = (FrameworkElement)janela.Content;
        var largura = (int)Math.Ceiling(elemento.ActualWidth);
        var altura = (int)Math.Ceiling(elemento.ActualHeight);
        var dpi = VisualTreeHelper.GetDpi(janela);

        var rtb = new RenderTargetBitmap((int)(largura * dpi.DpiScaleX), (int)(altura * dpi.DpiScaleY),
            96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        var fundo = new DrawingVisual();
        using (var dc = fundo.RenderOpen())
        {
            dc.DrawRectangle(janela.Background ?? Brushes.White, null, new Rect(0, 0, largura, altura));
            dc.DrawRectangle(new VisualBrush(elemento), null, new Rect(0, 0, largura, altura));
        }
        rtb.Render(fundo);

        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(rtb));
        using var f = File.Create(arquivo);
        png.Save(f);
    }
}
