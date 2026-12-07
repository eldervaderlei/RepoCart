using System.Text;

namespace CertidaoInteiroTeor.Core.Etiquetas;

/// <summary>Pedaço do texto de uma etiqueta, em negrito ou não.</summary>
public sealed record Trecho(string Texto, bool Negrito = false);

/// <summary>
/// Converte o texto de uma etiqueta de e para a marcação simples usada internamente e no arquivo de
/// configurações: o que está entre <c>**</c> fica em negrito (ex.: <c>casou-se com: **MARIA**</c>).
/// </summary>
public static class Marcacao
{
    public static IReadOnlyList<Trecho> Ler(string? texto)
    {
        var trechos = new List<Trecho>();
        if (string.IsNullOrEmpty(texto)) return trechos;
        var partes = texto.Split("**");
        for (var i = 0; i < partes.Length; i++)
            if (partes[i].Length > 0) trechos.Add(new Trecho(partes[i], i % 2 == 1));
        return Juntar(trechos);
    }

    public static string Escrever(IEnumerable<Trecho> trechos)
    {
        var sb = new StringBuilder();
        foreach (var t in Juntar(trechos))
            sb.Append(t.Negrito ? "**" + t.Texto + "**" : t.Texto);
        return sb.ToString();
    }

    public static string TextoSimples(IEnumerable<Trecho> trechos) => string.Concat(trechos.Select(t => t.Texto));

    /// <summary>Une trechos vizinhos com a mesma formatação e descarta os vazios.</summary>
    public static IReadOnlyList<Trecho> Juntar(IEnumerable<Trecho> trechos)
    {
        var lista = new List<Trecho>();
        foreach (var t in trechos)
        {
            if (string.IsNullOrEmpty(t.Texto)) continue;
            if (lista.Count > 0 && lista[^1].Negrito == t.Negrito)
                lista[^1] = lista[^1] with { Texto = lista[^1].Texto + t.Texto };
            else
                lista.Add(t);
        }
        return lista;
    }
}
