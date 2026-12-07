using System.Windows;
using Wpf.Ui.Controls;

namespace CertidaoInteiroTeor.App.Views;

/// <summary>Cria ou altera um modelo de comunicado (fica salvo só neste computador).</summary>
public partial class EditarModeloWindow : FluentWindow
{
    public EditarModeloWindow(string nome, string texto, bool proprio, bool padrao)
    {
        InitializeComponent();
        CaixaNome.Text = nome;
        CaixaTexto.Text = texto;
        // Modelo próprio: pode excluir. Se era uma alteração de um modelo do cartório, "excluir" volta ao original.
        BotaoExcluir.Visibility = proprio ? Visibility.Visible : Visibility.Collapsed;
        BotaoExcluir.Content = padrao ? "Voltar ao modelo original" : "Excluir modelo";
        Loaded += (_, _) => (nome.Length == 0 ? (UIElement)CaixaNome : CaixaTexto).Focus();
    }

    public string Nome => CaixaNome.Text.Trim();
    public string Texto => CaixaTexto.Text.Trim();
    public bool Excluir { get; private set; }

    private void AoSalvar(object sender, RoutedEventArgs e)
    {
        if (Nome.Length == 0) { CaixaNome.Focus(); return; }
        if (Texto.Length == 0) { CaixaTexto.Focus(); return; }
        DialogResult = true;
    }

    private void AoExcluir(object sender, RoutedEventArgs e)
    {
        Excluir = true;
        DialogResult = true;
    }
}
