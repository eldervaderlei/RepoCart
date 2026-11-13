using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CertidaoInteiroTeor.Core.Errors;
using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.Core.Online;

/// <summary>Imagem (ou recorte) enviada à IA online, com uma legenda opcional ("área do termo"...).</summary>
public sealed record ImagemOnline(byte[] Jpeg, string? Legenda = null);

/// <summary>
/// Leitura pelo ChatGPT (API da OpenAI, "chat/completions" com imagens). As regras do cartório vão
/// no prompt e a resposta volta em JSON com esquema fixo (structured outputs). Nada é gravado em
/// disco nem em log.
/// </summary>
public sealed class ChatGptService(HttpClient? httpClient = null)
{
    public const string Endereco = "https://api.openai.com/v1/";
    private static readonly HttpClient Compartilhado = new() { Timeout = TimeSpan.FromMinutes(5) };
    private readonly HttpClient _http = httpClient ?? Compartilhado;

    /// <summary>
    /// Lê as fotos. Se o modelo configurado não existir mais, escolhe sozinho o melhor modelo
    /// disponível para a chave, avisa por <paramref name="aoTrocarModelo"/> e lê de novo.
    /// </summary>
    public async Task<TermoLido> LerAsync(string chave, string modelo, IReadOnlyList<ImagemOnline> imagens,
        CancellationToken ct = default, Action<string>? aoTrocarModelo = null, IProgress<string>? progresso = null)
    {
        try
        {
            return await LerComModeloAsync(chave, modelo, imagens, ct, progresso);
        }
        catch (CertidaoException ex) when (ex.Kind == CertidaoErrorKind.ModeloInvalido)
        {
            var disponiveis = await TestarChaveAsync(chave, ct);
            var novo = EscolhaDeModelo.MelhorChatGpt(disponiveis);
            if (novo is null || novo == modelo?.Trim())
                throw new CertidaoException(CertidaoErrorKind.ModeloInvalido,
                    $"Nenhum modelo do ChatGPT disponível para esta chave. Confira a chave em Configurações → Testar.", ex);
            aoTrocarModelo?.Invoke(novo);
            return await LerComModeloAsync(chave, novo, imagens, ct, progresso);
        }
    }

