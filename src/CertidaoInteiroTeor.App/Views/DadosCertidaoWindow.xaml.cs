using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CertidaoInteiroTeor.Core.Services;
using Wpf.Ui.Controls;

namespace CertidaoInteiroTeor.App.Views;

/// <summary>Pede os dados do cabeçalho da certidão (tipo, nome/CPF, matrícula, data) antes de exportar.</summary>
public partial class DadosCertidaoWindow : FluentWindow
{
    public DadosCertidao? Resultado { get; private set; }
    private readonly string _descricao;

    public DadosCertidaoWindow(DadosCertidao sugestao)
    {
        InitializeComponent();
        _descricao = sugestao.Descricao;
        Tipo.SelectedIndex = (int)sugestao.Tipo;
        Matricula.Text = sugestao.Matricula;
        if (sugestao.Pessoas.Count > 0) { Nome1.Text = sugestao.Pessoas[0].Nome; Cpf1.Text = sugestao.Pessoas[0].Cpf; }
        if (sugestao.Pessoas.Count > 1) { Nome2.Text = sugestao.Pessoas[1].Nome; Cpf2.Text = sugestao.Pessoas[1].Cpf; }
        Data.SelectedDate = sugestao.Data;
        AtualizarTipo();
        AtualizarMatricula();
        Loaded += (_, _) => Nome1.Focus();
    }

    private TipoCertidao TipoSelecionado => (TipoCertidao)Math.Max(0, Tipo.SelectedIndex);

    private void AoMudarTipo(object sender, SelectionChangedEventArgs e) => AtualizarTipo();

    private void AtualizarTipo()
    {
        if (Pessoa2 is null) return;
        var casamento = TipoSelecionado == TipoCertidao.Casamento;
        Pessoa2.Visibility = casamento ? Visibility.Visible : Visibility.Collapsed;
        RotuloPessoa1.Text = casamento ? "Nome do(a) primeiro(a) cônjuge" : TipoSelecionado == TipoCertidao.Obito ? "Nome do(a) falecido(a)" : "Nome do registrado";
    }

    private void AoMudarMatricula(object sender, TextChangedEventArgs e) => AtualizarMatricula();

    /// <summary>Confere os dígitos verificadores enquanto o escrevente digita.</summary>
    private void AtualizarMatricula()
    {
        if (SituacaoMatricula is null) return;
        var digitos = Core.Services.Matricula.SoDigitos(Matricula.Text);
        var m = Core.Services.Matricula.Ler(digitos);
        if (digitos.Length == 0)
        {
            SituacaoMatricula.Text = "Informe a matrícula (32 dígitos).";
            IconeMatricula.Symbol = SymbolRegular.Info24;
            SituacaoMatricula.Foreground = IconeMatricula.Foreground = Brushes.Gray;
        }
        else if (m is not null)
        {
            SituacaoMatricula.Text = $"Matrícula conferida — Livro {m.Livro}-{m.LetraLivro}, Folha {m.Folha}, Termo {m.Termo}";
            IconeMatricula.Symbol = SymbolRegular.CheckmarkCircle24;
            SituacaoMatricula.Foreground = IconeMatricula.Foreground = new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32));
        }
        else
        {
            SituacaoMatricula.Text = digitos.Length == 32 ? "Dígitos verificadores não conferem: confira a matrícula." : $"{digitos.Length} de 32 dígitos.";
            IconeMatricula.Symbol = SymbolRegular.Warning24;
            SituacaoMatricula.Foreground = IconeMatricula.Foreground = new SolidColorBrush(Color.FromRgb(0xB2, 0x6A, 0x00));
        }
    }

    private void AoCancelar(object sender, RoutedEventArgs e) => DialogResult = false;

    private void AoSalvar(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Nome1.Text))
        {
            System.Windows.MessageBox.Show(this, "Informe o nome.", Title, System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            Nome1.Focus();
            return;
        }

        var m = Core.Services.Matricula.Ler(Matricula.Text);
        if (m is null && System.Windows.MessageBox.Show(this,
                "A matrícula não confere pelos dígitos verificadores. Salvar mesmo assim?", Title,
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes)
            return;

        var pessoas = new List<PessoaCertidao> { new(Nome1.Text, Cpf1.Text) };
        if (TipoSelecionado == TipoCertidao.Casamento && !string.IsNullOrWhiteSpace(Nome2.Text))
            pessoas.Add(new PessoaCertidao(Nome2.Text, Cpf2.Text));

        Resultado = new DadosCertidao(TipoSelecionado, pessoas, m?.Formatada ?? Matricula.Text.Trim(),
            Data.SelectedDate ?? DateTime.Today, _descricao);
        DialogResult = true;
    }
}
