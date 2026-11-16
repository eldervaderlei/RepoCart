using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta;
using Anthropic.Models.Beta.Messages;
using CertidaoInteiroTeor.Core.Errors;
using CertidaoInteiroTeor.Core.Models;

namespace CertidaoInteiroTeor.Core.Online;

/// <summary>
/// Leitura pelo Claude (API da Anthropic, SDK oficial). As regras do cartório vão no prompt de
/// sistema e a resposta volta em JSON com esquema fixo (structured outputs). Nada é gravado em
/// disco nem em log.
/// </summary>
public sealed class ClaudeService
{
    /// <summary>Modelos que aceitam o "plano B" automático do servidor quando o pedido é recusado.</summary>
    private static readonly string[] ComFallback = ["claude-opus-5-5", "claude-sonnet-5-5", "claude-fable-5-2", "claude-fable-5-1"];

    private static AnthropicClient Cliente(string chave) => new()
    {
        ApiKey = chave.Trim(),
        MaxRetries = 4,                       // limite por minuto (429) e sobrecarga (529) são repetidos pelo SDK
        Timeout = TimeSpan.FromMinutes(5),
    };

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
            var novo = EscolhaDeModelo.MelhorClaude(disponiveis);
            if (novo is null || novo == modelo?.Trim())
                throw new CertidaoException(CertidaoErrorKind.ModeloInvalido,
                    "Nenhum modelo do Claude disponível para esta chave. Confira a chave em Configurações → Testar.", ex);
            aoTrocarModelo?.Invoke(novo);
            return await LerComModeloAsync(chave, novo, imagens, ct, progresso);
        }
    }

    private static async Task<TermoLido> LerComModeloAsync(string chave, string modelo, IReadOnlyList<ImagemOnline> imagens,
        CancellationToken ct, IProgress<string>? progresso)
    {
        if (string.IsNullOrWhiteSpace(chave))
            throw new CertidaoException(CertidaoErrorKind.SemChave, "Informe a chave da API da Anthropic (Claude) em Configurações.");
        if (imagens.Count == 0)
            throw new CertidaoException(CertidaoErrorKind.ImagemInvalida, "Nenhuma imagem para ler.");
        modelo = string.IsNullOrWhiteSpace(modelo) ? AppConfig.ModeloClaudePadrao : modelo.Trim();

        var conteudo = new List<BetaContentBlockParam>();
        foreach (var img in imagens)
        {
            if (!string.IsNullOrWhiteSpace(img.Legenda)) conteudo.Add(new BetaTextBlockParam { Text = img.Legenda });
            conteudo.Add(new BetaImageBlockParam
            {
                Source = new BetaBase64ImageSource { Data = Convert.ToBase64String(img.Jpeg), MediaType = MediaType.ImageJpeg },
            });
        }
        conteudo.Add(new BetaTextBlockParam { Text = PromptTranscricao.Pedido(imagens.Count) });

        var fallback = ComFallback.Contains(modelo, StringComparer.OrdinalIgnoreCase);
        var parametros = new MessageCreateParams
        {
            Model = modelo,
            MaxTokens = 16000,
            System = PromptTranscricao.Sistema,
            Messages = [new BetaUserMessageParam { Content = conteudo }],
            // Transcrição não exige raciocínio longo: esforço médio (o padrão do Opus 5.5), definido explicitamente.
            OutputConfig = new BetaOutputConfig { Effort = Effort.Medium, Format = new BetaJsonOutputFormat { Schema = Esquema() } },
        };
        if (fallback)
        {
            // Se um filtro de segurança recusar o pedido, o próprio servidor tenta outro modelo na mesma chamada.
            parametros = parametros with
            {
                Betas = [AnthropicBeta.ServerSideFallback2026_07_01],
                Fallbacks = new Default(),
            };
        }

        progresso?.Report("Claude está lendo as fotos…");
        BetaMessage resposta;
        try
        {
            resposta = await Cliente(chave).Beta.Messages.Create(parametros, ct);
        }
        catch (Exception ex) when (Converter(ex, modelo) is { } erro)
        {
            throw erro;
        }
        return Interpretar(resposta);
    }

    /// <summary>Confere a chave e lista os modelos Claude disponíveis para ela (não gasta créditos).</summary>
    public async Task<IReadOnlyList<string>> TestarChaveAsync(string chave, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(chave))
            throw new CertidaoException(CertidaoErrorKind.SemChave, "Informe a chave da API da Anthropic (Claude).");
        try
        {
            var pagina = await Cliente(chave).Models.List(cancellationToken: ct);
            return pagina.Items.Select(m => m.ID)
                .Where(id => id.StartsWith("claude-", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        catch (Exception ex) when (Converter(ex, "") is { } erro)
        {
            throw erro;
        }
    }

    /// <summary>Erros do SDK → mensagem pronta para o escrevente (nunca com o conteúdo das certidões).</summary>
    private static CertidaoException? Converter(Exception ex, string modelo)
    {
        var detalhe = ex.Message is { Length: > 0 } m ? $"\n\nMensagem da Anthropic: {m}" : string.Empty;
        return ex switch
        {
            OperationCanceledException => null, // cancelado pelo escrevente: segue como cancelamento
            AnthropicUnauthorizedException => new CertidaoException(CertidaoErrorKind.ChaveInvalida,
                "Chave da API da Anthropic (Claude) inválida ou revogada. Confira em Configurações.", ex),
            AnthropicForbiddenException => new CertidaoException(CertidaoErrorKind.ChaveInvalida,
                "A chave da Anthropic não tem permissão para este modelo." + detalhe, ex),
            AnthropicNotFoundException => new CertidaoException(CertidaoErrorKind.ModeloInvalido,
                $"Modelo \"{modelo}\" não encontrado na sua conta da Anthropic. Escolha outro em Configurações.", ex),
            AnthropicRateLimitException => new CertidaoException(CertidaoErrorKind.LimiteDeUso,
                "Limite de uso da Anthropic atingido (o app já tentou de novo algumas vezes). Aguarde um pouco e tente de novo." + detalhe, ex),
            AnthropicBadRequestException when ex.Message.Contains("credit balance", StringComparison.OrdinalIgnoreCase) =>
                new CertidaoException(CertidaoErrorKind.LimiteDeUso,
                    "A conta da Anthropic está sem créditos. Adicione créditos no Console da Anthropic → Billing.", ex),
            Anthropic5xxException => new CertidaoException(CertidaoErrorKind.ServicoIndisponivel,
                "O serviço do Claude está sobrecarregado no momento (o app já tentou de novo algumas vezes). Tente em alguns minutos." + detalhe, ex),
            AnthropicIOException => new CertidaoException(CertidaoErrorKind.SemInternet,
                "Sem conexão com a Anthropic (Claude). Verifique a internet (ou se a rede do cartório bloqueia api.anthropic.com).", ex),
            AnthropicApiException => new CertidaoException(CertidaoErrorKind.RespostaInvalida, "A Anthropic recusou o pedido." + detalhe, ex),
            _ => null,
        };
    }

    private static Dictionary<string, JsonElement> Esquema()
    {
        var texto = new { type = "string" };
        var esquema = new
        {
            type = "object",
            properties = new
            {
                livro = texto,
                folha = texto,
                termo = texto,
                matricula = texto,
                texto,
                averbacoes = new { type = "array", items = texto },
            },
            required = new[] { "livro", "folha", "termo", "matricula", "texto", "averbacoes" },
            additionalProperties = false,
        };
        return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(esquema))!;
    }

    /// <summary>Converte a resposta do Claude no mesmo formato da leitura local.</summary>
    public static TermoLido Interpretar(BetaMessage resposta)
    {
        if (resposta.StopReason == "refusal")
            throw new CertidaoException(CertidaoErrorKind.Recusa,
                "O Claude se recusou a processar as imagens. Tente novamente ou use a leitura neste computador.");
        if (resposta.StopReason == "max_tokens")
            throw new CertidaoException(CertidaoErrorKind.RespostaInvalida,
                "A resposta do Claude foi cortada por ser longa demais. Envie uma página por vez.");

        var texto = string.Concat(resposta.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(t => t.Text));
        return RespostaTranscricao.Interpretar(texto, "Claude");
    }
}
