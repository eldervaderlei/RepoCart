using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CertidaoInteiroTeor.Core.Errors;
using CertidaoInteiroTeor.Core.Online;

namespace CertidaoInteiroTeor.Tests;

/// <summary>Simula a API do Google Gemini localmente (sem rede, sem chave real).</summary>
public class GeminiServiceTests
{
    public GeminiServiceTests() => RepeticaoHttp.Esperas = [TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1)];

    private static HttpResponseMessage Sobrecarga() => new(HttpStatusCode.ServiceUnavailable)
    {
        Content = new StringContent("{\"error\":{\"code\":503,\"message\":\"The model is overloaded. Please try again later.\",\"status\":\"UNAVAILABLE\"}}", Encoding.UTF8, "application/json"),
    };

    private static readonly object TextoOk = new { livro = "1", folha = "2", termo = "3", matricula = "", texto = "Texto lido.", averbacoes = Array.Empty<string>() };

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public string? Corpo { get; private set; }
        public HttpRequestMessage? Requisicao { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requisicao = request;
            Corpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return responder(request);
        }
    }

    private static readonly ImagemOnline Img = new([0xFF, 0xD8, 0xFF, 0xD9]);

    private static HttpResponseMessage Resposta(object dados, string finish = "STOP") => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(new
        {
            candidates = new[] { new { content = new { parts = new[] { new { text = JsonSerializer.Serialize(dados) } } }, finishReason = finish } },
        }), Encoding.UTF8, "application/json"),
    };

    [Fact]
    public async Task EnviaImagemRegrasEEsquemaELeResposta()
    {
        var handler = new FakeHandler(_ => Resposta(new
        {
            livro = "152 -B", folha = "087", termo = "45678",
            matricula = "123456 01 55 2011 2 00152 087 0045678 07",
            texto = "Aos onze dias / de junho // de [ilegível] mil",
            averbacoes = new[] { "AVERBAÇÃO: divórcio." },
        }));

        var r = await new GeminiService(new HttpClient(handler)).LerAsync("chave-teste", "gemini-2.5-flash", [Img]);

        Assert.Equal("152 -B", r.Livro);
        Assert.Equal("087", r.Folha);
        Assert.Equal("45678", r.Termo);
        Assert.NotNull(r.Matricula);
        Assert.Equal("Aos onze dias / de junho // de [ilegível] mil", r.Corpo);
        Assert.Equal(["AVERBAÇÃO: divórcio."], r.Averbacoes);
        Assert.Equal(1, r.TrechosIlegiveis);

        Assert.EndsWith("/models/gemini-2.5-flash:generateContent", handler.Requisicao!.RequestUri!.AbsolutePath);
        Assert.Equal("chave-teste", handler.Requisicao.Headers.GetValues("x-goog-api-key").Single());
        Assert.DoesNotContain("chave-teste", handler.Requisicao.RequestUri.ToString()); // chave não vai na URL

        var corpo = JsonNode.Parse(handler.Corpo!)!;
        Assert.Contains("NÃO corrija erros", corpo["systemInstruction"]!["parts"]![0]!["text"]!.GetValue<string>());
        Assert.Equal("application/json", corpo["generationConfig"]!["responseMimeType"]!.GetValue<string>());
        Assert.Equal(Convert.ToBase64String(Img.Jpeg), corpo["contents"]![0]!["parts"]![0]!["inlineData"]!["data"]!.GetValue<string>());
    }

    [Fact]
    public async Task MatriculaConferidaCorrigeCamposDivergentes()
    {
        var handler = new FakeHandler(_ => Resposta(new
        {
            livro = "152 -B", folha = "087", termo = "45578", // termo lido errado
            matricula = "123456 01 55 2011 2 00152 087 0045678 07", texto = "Texto.", averbacoes = Array.Empty<string>(),
        }));
        var r = await new GeminiService(new HttpClient(handler)).LerAsync("k", "m", [Img]);
        Assert.Equal("45678", r.Termo);
    }

    [Theory]
    [InlineData(400, "{\"error\":{\"code\":400,\"message\":\"API key not valid. Please pass a valid API key.\",\"status\":\"INVALID_ARGUMENT\",\"details\":[{\"reason\":\"API_KEY_INVALID\"}]}}", CertidaoErrorKind.ChaveInvalida)]
    [InlineData(404, "{\"error\":{\"code\":404,\"message\":\"models/x is not found\"}}", CertidaoErrorKind.ModeloInvalido)]
    [InlineData(429, "{\"error\":{\"code\":429,\"message\":\"Resource has been exhausted\"}}", CertidaoErrorKind.LimiteDeUso)]
    [InlineData(503, "{\"error\":{\"code\":503,\"message\":\"overloaded\"}}", CertidaoErrorKind.ServicoIndisponivel)]
    public async Task ErrosViramMensagensEmPortugues(int status, string corpo, CertidaoErrorKind esperado)
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") });
        var ex = await Assert.ThrowsAsync<CertidaoException>(() => new GeminiService(new HttpClient(handler)).LerAsync("k", "m", [Img]));
        Assert.Equal(esperado, ex.Kind);
    }

    [Fact]
    public async Task SemInternet()
    {
        var handler = new FakeHandler(_ => throw new HttpRequestException("sem rede"));
        var ex = await Assert.ThrowsAsync<CertidaoException>(() => new GeminiService(new HttpClient(handler)).LerAsync("k", "m", [Img]));
        Assert.Equal(CertidaoErrorKind.SemInternet, ex.Kind);
    }

    [Fact]
    public async Task BloqueioDeSegurancaViraRecusa()
    {
        var handler = new FakeHandler(_ => Resposta(new { texto = "" }, finish: "SAFETY"));
        var ex = await Assert.ThrowsAsync<CertidaoException>(() => new GeminiService(new HttpClient(handler)).LerAsync("k", "m", [Img]));
        Assert.Equal(CertidaoErrorKind.Recusa, ex.Kind);
    }

    [Fact]
    public async Task TestarChaveListaModelosGemini()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""
            {"models":[
              {"name":"models/gemini-2.5-flash","supportedGenerationMethods":["generateContent","countTokens"]},
              {"name":"models/gemini-2.5-pro","supportedGenerationMethods":["generateContent"]},
              {"name":"models/text-embedding-004","supportedGenerationMethods":["embedContent"]}
            ]}
            """, Encoding.UTF8, "application/json"),
        });
        var modelos = await new GeminiService(new HttpClient(handler)).TestarChaveAsync("k");
        Assert.Equal(["gemini-2.5-pro", "gemini-2.5-flash"], modelos);
    }

    [Fact]
    public async Task ModeloAposentadoEhTrocadoSozinho()
    {
        var chamadas = 0;
        var handler = new FakeHandler(req =>
        {
            chamadas++;
            var url = req.RequestUri!.AbsolutePath;
            if (url.EndsWith("gemini-2.5-flash:generateContent"))
                return new HttpResponseMessage(HttpStatusCode.NotFound)
                {
                    Content = new StringContent("{\"error\":{\"code\":404,\"message\":\"models/gemini-2.5-flash is not found for API version v1beta\",\"status\":\"NOT_FOUND\"}}", Encoding.UTF8, "application/json"),
                };
            if (req.Method == HttpMethod.Get)
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                    {"models":[
                      {"name":"models/gemini-3.0-pro","supportedGenerationMethods":["generateContent"]},
                      {"name":"models/gemini-3.0-flash","supportedGenerationMethods":["generateContent"]},
                      {"name":"models/gemini-3.0-flash-lite","supportedGenerationMethods":["generateContent"]},
                      {"name":"models/gemini-3.1-flash-preview","supportedGenerationMethods":["generateContent"]}
                    ]}
                    """, Encoding.UTF8, "application/json"),
                };
            return Resposta(new { livro = "1", folha = "2", termo = "3", matricula = "", texto = "Texto lido.", averbacoes = Array.Empty<string>() });
        });

        string? trocado = null;
        var r = await new GeminiService(new HttpClient(handler)).LerAsync("k", "gemini-2.5-flash", [Img], aoTrocarModelo: m => trocado = m);

        Assert.Equal("gemini-3.0-flash", trocado);          // Flash estável mais novo (não lite, não preview)
        Assert.Equal("Texto lido.", r.Corpo);
        Assert.Equal(3, chamadas);
    }

    [Theory]
    [InlineData(new[] { "gemini-2.5-pro", "gemini-flash-latest", "gemini-3.0-flash" }, "gemini-flash-latest")]
    [InlineData(new[] { "gemini-2.5-flash", "gemini-3.0-flash", "gemini-3.0-flash-lite" }, "gemini-3.0-flash")]
    [InlineData(new[] { "gemini-3.0-pro" }, "gemini-3.0-pro")]
    public void EscolheMelhorGemini(string[] modelos, string esperado) =>
        Assert.Equal(esperado, EscolhaDeModelo.MelhorGemini(modelos));

    [Theory]
    [InlineData(new[] { "gpt-4.1", "gpt-4.1-mini", "gpt-5-mini", "gpt-5-nano", "gpt-4.1-mini-2025-04-14" }, "gpt-5-mini")]
    [InlineData(new[] { "gpt-4.1" }, "gpt-4.1")]
    public void EscolheMelhorChatGpt(string[] modelos, string esperado) =>
        Assert.Equal(esperado, EscolhaDeModelo.MelhorChatGpt(modelos));

    [Fact]
    public async Task SobrecargaPassageiraEhRepetidaSozinha()
    {
        var chamadas = 0;
        var handler = new FakeHandler(_ => ++chamadas < 3 ? Sobrecarga() : Resposta(TextoOk));
        var avisos = new List<string>();

        var r = await new GeminiService(new HttpClient(handler)).LerAsync("k", "gemini-flash-latest", [Img], progresso: new ProgressoDireto(avisos));

        Assert.Equal("Texto lido.", r.Corpo);
        Assert.Equal(3, chamadas);
        Assert.Contains(avisos, a => a.Contains("Tentando de novo"));
    }

    [Fact]
    public async Task SobrecargaPersistenteTentaOutroModelo()
    {
        var handler = new FakeHandler(req =>
        {
            var url = req.RequestUri!.AbsolutePath;
            if (req.Method == HttpMethod.Get)
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"models":[{"name":"models/gemini-flash-latest","supportedGenerationMethods":["generateContent"]},{"name":"models/gemini-3.0-flash","supportedGenerationMethods":["generateContent"]}]}""", Encoding.UTF8, "application/json"),
                };
            return url.Contains("gemini-flash-latest") ? Sobrecarga() : Resposta(TextoOk);
        });

        var r = await new GeminiService(new HttpClient(handler)).LerAsync("k", "gemini-flash-latest", [Img]);
        Assert.Equal("Texto lido.", r.Corpo);
    }

    [Fact]
    public async Task ErroMostraAMensagemDoGoogle()
    {
        var handler = new FakeHandler(req => req.Method == HttpMethod.Get
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"models\":[]}") }
            : Sobrecarga());
        var ex = await Assert.ThrowsAsync<CertidaoException>(() => new GeminiService(new HttpClient(handler)).LerAsync("k", "m", [Img]));
        Assert.Equal(CertidaoErrorKind.ServicoIndisponivel, ex.Kind);
        Assert.Contains("The model is overloaded", ex.Message);
    }

    [Fact]
    public async Task LimiteDiarioNaoFicaRepetindo()
    {
        var chamadas = 0;
        var handler = new FakeHandler(_ =>
        {
            chamadas++;
            return new HttpResponseMessage((HttpStatusCode)429)
            {
                Content = new StringContent("{\"error\":{\"code\":429,\"message\":\"You exceeded your current quota\",\"details\":[{\"violations\":[{\"quotaId\":\"GenerateRequestsPerDayPerProjectPerModel-FreeTier\"}]}]}}", Encoding.UTF8, "application/json"),
            };
        });
        var ex = await Assert.ThrowsAsync<CertidaoException>(() => new GeminiService(new HttpClient(handler)).LerAsync("k", "m", [Img]));
        Assert.Equal(1, chamadas);
        Assert.Contains("limite GRATUITO de leituras do dia", ex.Message);
    }

    private sealed class ProgressoDireto(List<string> destino) : IProgress<string>
    {
        public void Report(string value) => destino.Add(value);
    }
}