    private async Task<TermoLido> LerComModeloAsync(string chave, string modelo, IReadOnlyList<ImagemOnline> imagens, CancellationToken ct, IProgress<string>? progresso = null)
    {
        if (string.IsNullOrWhiteSpace(chave))
            throw new CertidaoException(CertidaoErrorKind.SemChave, "Informe a chave da API da OpenAI (ChatGPT) em Configurações.");
        if (imagens.Count == 0)
            throw new CertidaoException(CertidaoErrorKind.ImagemInvalida, "Nenhuma imagem para ler.");
        modelo = string.IsNullOrWhiteSpace(modelo) ? AppConfig.ModeloChatGptPadrao : modelo.Trim();

        var conteudo = new JsonArray();
        foreach (var img in imagens)
        {
            if (!string.IsNullOrWhiteSpace(img.Legenda)) conteudo.Add(new JsonObject { ["type"] = "text", ["text"] = img.Legenda });
            conteudo.Add(new JsonObject
            {
                ["type"] = "image_url",
                ["image_url"] = new JsonObject
                {
                    ["url"] = "data:image/jpeg;base64," + Convert.ToBase64String(img.Jpeg),
                    ["detail"] = "high", // alta resolução: essencial para ler o livro
                },
            });
        }
        conteudo.Add(new JsonObject { ["type"] = "text", ["text"] = PromptTranscricao.Pedido(imagens.Count) });

        var corpo = new JsonObject
        {
            ["model"] = modelo,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = PromptTranscricao.Sistema },
                new JsonObject { ["role"] = "user", ["content"] = conteudo }),
            ["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = "termo", ["strict"] = true, ["schema"] = Esquema() },
            },
        };

        var corpoJson = corpo.ToJsonString();
        HttpRequestMessage Criar()
        {
            var req = new HttpRequestMessage(HttpMethod.Post, Endereco + "chat/completions")
            {
                Content = new StringContent(corpoJson, Encoding.UTF8, "application/json"),
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", chave.Trim());
            return req;
        }

        var json = await EnviarAsync(Criar, modelo, ct, progresso);
        return Interpretar(json);
    }

    /// <summary>Confere a chave e lista os modelos GPT disponíveis para ela (não gasta créditos).</summary>
    public async Task<IReadOnlyList<string>> TestarChaveAsync(string chave, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(chave))
            throw new CertidaoException(CertidaoErrorKind.SemChave, "Informe a chave da API da OpenAI.");
        HttpRequestMessage Criar()
        {
            var req = new HttpRequestMessage(HttpMethod.Get, Endereco + "models");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", chave.Trim());
            return req;
        }
        var json = await EnviarAsync(Criar, "", ct, null);

        string[] fora = ["audio", "realtime", "tts", "transcribe", "search", "image", "embedding", "instruct", "codex", "moderation", "dall-e", "whisper"];
        return (json["data"] as JsonArray ?? [])
            .Select(m => m?["id"]?.GetValue<string>() ?? "")
            .Where(id => (id.StartsWith("gpt-", StringComparison.OrdinalIgnoreCase) || id.StartsWith("o", StringComparison.OrdinalIgnoreCase) && char.IsDigit(id.ElementAtOrDefault(1)))
                         && !fora.Any(f => id.Contains(f, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(id => id)
            .ToList();
    }

    private static JsonObject Esquema()
    {
        JsonObject Texto() => new() { ["type"] = "string" };
        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["livro"] = Texto(),
                ["folha"] = Texto(),
                ["termo"] = Texto(),
                ["matricula"] = Texto(),
                ["texto"] = Texto(),
                ["averbacoes"] = new JsonObject { ["type"] = "array", ["items"] = Texto() },
            },
            ["required"] = new JsonArray("livro", "folha", "termo", "matricula", "texto", "averbacoes"),
            ["additionalProperties"] = false,
        };
    }

    private async Task<JsonNode> EnviarAsync(Func<HttpRequestMessage> criar, string modelo, CancellationToken ct, IProgress<string>? progresso)
    {
        RespostaHttp resp;
        try
        {
            // Sem créditos não adianta repetir; limite por minuto e sobrecarga, sim.
            resp = await RepeticaoHttp.EnviarAsync(_http, criar, ct,
                naoRepetir: r => r.Corpo.Contains("insufficient_quota", StringComparison.OrdinalIgnoreCase),
                progresso: progresso, nomeServico: "ChatGPT");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or SocketException or TaskCanceledException or IOException)
        {
            throw new CertidaoException(CertidaoErrorKind.SemInternet,
                "Sem conexão com a OpenAI (ChatGPT). Verifique a internet (ou se a rede do cartório bloqueia api.openai.com).", ex);
        }

        JsonNode? json = null;
        try { json = JsonNode.Parse(resp.Corpo); } catch (JsonException) { }
        if (resp.Sucesso && json is not null) return json;

        var erro = json?["error"];
        var codigo = erro?["code"]?.GetValue<string>() ?? "";
        var mensagem = erro?["message"]?.GetValue<string>() ?? "";
        var detalhe = mensagem.Length > 0 ? $"\n\nMensagem da OpenAI: {mensagem}" : $"\n\nCódigo: {(int)resp.Status}";
        throw (int)resp.Status switch
        {
            401 => new CertidaoException(CertidaoErrorKind.ChaveInvalida, "Chave da API da OpenAI inválida ou revogada. Confira em Configurações."),
            403 => new CertidaoException(CertidaoErrorKind.ChaveInvalida, "A chave da OpenAI não tem permissão para este modelo ou região." + detalhe),
            404 => new CertidaoException(CertidaoErrorKind.ModeloInvalido, $"Modelo \"{modelo}\" não encontrado na sua conta OpenAI. Escolha outro em Configurações."),
            429 when codigo == "insufficient_quota" => new CertidaoException(CertidaoErrorKind.LimiteDeUso,
                "A conta da OpenAI está sem créditos. Adicione créditos em platform.openai.com → Billing."),
            429 => new CertidaoException(CertidaoErrorKind.LimiteDeUso, "Limite de uso da OpenAI atingido. Aguarde um pouco e tente de novo." + detalhe),
            >= 500 => new CertidaoException(CertidaoErrorKind.ServicoIndisponivel,
                "O serviço da OpenAI está sobrecarregado no momento (o app já tentou de novo algumas vezes). Tente em alguns minutos." + detalhe),
            _ => new CertidaoException(CertidaoErrorKind.RespostaInvalida, "A OpenAI recusou o pedido." + detalhe),
        };
    }

    /// <summary>Converte a resposta do ChatGPT no mesmo formato da leitura local.</summary>
    public static TermoLido Interpretar(JsonNode resposta)
    {
        var escolha = resposta["choices"]?[0];
        var mensagem = escolha?["message"];
        var fim = escolha?["finish_reason"]?.GetValue<string>();
        var recusa = mensagem?["refusal"]?.GetValue<string>();

        if (!string.IsNullOrWhiteSpace(recusa))
            throw new CertidaoException(CertidaoErrorKind.Recusa, "O ChatGPT se recusou a processar as imagens. Tente novamente ou use a leitura neste computador.");
        if (fim == "content_filter")
            throw new CertidaoException(CertidaoErrorKind.Recusa, "A resposta do ChatGPT foi bloqueada pelo filtro de conteúdo. Tente novamente ou use a leitura neste computador.");
        if (fim == "length")
            throw new CertidaoException(CertidaoErrorKind.RespostaInvalida, "A resposta do ChatGPT foi cortada por ser longa demais. Envie uma página por vez.");

        var texto = mensagem?["content"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(texto))
            throw new CertidaoException(CertidaoErrorKind.NenhumTextoEncontrado, "O ChatGPT não devolveu texto. Confira se a foto mostra a página do livro.");

        JsonNode dados;
        try
        {
            dados = JsonNode.Parse(texto) ?? throw new JsonException();
        }
        catch (JsonException ex)
        {
            throw new CertidaoException(CertidaoErrorKind.RespostaInvalida, "Resposta do ChatGPT em formato inesperado. Tente novamente.", ex);
        }

        string Campo(string nome) => (dados[nome]?.GetValue<string>() ?? "").Trim();
        var corpo = Campo("texto");
        var averbacoes = (dados["averbacoes"] as JsonArray ?? [])
            .Select(a => a?.GetValue<string>()?.Trim() ?? "").Where(a => a.Length > 0).ToList();
        if (corpo.Length == 0 && averbacoes.Count == 0)
            throw new CertidaoException(CertidaoErrorKind.NenhumTextoEncontrado, "O ChatGPT não encontrou texto de termo nas fotos.");

        corpo = TermoTextBuilder.JuntarLinhas(corpo.Split('\n'));
        var ilegiveis = ContarIlegivel(corpo) + averbacoes.Sum(ContarIlegivel);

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

    private static int ContarIlegivel(string s)
    {
        var n = 0;
        for (var i = s.IndexOf("[ilegível]", StringComparison.OrdinalIgnoreCase); i >= 0; i = s.IndexOf("[ilegível]", i + 1, StringComparison.OrdinalIgnoreCase)) n++;
        return n;
    }
}
