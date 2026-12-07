using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace CertidaoInteiroTeor.Core.Services;

/// <summary>Uma versão publicada em Releases do GitHub.</summary>
public sealed record VersaoPublicada(Version Versao, string Tag, string Notas, string UrlArquivo, long Tamanho, string Pagina);

/// <summary>
/// Procura e baixa versões novas do programa em Releases do GitHub. O CI publica uma versão a cada
/// atualização do main (v2.2.&lt;número do build&gt;). Com o repositório público não precisa de nada;
/// se ele for privado, é preciso um token de leitura (guardado criptografado no computador).
/// </summary>
public sealed class Atualizacoes(HttpClient? httpClient = null)
{
    public const string Repositorio = "eldervaderlei/RepoCart";
    public const string NomeArquivo = "CartorioSuite.exe";
    public static string PaginaVersoes => $"https://github.com/{Repositorio}/releases/latest";

    private static readonly HttpClient Compartilhado = new() { Timeout = TimeSpan.FromMinutes(10) };
    private readonly HttpClient _http = httpClient ?? Compartilhado;

    /// <summary>
    /// Devolve a versão mais nova publicada, se for mais nova que <paramref name="atual"/>; senão, null.
    /// Lança <see cref="InvalidOperationException"/> com uma mensagem para o usuário quando não consegue consultar.
    /// </summary>
    public async Task<VersaoPublicada?> ProcurarAsync(Version atual, string? token, CancellationToken ct = default)
    {
        using var req = Requisicao($"https://api.github.com/repos/{Repositorio}/releases/latest", token, "application/vnd.github+json");
        HttpResponseMessage resp;
        try { resp = await _http.SendAsync(req, ct); }
        catch (HttpRequestException) { throw new InvalidOperationException("Sem conexão com o GitHub. Confira a internet."); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new InvalidOperationException("O GitHub demorou para responder. Tente de novo."); }
        using (resp)
        {
            if (resp.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized)
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(token)
                    ? "Não encontrei as versões. O repositório do programa é privado: torne-o público no GitHub ou informe um token de leitura."
                    : "O token não dá acesso ao repositório do programa (ou venceu). Confira o token.");
            if (resp.StatusCode == HttpStatusCode.Forbidden)
                throw new InvalidOperationException("O GitHub recusou a consulta agora (limite de consultas). Tente daqui a uma hora.");
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"O GitHub respondeu com erro ({(int)resp.StatusCode}). Tente mais tarde.");

            var json = await resp.Content.ReadAsStringAsync(ct);
            var publicada = LerRelease(json);
            return publicada is not null && Comparar(publicada.Versao, atual) > 0 ? publicada : null;
        }
    }

    /// <summary>Baixa o .exe da versão para <paramref name="destino"/>, informando o progresso de 0 a 1.</summary>
    public async Task BaixarAsync(VersaoPublicada versao, string destino, string? token, IProgress<double>? progresso = null, CancellationToken ct = default)
    {
        using var req = Requisicao(versao.UrlArquivo, token, "application/octet-stream");
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Não foi possível baixar a versão {versao.Tag} ({(int)resp.StatusCode}).");

        var total = resp.Content.Headers.ContentLength ?? versao.Tamanho;
        var temporario = destino + ".parcial";
        await using (var origem = await resp.Content.ReadAsStreamAsync(ct))
        await using (var arquivo = new FileStream(temporario, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var buffer = new byte[81920];
            long lidos = 0;
            int n;
            while ((n = await origem.ReadAsync(buffer, ct)) > 0)
            {
                await arquivo.WriteAsync(buffer.AsMemory(0, n), ct);
                lidos += n;
                if (total > 0) progresso?.Report(Math.Min(1, (double)lidos / total));
            }
        }

        var tamanho = new FileInfo(temporario).Length;
        if (tamanho < 1_000_000 || (versao.Tamanho > 0 && tamanho != versao.Tamanho))
        {
            File.Delete(temporario);
            throw new InvalidOperationException("O arquivo baixado veio incompleto. Tente de novo.");
        }
        File.Move(temporario, destino, overwrite: true);
    }

    /// <summary>Lê a resposta de /releases/latest. Null se não houver o .exe anexado ou a tag não for uma versão.</summary>
    public static VersaoPublicada? LerRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var raiz = doc.RootElement;
        var tag = raiz.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
        if (LerVersao(tag) is not { } versao) return null;
        if (!raiz.TryGetProperty("assets", out var anexos) || anexos.ValueKind != JsonValueKind.Array) return null;
        foreach (var anexo in anexos.EnumerateArray())
        {
            if (!string.Equals(anexo.GetProperty("name").GetString(), NomeArquivo, StringComparison.OrdinalIgnoreCase)) continue;
            // A URL da API serve tanto para repositório público quanto privado (com token).
            var url = anexo.TryGetProperty("url", out var u) ? u.GetString() : null;
            if (string.IsNullOrEmpty(url)) continue;
            var notas = LimparNotas(raiz.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "");
            var pagina = raiz.TryGetProperty("html_url", out var h) ? h.GetString() ?? PaginaVersoes : PaginaVersoes;
            return new VersaoPublicada(versao, tag, notas, url, anexo.TryGetProperty("size", out var s) ? s.GetInt64() : 0, pagina);
        }
        return null;
    }

    /// <summary>As notas são a mensagem do commit: tira as linhas de assinatura (Co-Authored-By etc.).</summary>
    public static string LimparNotas(string notas) =>
        string.Join("\n", notas.ReplaceLineEndings("\n").Split('\n')
            .Where(l => !System.Text.RegularExpressions.Regex.IsMatch(l, @"^\s*(Co-Authored-By|Claude-Session|Signed-off-by)\s*:", System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
            .Trim();

    /// <summary>"v2.2.41" → 2.2.41. Null se não for uma versão.</summary>
    public static Version? LerVersao(string? texto)
    {
        texto = texto?.Trim().TrimStart('v', 'V');
        return Version.TryParse(texto, out var v) ? v : null;
    }

    /// <summary>Compara só major.minor.build (2.2.0 e 2.2.0.0 são iguais).</summary>
    public static int Comparar(Version a, Version b) =>
        new Version(a.Major, a.Minor, Math.Max(a.Build, 0)).CompareTo(new Version(b.Major, b.Minor, Math.Max(b.Build, 0)));

    private static HttpRequestMessage Requisicao(string url, string? token, string aceita)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("CartorioSuite", "1"));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(aceita));
        req.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (!string.IsNullOrWhiteSpace(token))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        return req;
    }
}
