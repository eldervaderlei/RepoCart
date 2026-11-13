using System.Drawing;
using System.Windows.Forms;

namespace ConferenciaMandado
{
    // Permite exibir a Conferência de Mandados dentro de outra janela (aba do Cartório Suite),
    // em vez de abrir como programa separado.
    public static class PainelEmbutido
    {
        public static Control Criar(out JanelaPrincipal janela)
        {
            janela = new JanelaPrincipal(new string[0])
            {
                TopLevel = false,
                FormBorderStyle = FormBorderStyle.None,
                MinimumSize = Size.Empty,
                Dock = DockStyle.Fill,
            };
            var painel = new Panel { Dock = DockStyle.Fill, BackColor = janela.BackColor };
            painel.Controls.Add(janela);
            janela.Show();
            return painel;
        }
    }
}
