using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CertidaoInteiroTeor.Core.Errors;
using CertidaoInteiroTeor.Core.Online;

namespace CertidaoInteiroTeor.Tests;

/// <summary>Simula a API da OpenAI localmente (sem rede, sem chave real, sem custo).</summary>
public class ChatGptServiceTests
{
    public ChatGptServiceTests() => RepeticaoHttp.Esperas = [TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1)];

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

    private static HttpResponseMessage Resposta(object dados, string finish = "stop", string? recusa = null) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(new
        {
            choices = new[]
            {
                new { index = 0, finish_reason = finish, message = new { role = "assistant", content = recusa is null ? JsonSerializer.Serialize(dados) : null, refusal = recusa } },
            },
        }), Encoding.UTF8, "application/json"),
    };

    private static HttpResponseMessage Erro(int status, string codigo, string mensagem) => new((HttpStatusCode)status)
    {
        Content = new StringContent(JsonSerializer.Serialize(new { error = new { message = mensagem, type = "x", code = codigo } }), Encoding.UTF8, "application/json"),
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

        var r = await new ChatGptService(new HttpClient(handler)).LerAsync("sk-teste", "gpt-4.1-mini", [Img]);

        Assert.Equal("152 -B", r.Livro);
        Assert.Equal("45678", r.Termo);
        Assert.NotNull(r.Matricula);
        Assert.Equal("Aos onze dias / de junho // de [ilegível] mil", r.Corpo);
        Assert.Equal(["AVERBAÇÃO: divórcio."], r.Averbacoes);
        Assert.Equal(1, r.TrechosIlegiveis);

        Assert.EndsWith("/v1/chat/completions", handler.Requisicao!.RequestUri!.AbsolutePath);
        Assert.Equal("Bearer", handler.Requisicao.Headers.Authorization!.Scheme);
        Assert.Equal("sk-teste", handler.Requisicao.Headers.Authorization.Parameter);

        var corpo = JsonNode.Parse(handler.Corpo!)!;
        Assert.Equal("gpt-4.1-mini", corpo["model"]!.GetValue<string>());
        Assert.Contains("NÃO corrija erros", corpo["messages"]![0]!["content"]!.GetValue<string>());
        Assert.Equal("json_schema", corpo["response_format"]!["type"]!.GetValue<string>());
        Assert.True(corpo["response_format"]!["json_schema"]!["strict"]!.GetValue<bool>());
        var imagem = corpo["messages"]![1]!["content"]![0]!["image_url"]!;
        Assert.Equal("data:image/jpeg;base64," + Convert.ToBase64String(Img.Jpeg), imagem["url"]!.GetValue<string>());
        Assert.Equal("high", imagem["detail"]!.GetValue<string>());
    }

    [Fact]
    public async Task MatriculaConferidaCorrigeTermoDivergente()
    {
        var handler = new FakeHandler(_ => Resposta(new
        {
            livro = "152 -B", folha = "087", termo = "45578",
            matricula = "123456 01 55 2011 2 00152 087 0045678 07", texto = "Texto.", averbacoes = Array.Empty<string>(),
        }));
        var r = await new ChatGptService(new HttpClient(handler)).LerAsync("sk", "m", [Img]);
        Assert.Equal("45678", r.Termo);
    }

    [Theory]
    [InlineData(401, "invalid_api_key", CertidaoErrorKind.ChaveInvalida)]
    [InlineData(404, "model_not_found", CertidaoErrorKind.ModeloInvalido)]
    [InlineData(429, "insufficient_quota", CertidaoErrorKind.LimiteDeUso)]
    [InlineData(429, "rate_limit_exceeded", CertidaoErrorKind.LimiteDeUso)]
    [InlineData(503, "server_error", CertidaoErrorKind.ServicoIndisponivel)]
    public async Task ErrosViramMensagensEmPortugues(int status, string codigo, CertidaoErrorKind esperado)
    {
        var handler = new FakeHandler(_ => Erro(status, codigo, "x"));
        var ex = await Assert.ThrowsAsync<CertidaoException>(() => new ChatGptService(new HttpClient(handler)).LerAsync("sk", "m", [Img]));
        Assert.Equal(esperado, ex.Kind);
    }

    [Fact]
    public async Task SemCreditosExplicaComoResolver()
    {
        var handler = new FakeHandler(_ => Erro(429, "insufficient_quota", "You exceeded your current quota"));
        var ex = await Assert.ThrowsAsync<CertidaoException>(() => new ChatGptService(new HttpClient(handler)).LerAsync("sk", "m", [Img]));
        Assert.Contains("sem créditos", ex.Message);
    }

    [Fact]
    public async Task SemInternet()
    {
        var handler = new FakeHandler(_ => throw new HttpRequestException("sem rede"));
        var ex = await Assert.ThrowsAsync<CertidaoException>(() => new ChatGptService(new HttpClient(handler)).LerAsync("sk", "m", [Img]));
        Assert.Equal(CertidaoErrorKind.SemInternet, ex.Kind);
    }

    [Fact]
    public async Task RecusaDoModelo()
    {
        var handler = new FakeHandler(_ => Resposta(new { }, recusa: "I can't help with that."));
        var ex = await Assert.ThrowsAsync<CertidaoException>(() => new ChatGptService(new HttpClient(handler)).LerAsync("sk", "m", [Img]));
        Assert.Equal(CertidaoErrorKind.Recusa, ex.Kind);
    }

    [Fact]
    public async Task TestarChaveListaModelosGpt()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""
            {"object":"list","data":[
              {"id":"gpt-4.1-mini"},{"id":"gpt-4.1"},{"id":"gpt-4o-mini-tts"},
              {"id":"text-embedding-3-small"},{"id":"whisper-1"},{"id":"o4-mini"}
            ]}
            """, Encoding.UTF8, "application/json"),
        });
        var modelos = await new ChatGptService(new HttpClient(handler)).TestarChaveAsync("sk");
        Assert.Equal(["o4-mini", "gpt-4.1-mini", "gpt-4.1"], modelos);
    }
}
