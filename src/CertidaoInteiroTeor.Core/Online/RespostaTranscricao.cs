using System.Text.Json;
using System.Text.Json.Nodes;
using CertidaoInteiroTeor.Core.Errors;
using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.Core.Online;

/// <summary>Converte o JSON da transcrição (ChatGPT, Claude) no mesmo formato da leitura local.</summary>
public static class RespostaTranscricao
{
    public static TermoLido Interpretar(string? texto, string servico)
    {
        if (string.IsNullOrWhiteSpace(texto))
            throw new CertidaoException(CertidaoErrorKind.NenhumTextoEncontrado, $"O {servico} não devolveu texto. Confira se a foto mostra a página do livro.");

        JsonNode dados;
        try
        {
            dados = JsonNode.Parse(texto) ?? throw new JsonException();
        }
        catch (JsonException ex)
        {
            throw new CertidaoException(CertidaoErrorKind.RespostaInvalida, $"Resposta do {servico} em formato inesperado. Tente novamente.", ex);
        }

        string Campo(string nome) => (dados[nome]?.GetValue<string>() ?? "").Trim();
        var corpo = Campo("texto");
        var averbacoes = (dados["averbacoes"] as JsonArray ?? [])
            .Select(a => a?.GetValue<string>()?.Trim() ?? "").Where(a => a.Length > 0).ToList();
        if (corpo.Length == 0 && averbacoes.Count == 0)
            throw new CertidaoException(CertidaoErrorKind.NenhumTextoEncontrado, $"O {servico} não encontrou texto de termo nas fotos.");

        corpo = AcabamentoTexto.Paragrafo(TermoTextBuilder.JuntarLinhas(corpo.Split('\n')));
        averbacoes = averbacoes.Select(a => AcabamentoTexto.Paragrafo(a, cortarNoSubscrevo: false)).Where(a => a.Length > 0).ToList();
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
