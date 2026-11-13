using System.Net;
using System.Net.Sockets;

namespace CertidaoInteiroTeor.Core.Online;

/// <summary>Resposta já lida (status + corpo), para poder decidir se vale tentar de novo.</summary>
public sealed record RespostaHttp(HttpStatusCode Status, string Corpo, TimeSpan? EsperarAntes)
{
    public bool Sucesso => (int)Status is >= 200 and < 300;
}

/// <summary>
/// Os serviços online recusam pedidos quando estão sobrecarregados (erros 500/503) ou quando o limite
/// por minuto é atingido (429). Nesses casos, espera alguns segundos e tenta de novo, como os
/// próprios serviços recomendam.
/// </summary>
public static class RepeticaoHttp
{
    /// <summary>Esperas entre as tentativas (pode ser trocado nos testes).</summary>
    public static TimeSpan[] Esperas { get; set; } = [TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(15)];

    public static async Task<RespostaHttp> EnviarAsync(HttpClient http, Func<HttpRequestMessage> criar, CancellationToken ct,
        Func<RespostaHttp, bool>? naoRepetir = null, IProgress<string>? progresso = null, string nomeServico = "serviço")
    {
        for (var tentativa = 0; ; tentativa++)
        {
            RespostaHttp resposta;
            using (var req = criar())
            using (var resp = await http.SendAsync(req, ct))
            {
                var corpo = await resp.Content.ReadAsStringAsync(ct);
                resposta = new RespostaHttp(resp.StatusCode, corpo, resp.Headers.RetryAfter?.Delta);
            }

            var transitorio = (int)resposta.Status is 429 or 500 or 502 or 503 or 504;
            if (resposta.Sucesso || !transitorio || tentativa >= Esperas.Length || naoRepetir?.Invoke(resposta) == true)
                return resposta;

            var espera = resposta.EsperarAntes is { } ra && ra < TimeSpan.FromSeconds(30) ? ra : Esperas[tentativa];
            progresso?.Report($"O {nomeServico} está ocupado. Tentando de novo ({tentativa + 2}/{Esperas.Length + 1})…");
            await Task.Delay(espera, ct);
        }
    }

    public static bool FalhaDeRede(Exception ex) => ex is HttpRequestException or SocketException or IOException
        || (ex is TaskCanceledException && ex.InnerException is TimeoutException);
}
