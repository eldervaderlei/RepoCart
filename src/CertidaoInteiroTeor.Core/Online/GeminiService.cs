using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CertidaoInteiroTeor.Core.Errors;
using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.Core.Online;

/// <summary>
/// Leitura pelo Google Gemini (API REST "generateContent"). As regras do cartório vão no prompt e a
/// resposta volta estruturada (JSON). Nada é gravado em disco nem em log.
/// </summary>
public sealed class GeminiService(HttpClient? httpClient = null)
{
    public const string Endereco = "https://generativelanguage.googleapis.com/v1beta/";
    private static readonly HttpClient Compartilhado = new() { Timeout = TimeSpan.FromMinutes(4) };
    private readonly HttpClient _http = httpClient ?? Compartilhado;

    /// <summary>
    /// Lê as fotos. Se o modelo configurado não existir mais, escolhe sozinho o melhor modelo
    /// disponível para a chave, avisa por <paramref name="aoTrocarModelo"/> e lê de novo.
    /// </summary>
    public async Task<TermoLido> LerAsync(string chave, string modelo, IReadOnlyList<ImagemOnline> imagens,
        CancellationToken ct = default, Action<string>? aoTrocarModelo = null, IProgress<string>? progresso = null)
    {
        CertidaoException sobrecarga;
        try
        {
            return await LerComModeloAsync(chave, modelo, imagens, ct, progresso);
        }
        catch (CertidaoException ex) when (ex.Kind == CertidaoErrorKind.ModeloInvalido)
        {
            return await TrocarModeloELerAsync(chave, modelo, imagens, ct, aoTrocarModelo, progresso, ex);
        }
        catch (CertidaoException ex) when (ex.Kind == CertidaoErrorKind.ServicoIndisponivel)
        {
            sobrecarga = ex;
        }

        // Modelo sobrecarregado mesmo após as novas tentativas: tenta outros modelos (só nesta leitura).
        IReadOnlyList<string> disponiveis = [];
        try { disponiveis = await TestarChaveAsync(chave, ct); }
        catch (CertidaoException) { }
        foreach (var alternativo in EscolhaDeModelo.AlternativasGemini(disponiveis, modelo).Take(2))
        {
            progresso?.Report($"Modelo ocupado. Tentando com {alternativo}…");
            try { return await LerComModeloAsync(chave, alternativo, imagens, ct, progresso); }
            catch (CertidaoException ex2) when (ex2.Kind is CertidaoErrorKind.ServicoIndisponivel or CertidaoErrorKind.ModeloInvalido or CertidaoErrorKind.LimiteDeUso) { }
        }
        throw sobrecarga;
    }

    private async Task<TermoLido> TrocarModeloELerAsync(string chave, string modelo, IReadOnlyList<ImagemOnline> imagens,
        CancellationToken ct, Action<string>? aoTrocarModelo, IProgress<string>? progresso, CertidaoException original)
    {
        var disponiveis = await TestarChaveAsync(chave, ct);
        var novo = EscolhaDeModelo.MelhorGemini(disponiveis);
        if (novo is null || novo == modelo?.Trim())
            throw new CertidaoException(CertidaoErrorKind.ModeloInvalido,
                "Nenhum modelo do Gemini disponível para esta chave. Confira a chave em Configurações → Testar.", original);
        aoTrocarModelo?.Invoke(novo);
        return await LerComModeloAsync(chave, novo, imagens, ct, progresso);
    }

