using System.Net;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.Tests;

public class AtualizacoesTests
{
    private const string Release = """
        {
          "tag_name": "v2.2.57",
          "html_url": "https://github.com/eldervaderlei/RepoCart/releases/tag/v2.2.57",
          "body": "Etiquetas: lê o PDF\n\nCo-Authored-By: Alguém <x@y>\nClaude-Session: https://exemplo",
          "assets": [
            { "name": "outro.zip", "url": "https://api.github.com/repos/x/y/releases/assets/1", "size": 10 },
            { "name": "CartorioSuite.exe", "url": "https://api.github.com/repos/x/y/releases/assets/2", "size": 123456789 }
          ]
        }
        """;

    [Fact]
    public void LerRelease_AchaOExeEAVersao()
    {
        var v = Atualizacoes.LerRelease(Release)!;
        Assert.Equal(new Version(2, 2, 57), v.Versao);
        Assert.Equal("https://api.github.com/repos/x/y/releases/assets/2", v.UrlArquivo);
        Assert.Equal(123456789, v.Tamanho);
        Assert.Equal("Etiquetas: lê o PDF", v.Notas);
    }

    [Fact]
    public void LerRelease_SemExe_OuTagEstranha_DaNull()
    {
        Assert.Null(Atualizacoes.LerRelease("""{"tag_name":"v2.2.57","assets":[]}"""));
        Assert.Null(Atualizacoes.LerRelease("""{"tag_name":"capturas","assets":[{"name":"CartorioSuite.exe","url":"u","size":1}]}"""));
    }

    [Theory]
    [InlineData("2.2.57", "2.2.0.0", 1)]
    [InlineData("2.2.0", "2.2.0.0", 0)]
    [InlineData("2.2.9", "2.2.10", -1)]
    [InlineData("2.3.1", "2.2.99", 1)]
    public void Comparar(string a, string b, int sinal) =>
        Assert.Equal(sinal, Math.Sign(Atualizacoes.Comparar(Version.Parse(a), Version.Parse(b))));

    private sealed class Resposta(HttpStatusCode status, string corpo) : HttpMessageHandler
    {
        public string? Autorizacao { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Autorizacao = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(corpo) });
        }
    }

    [Fact]
    public async Task Procurar_SoDevolveSeForMaisNova_EUsaOToken()
    {
        var h = new Resposta(HttpStatusCode.OK, Release);
        var a = new Atualizacoes(new HttpClient(h));
        Assert.NotNull(await a.ProcurarAsync(new Version(2, 2, 0, 0), "tok"));
        Assert.Equal("Bearer tok", h.Autorizacao);
        Assert.Null(await a.ProcurarAsync(new Version(2, 2, 57, 0), null));
        Assert.Null(h.Autorizacao);
    }

    [Fact]
    public async Task Procurar_RepositorioPrivadoSemToken_ExplicaOQueFazer()
    {
        var a = new Atualizacoes(new HttpClient(new Resposta(HttpStatusCode.NotFound, "{}")));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => a.ProcurarAsync(new Version(2, 2, 0), null));
        Assert.Contains("privado", ex.Message);
    }
}
