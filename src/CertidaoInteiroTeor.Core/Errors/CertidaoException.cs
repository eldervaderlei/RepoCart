namespace CertidaoInteiroTeor.Core.Errors;

public enum CertidaoErrorKind
{
    ImagemInvalida,
    NenhumTextoEncontrado,
    OcrIndisponivel,
    Cancelado,
    SemChave,
    ChaveInvalida,
    LimiteDeUso,
    ServicoIndisponivel,
    SemInternet,
    Recusa,
    ModeloInvalido,
    RespostaInvalida,
}

/// <summary>Erro com mensagem pronta para mostrar ao escrevente. Nunca carrega conteúdo das certidões.</summary>
public sealed class CertidaoException(CertidaoErrorKind kind, string mensagem, Exception? inner = null)
    : Exception(mensagem, inner)
{
    public CertidaoErrorKind Kind { get; } = kind;
}
