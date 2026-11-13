namespace CertidaoInteiroTeor.Core.Models;

/// <summary>
/// Preferências salvas em %APPDATA%\CertidaoInteiroTeor\config.json.
/// Não contém nenhum dado das certidões.
/// </summary>
public enum MotorLeitura
{
    /// <summary>OCR neste computador (PaddleOCR + Tesseract): gratuito, offline.</summary>
    Local,
    /// <summary>ChatGPT (API da OpenAI, online): precisa de chave com créditos; as fotos são enviadas à OpenAI.</summary>
    ChatGpt,
    /// <summary>Google Gemini (online): chave gratuita; as fotos são enviadas ao Google.</summary>
    Gemini,
}

public sealed class AppConfig
{
    public const string ModeloChatGptPadrao = "gpt-4.1-mini";
    public const string ModeloGeminiPadrao = "gemini-flash-latest"; // apelido do Google para o Flash mais recente

    /// <summary>Quem lê as fotos.</summary>
    public MotorLeitura MotorLeitura { get; set; } = MotorLeitura.Local;

    /// <summary>Modelo do ChatGPT na API da OpenAI (ex.: gpt-4.1-mini, gpt-4.1).</summary>
    public string ModeloChatGpt { get; set; } = ModeloChatGptPadrao;

    /// <summary>Modelo do Google Gemini (ex.: gemini-flash-latest). Se deixar de existir, o app escolhe outro sozinho.</summary>
    public string ModeloGemini { get; set; } = ModeloGeminiPadrao;

    public const string TextoAberturaPadrao =
        "CERTIFICO, revendo os arquivos deste Serviço Registral a meu cargo, que, sob a matrícula acima, consta o registro do teor seguinte:";

    public const string TextoFechamentoPadrao =
        "Era o que continha o referido termo, o qual fielmente transcrevo, do que dou fé. O requerimento solicitando a certidão fica arquivado neste Serviço Registral.//";

    public string TextoAbertura { get; set; } = TextoAberturaPadrao;
    public string TextoFechamento { get; set; } = TextoFechamentoPadrao;

    /// <summary>Palavras com confiança abaixo deste valor (0–100) viram [ilegível].</summary>
    public int ConfiancaMinima { get; set; } = 45;

    /// <summary>Checkbox "Remover barras" vem marcado ao abrir o programa?</summary>
    public bool RemoverBarrasPorPadrao { get; set; } = true;

    /// <summary>Lado maior (px) com que as fotos são mantidas em memória e lidas pelo OCR.</summary>
    public int LadoMaximoImagem { get; set; } = 3200;
}