    private async Task<TermoLido> LerComModeloAsync(string chave, string modelo, IReadOnlyList<ImagemOnline> imagens, CancellationToken ct, IProgress<string>? progresso = null)
    {
        if (string.IsNullOrWhiteSpace(chave))
            throw new CertidaoException(CertidaoErrorKind.SemChave, "Informe a chave do Google Gemini em Configurações.");
        if (imagens.Count == 0)
            throw new CertidaoException(CertidaoErrorKind.ImagemInvalida, "Nenhuma imagem para ler.");
        modelo = string.IsNullOrWhiteSpace(modelo) ? AppConfig.ModeloGeminiPadrao : modelo.Trim();

        var partes = new JsonArray();
        foreach (var img in imagens)
        {
            if (!string.IsNullOrWhiteSpace(img.Legenda)) partes.Add(new JsonObject { ["text"] = img.Legenda });
            partes.Add(new JsonObject
            {
                ["inlineData"] = new JsonObject { ["mimeType"] = "image/jpeg", ["data"] = Convert.ToBase64String(img.Jpeg) },
            });
        }
        partes.Add(new JsonObject { ["text"] = PromptTranscricao.Pedido(imagens.Count) });

        var corpo = new JsonObject
        {
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = PromptTranscricao.Sistema }) },
            ["contents"] = new JsonArray(new JsonObject { ["role"] = "user", ["parts"] = partes }),
            ["generationConfig"] = new JsonObject
            {
                ["temperature"] = 0,
                ["responseMimeType"] = "application/json",
                ["responseSchema"] = Esquema(),
            },
        };

        var corpoJson = corpo.ToJsonString();
        HttpRequestMessage Criar()
        {
            var req = new HttpRequestMessage(HttpMethod.Post, $"{Endereco}models/{Uri.EscapeDataString(modelo)}:generateContent")
            {
                Content = new StringContent(corpoJson, Encoding.UTF8, "application/json"),
            };
            req.Headers.Add("x-goog-api-key", chave.Trim());
            return req;
        }

        var json = await EnviarAsync(Criar, modelo, ct, progresso);
        return Interpretar(json);
    }

    /// <summary>Confere a chave e lista os modelos Gemini disponíveis (não consome cota de geração).</summary>
    public async Task<IReadOnlyList<string>> TestarChaveAsync(string chave, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(chave))
            throw new CertidaoException(CertidaoErrorKind.SemChave, "Informe a chave do Google Gemini.");
        HttpRequestMessage Criar()
        {
            var req = new HttpRequestMessage(HttpMethod.Get, $"{Endereco}models?pageSize=1000");
            req.Headers.Add("x-goog-api-key", chave.Trim());
            return req;
        }
        var json = await EnviarAsync(Criar, "", ct, null);

        return (json["models"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Where(m => (m["supportedGenerationMethods"] as JsonArray)?.Any(x => x?.GetValue<string>() == "generateContent") == true)
            .Select(m => (m["name"]?.GetValue<string>() ?? "").Replace("models/", ""))
            .Where(n => n.StartsWith("gemini", StringComparison.OrdinalIgnoreCase)
                        && !new[] { "tts", "image", "embedding", "live", "audio", "robotics", "computer" }.Any(f => n.Contains(f, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(n => n)
            .ToList();
    }

    private static JsonObject Esquema()
    {
        JsonObject Texto() => new() { ["type"] = "STRING" };
        return new JsonObject
        {
            ["type"] = "OBJECT",
            ["properties"] = new JsonObject
            {
                ["livro"] = Texto(),
                ["folha"] = Texto(),
                ["termo"] = Texto(),
                ["matricula"] = Texto(),
                ["texto"] = Texto(),
                ["averbacoes"] = new JsonObject { ["type"] = "ARRAY", ["items"] = Texto() },
            },
            ["required"] = new JsonArray("livro", "folha", "termo", "matricula", "texto", "averbacoes"),
            ["propertyOrdering"] = new JsonArray("livro", "folha", "termo", "matricula", "texto", "averbacoes"),
        };
    }

    private async Task<JsonNode> EnviarAsync(Func<HttpRequestMessage> criar, string modelo, CancellationToken ct, IProgress<string>? progresso)
    {
        RespostaHttp resp;
        try
        {
            // Limite DIÁRIO esgotado não adianta repetir; limite por minuto e sobrecarga, sim.
            resp = await RepeticaoHttp.EnviarAsync(_http, criar, ct,
                naoRepetir: r => (int)r.Status == 429 && r.Corpo.Contains("PerDay", StringComparison.OrdinalIgnoreCase),
                progresso: progresso, nomeServico: "Google Gemini");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or SocketException or TaskCanceledException or IOException)
        {
            throw new CertidaoException(CertidaoErrorKind.SemInternet,
                "Sem conexão com o Google Gemini. Verifique a internet (ou se a rede do cartório bloqueia generativelanguage.googleapis.com).", ex);
        }

        JsonNode? json = null;
        try { json = JsonNode.Parse(resp.Corpo); } catch (JsonException) { }
        if (resp.Sucesso && json is not null) return json;

        var mensagem = json?["error"]?["message"]?.GetValue<string>() ?? "";
        var detalhe = mensagem.Length > 0 ? $"\n\nMensagem do Google: {mensagem}" : $"\n\nCódigo: {(int)resp.Status}";
        var invalida = resp.Corpo.Contains("API_KEY_INVALID") || mensagem.Contains("API key not valid", StringComparison.OrdinalIgnoreCase);
        var limiteDiario = resp.Corpo.Contains("PerDay", StringComparison.OrdinalIgnoreCase);
        throw (int)resp.Status switch
        {
            400 when invalida => new CertidaoException(CertidaoErrorKind.ChaveInvalida, "Chave do Google Gemini inválida. Confira em Configurações."),
            401 or 403 => new CertidaoException(CertidaoErrorKind.ChaveInvalida, "A chave do Google Gemini foi recusada (inválida, revogada ou sem permissão)." + detalhe),
            404 => new CertidaoException(CertidaoErrorKind.ModeloInvalido, $"Modelo \"{modelo}\" não encontrado no Gemini. Escolha outro em Configurações."),
            429 when limiteDiario => new CertidaoException(CertidaoErrorKind.LimiteDeUso,
                "O limite GRATUITO de leituras do dia no Google Gemini acabou. Volta amanhã; até lá, use a leitura neste computador." + detalhe),
            429 => new CertidaoException(CertidaoErrorKind.LimiteDeUso, "Limite de uso do Gemini atingido (muitas leituras seguidas). Aguarde um minuto e tente de novo." + detalhe),
            >= 500 => new CertidaoException(CertidaoErrorKind.ServicoIndisponivel,
                "O Google Gemini está sobrecarregado no momento (o app já tentou de novo algumas vezes). Tente em alguns minutos ou use a leitura neste computador." + detalhe),
            _ => new CertidaoException(CertidaoErrorKind.RespostaInvalida, "O Gemini recusou o pedido." + detalhe),
        };
    }

    /// <summary>Converte a resposta do Gemini no mesmo formato da leitura local.</summary>
    public static TermoLido Interpretar(JsonNode resposta)
    {
        var bloqueio = resposta["promptFeedback"]?["blockReason"]?.GetValue<string>();
        if (bloqueio is not null)
            throw new CertidaoException(CertidaoErrorKind.Recusa, $"O Gemini se recusou a processar as imagens ({bloqueio}).");

        var candidato = resposta["candidates"]?[0];
        var fim = candidato?["finishReason"]?.GetValue<string>();
        var texto = string.Concat((candidato?["content"]?["parts"] as JsonArray ?? [])
            .Select(p => p?["text"]?.GetValue<string>() ?? ""));

        if (fim is "SAFETY" or "RECITATION" or "PROHIBITED_CONTENT" or "BLOCKLIST" or "SPII")
            throw new CertidaoException(CertidaoErrorKind.Recusa, $"O Gemini interrompeu a resposta ({fim}). Tente novamente ou use a leitura neste computador.");
        if (string.IsNullOrWhiteSpace(texto))
            throw new CertidaoException(CertidaoErrorKind.NenhumTextoEncontrado, "O Gemini não devolveu texto. Confira se a foto mostra a página do livro.");
        if (fim == "MAX_TOKENS")
            throw new CertidaoException(CertidaoErrorKind.RespostaInvalida, "A resposta do Gemini foi cortada por ser longa demais. Envie uma página por vez.");

        JsonNode dados;
        try
        {
            dados = JsonNode.Parse(texto) ?? throw new JsonException();
        }
        catch (JsonException ex)
        {
            throw new CertidaoException(CertidaoErrorKind.RespostaInvalida, "Resposta do Gemini em formato inesperado. Tente novamente.", ex);
        }

        string Campo(string nome) => (dados[nome]?.GetValue<string>() ?? "").Trim();
        var corpo = Campo("texto");
        var averbacoes = (dados["averbacoes"] as JsonArray ?? [])
            .Select(a => a?.GetValue<string>()?.Trim() ?? "").Where(a => a.Length > 0).ToList();
        if (corpo.Length == 0 && averbacoes.Count == 0)
            throw new CertidaoException(CertidaoErrorKind.NenhumTextoEncontrado, "O Gemini não encontrou texto de termo nas fotos.");

        corpo = TermoTextBuilder.JuntarLinhas(corpo.Split('\n'));
        var ilegiveis = CountIlegivel(corpo) + averbacoes.Sum(CountIlegivel);

        // A matrícula continua sendo conferida pelos dígitos verificadores.
        var matricula = Services.Matricula.Ler(Campo("matricula"));
        var livro = Campo("livro"); var folha = Campo("folha"); var termo = Campo("termo");
        if (matricula is not null)
        {
            if (!int.TryParse(new string(livro.Where(char.IsDigit).ToArray()), out var l) || l != matricula.Livro) livro = $"{matricula.Livro}-{matricula.LetraLivro}";
            if (!int.TryParse(folha, out var f) || f != matricula.Folha) folha = matricula.Folha.ToString();
            if (!int.TryParse(termo, out var t) || t != matricula.Termo) termo = matricula.Termo.ToString();
        }

        return new TermoLido(livro, folha, termo, corpo, averbacoes, ilegiveis) { Matricula = matricula };
    }

    private static int CountIlegivel(string s)
    {
        var n = 0;
        for (var i = s.IndexOf("[ilegível]", StringComparison.OrdinalIgnoreCase); i >= 0; i = s.IndexOf("[ilegível]", i + 1, StringComparison.OrdinalIgnoreCase)) n++;
        return n;
    }
}
