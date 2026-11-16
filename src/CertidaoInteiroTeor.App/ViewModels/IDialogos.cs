namespace CertidaoInteiroTeor.App.ViewModels;

/// <summary>Interações com o usuário que dependem da janela (implementadas na MainWindow).</summary>
public interface IDialogos
{
    Task<bool> ConfirmarAsync(string titulo, string mensagem, string botaoSim = "Continuar");
    Task ErroAsync(string titulo, string mensagem);
    void Notificar(string mensagem, bool sucesso = true);
    IReadOnlyList<string> EscolherFotos();
    /// <summary>Mostra as páginas do PDF para escolher quais usar; null = cancelado.</summary>
    Views.EscolhaPaginasPdf? EscolherPaginasPdf(Services.DocumentoPdf pdf);
    string? EscolherDestinoDocx(string nomeSugerido);
    Core.Services.DadosCertidao? PedirDadosCertidao(Core.Services.DadosCertidao sugestao);
    bool AbrirConfiguracoes();
    void CopiarParaAreaDeTransferencia(string texto);
}
