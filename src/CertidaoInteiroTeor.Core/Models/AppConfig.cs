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
    /// <summary>Claude (API da Anthropic, online): precisa de chave com créditos; as fotos são enviadas à Anthropic.</summary>
    Claude,
}

public sealed class AppConfig
{
    public const string ModeloChatGptPadrao = "gpt-4.1-mini";
    public const string ModeloGeminiPadrao = "gemini-flash-latest"; // apelido do Google para o Flash mais recente
    public const string ModeloClaudePadrao = "claude-opus-5-5";

    /// <summary>Quem lê as fotos.</summary>
    public MotorLeitura MotorLeitura { get; set; } = MotorLeitura.Local;

    /// <summary>Modelo do ChatGPT na API da OpenAI (ex.: gpt-4.1-mini, gpt-4.1).</summary>
    public string ModeloChatGpt { get; set; } = ModeloChatGptPadrao;

    /// <summary>Modelo do Google Gemini (ex.: gemini-flash-latest). Se deixar de existir, o app escolhe outro sozinho.</summary>
    public string ModeloGemini { get; set; } = ModeloGeminiPadrao;

    /// <summary>Modelo do Claude na API da Anthropic (ex.: claude-opus-5-5). Se deixar de existir, o app escolhe outro sozinho.</summary>
    public string ModeloClaude { get; set; } = ModeloClaudePadrao;

    public const string TextoAberturaPadrao =
        "CERTIFICO, revendo os arquivos deste Serviço Registral a meu cargo, que, sob a matrícula acima, consta o registro do teor seguinte:";

    public const string TextoFechamentoPadrao =
        "Era o que continha o referido termo, o qual fielmente transcrevo, do que dou fé. O requerimento solicitando a certidão fica arquivado neste Serviço Registral.//";

    public string TextoAbertura { get; set; } = TextoAberturaPadrao;
    public string TextoFechamento { get; set; } = TextoFechamentoPadrao;

    /// <summary>Palavras com confiança abaixo deste valor (0–100) viram [ilegível].</summary>
    public int ConfiancaMinima { get; set; } = 45;

    /// <summary>
    /// Ao abrir a foto, recorta a página e corrige luz, contraste e inclinação. Na leitura, a foto
    /// original também é lida e fica o melhor resultado.
    /// </summary>
    public bool MelhorarFotoAutomaticamente { get; set; } = true;

    /// <summary>Checkbox "Remover barras" vem marcado ao abrir o programa?</summary>
    public bool RemoverBarrasPorPadrao { get; set; } = true;

    /// <summary>Ao abrir, procura versão nova do programa em Releases do GitHub.</summary>
    public bool ProcurarAtualizacoes { get; set; } = true;

    public const int LadoMaximoImagemPadrao = 6000;

    /// <summary>
    /// Lado maior (px) com que as fotos são mantidas em memória e lidas. 6000 px preserva a
    /// resolução original das câmeras de celular (normalmente 4000–4600 px); fotos menores não são ampliadas.
    /// </summary>
    public int LadoMaximoImagem { get; set; } = LadoMaximoImagemPadrao;
}
