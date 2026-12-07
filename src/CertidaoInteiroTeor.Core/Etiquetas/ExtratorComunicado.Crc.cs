using System.Globalization;
using System.Text.RegularExpressions;

namespace CertidaoInteiroTeor.Core.Etiquetas;

/// <summary>Uma pessoa citada no assento da comunicação ("FULANO, o qual continuou com o mesmo nome").</summary>
public sealed record PessoaCrc(string Nome, bool Feminino, string? NovoNome);

/// <summary>
/// Comunicação recebida pela CRC Nacional (sistema.registrocivil.org.br → "Impressão e Cumprimento em
/// Lote de Comunicações Civis Recebidas"). Formato fixo:
/// <code>
/// Comunicação de Casamento Civil
/// Embu das Artes (acervo recolhido CNS 147199) - SP
/// Ao Betim - MG
/// Código da comunicação: 39343338
/// Aos 28/02/2009 no livro B número 0101, folhas 183F, termo 0029573 foi lavrado o assento de casamento civil de:
/// MAURO …, o qual continuou com o mesmo nome, e MARIA …, a qual continuou com o mesmo nome.
/// Ela registrada nesse registro civil no livro A número 41, às folhas 283, sob número 28156, filha de …
/// OBSERVAÇÕES: …
/// </code>
/// </summary>
public sealed record ComunicacaoCrc
{
    public string Tipo { get; init; } = "";
    public string Cartorio { get; init; } = "";
    public string Codigo { get; init; } = "";
    public string? Data { get; init; }
    public (string Livro, string Folha, string Termo)? Lft { get; init; }
    /// <summary>"casamento civil", "óbito"… (de "foi lavrado o assento de … de:").</summary>
    public string TipoAssento { get; init; } = "";
    /// <summary>O primeiro parágrafo (o que foi registrado lá).</summary>
    public string Corpo { get; init; } = "";
    public IReadOnlyList<PessoaCrc> Pessoas { get; init; } = [];
    /// <summary>"Ela registrada nesse registro civil…": true = ela, false = ele, null = não diz.</summary>
    public bool? AquiFeminino { get; init; }
    /// <summary>Livro, folha e termo do registro DESTE cartório onde a comunicação será anotada.</summary>
    public (string Livro, string Folha, string Termo)? LftAqui { get; init; }
    public string Observacoes { get; init; } = "";

    /// <summary>A pessoa registrada neste cartório (onde vai a etiqueta).</summary>
    public PessoaCrc? Registrado =>
        AquiFeminino is bool f && Pessoas.Count(p => p.Feminino == f) == 1 ? Pessoas.First(p => p.Feminino == f) : Pessoas.FirstOrDefault();
}

public static partial class ExtratorComunicado
{
    private static readonly Regex RxCabecalhoCrc = new(@"^[ \t]*Comunica[çc][ãa]o\s+d[eao]s?\s+[^\n]{3,80}$", Op | RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex RxCodigoCrc = new(@"C[óo]digo\s+da\s+comunica[çc][ãa]o\s*:?\s*(\d+)", Op | RegexOptions.Compiled);

    // "livro B número 0101, folhas 183F, termo 0029573" / "livro A número 41, às folhas 283, sob número 28156"
    private static readonly Regex RxLftCrc = new(
        @"livro\s+(?<l>[A-E](?:[\s\-]*aux(?:iliar)?)?)\s*(?:n[º°o.]*|n[úu]mero)\s*(?<n>\d+)\s*,?\s*(?:[àa]s?\s+)?(?:folhas?|fls?\.?)\s*(?<f>\d+\s*[FV]?)\b\s*,?\s*(?:e\s+)?(?:termo|sob\s+(?:o\s+)?n[úu]mero)\s*(?:n[º°o.]*\s*)?(?<t>\d+)",
        Op | RegexOptions.Compiled);

    /// <summary>
    /// Separa um PDF de "Impressão em Lote" da CRC em uma comunicação por item. Outros documentos
    /// voltam inteiros (uma só etiqueta).
    /// </summary>
    public static IReadOnlyList<string> SepararComunicacoes(string texto)
    {
        var t = Normalizar(texto);
        var inicios = RxCabecalhoCrc.Matches(t)
            .Where(m => RxCodigoCrc.IsMatch(t.Substring(m.Index, Math.Min(400, t.Length - m.Index))))
            .Select(m => m.Index).ToList();
        if (inicios.Count == 0) return [texto];

        var blocos = new List<string>();
        for (var i = 0; i < inicios.Count; i++)
        {
            var fim = i + 1 < inicios.Count ? inicios[i + 1] : t.Length;
            blocos.Add(LimparPaginaCrc(t[inicios[i]..fim]));
        }
        return blocos;
    }

    /// <summary>Tira o cabeçalho e o rodapé que o navegador põe em cada página impressa.</summary>
    private static string LimparPaginaCrc(string bloco)
    {
        bloco = Regex.Replace(bloco, @"^[ \t]*\d{1,2}/\d{1,2}/\d{4},?\s+\d{1,2}:\d{2}\b[^\n]*$", "", RegexOptions.Multiline);
        bloco = Regex.Replace(bloco, @"^[^\n]*https?://\S*[^\n]*$", "", RegexOptions.Multiline);
        return Regex.Replace(bloco, @"\n{2,}", "\n").Trim();
    }

    /// <summary>Lê uma comunicação da CRC. Null se o texto não estiver nesse formato.</summary>
    public static ComunicacaoCrc? LerCrc(string texto)
    {
        var t = Normalizar(texto);
        var codigo = RxCodigoCrc.Match(t);
        var cabecalho = RxCabecalhoCrc.Match(t);
        if (!codigo.Success || !cabecalho.Success || cabecalho.Index > codigo.Index) return null;

        var tipo = Regex.Replace(cabecalho.Value.Trim(), @"^Comunica[çc][ãa]o\s+d[eao]s?\s+", "", Op).Trim();

        // linhas entre o título e o código: cartório de origem e destino ("Ao Betim - MG")
        var origem = t[(cabecalho.Index + cabecalho.Length)..codigo.Index].Split('\n')
            .Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && !Regex.IsMatch(l, @"^(?:Ao?|À|Para)\s", Op)) ?? "";

        // primeiro parágrafo: do código até "Ela/Ele registrada nesse registro civil" ou as observações
        var resto = t[(codigo.Index + codigo.Length)..];
        var aqui = Regex.Match(resto, @"\b(?<q>Ela|Ele|Ambos|Ambas)\s+registrad[oa]s?\s+(?:ness?[ea]|neste|nesta)\s+(?:registro\s+civil|cart[óo]rio|serventia|of[íi]cio)(?<lft>[^\n]{0,250}(?:\n[^\n]{0,120})?)", Op);
        var obs = Regex.Match(resto, @"OBSERVA[ÇC][ÕO]ES\s*:\s*([^\n]*)", Op);
        var fimCorpo = new[] { aqui.Success ? aqui.Index : resto.Length, obs.Success ? obs.Index : resto.Length }.Min();
        var corpo = resto[..fimCorpo].Trim();
        var corpoLinha = Regex.Replace(corpo, @"\s*\n\s*", " ");

        var assento = Regex.Match(corpoLinha, @"foi\s+lavrad[oa]\s+o\s+(?:assento|registro|termo)\s+de\s+(?<tipo>[^:]{3,60}?)\s+de\s*:\s*(?<resto>.*)$", Op);
        var textoPessoas = assento.Success ? assento.Groups["resto"].Value : corpoLinha;

        var lftAqui = aqui.Success && RxLftCrc.Match(aqui.Groups["lft"].Value) is { Success: true } la ? LftDe(la) : ((string, string, string)?)null;
        return new ComunicacaoCrc
        {
            Tipo = tipo,
            Cartorio = CartorioCrc(origem),
            Codigo = codigo.Groups[1].Value,
            Data = RxData.Match(corpoLinha) is { Success: true, Index: < 40 } d ? DataDe(d) : null,
            Lft = RxLftCrc.Match(corpoLinha) is { Success: true } l ? LftDe(l) : null,
            TipoAssento = assento.Success ? assento.Groups["tipo"].Value.Trim() : "",
            Corpo = corpoLinha,
            Pessoas = PessoasCrc(textoPessoas),
            AquiFeminino = !aqui.Success ? null : aqui.Groups["q"].Value.Equals("Ela", StringComparison.OrdinalIgnoreCase) ? true
                         : aqui.Groups["q"].Value.Equals("Ele", StringComparison.OrdinalIgnoreCase) ? false : null,
            LftAqui = lftAqui,
            Observacoes = obs.Success ? obs.Groups[1].Value.Trim() : "",
        };
    }

    private static (string Livro, string Folha, string Termo) LftDe(Match m)
    {
        var folha = Regex.Replace(m.Groups["f"].Value, @"\s", "").ToUpperInvariant();
        folha = folha.EndsWith('F') ? folha[..^1] : folha.EndsWith('V') ? folha[..^1] + "v" : folha; // F = frente (o normal); V = verso
        folha = folha.TrimStart('0') is { Length: > 0 } f ? f : folha;
        var termo = m.Groups["t"].Value.TrimStart('0') is { Length: > 0 } t ? t : m.Groups["t"].Value;
        return (FormatarLivro(m.Groups["l"].Value + " " + m.Groups["n"].Value), folha, termo);
    }

    /// <summary>"Embu das Artes (acervo recolhido CNS 147199) - SP" → "Embu das Artes, SP".</summary>
    private static string CartorioCrc(string origem)
    {
        var o = Regex.Replace(origem, @"\([^)]*\)", " ");
        o = Regex.Replace(o, @"\s+", " ").Trim();
        var m = Regex.Match(o, @"^(?<c>.+?)\s*[\-–/,]\s*(?<uf>[A-Z]{2})$");
        if (!m.Success) return o;
        var cidade = m.Groups["c"].Value.Trim().Trim('-', '–', ',').Trim();
        if (SemAcento(cidade).Equals("Betim", StringComparison.OrdinalIgnoreCase) && m.Groups["uf"].Value == "MG") return "deste cartório";
        return $"{cidade}, {m.Groups["uf"].Value}";
    }

    /// <summary>"MAURO …, o qual continuou com o mesmo nome, e MARIA …, a qual passou a se chamar MARIA … SANTOS."</summary>
    private static IReadOnlyList<PessoaCrc> PessoasCrc(string texto)
    {
        var pessoas = new List<PessoaCrc>();
        var rx = new Regex(@"(?<nome>" + RxNome + @")\s*,\s*(?<g>o|a)\s+qual\s+(?<sit>.+?)(?=,\s*e\s+[A-ZÀ-Ý]{2}|\.(?:\s|$)|;|$)");
        foreach (Match m in rx.Matches(texto))
        {
            var nome = LimparNome(m.Groups["nome"].Value);
            var sit = m.Groups["sit"].Value;
            string? novo = null;
            if (!Regex.IsMatch(sit, @"continu|mesmo\s+nome|manteve|n[ãa]o\s+alter", Op) && RxNome.Match(sit) is { Success: true } n)
                novo = LimparNome(n.Value);
            pessoas.Add(new PessoaCrc(nome, m.Groups["g"].Value == "a", novo));
        }
        if (pessoas.Count == 0)
        {
            // óbito e outros: "… de: FULANO DE TAL, falecido aos …"
            var m = Regex.Match(texto, @"^\s*(" + RxNome + ")");
            if (m.Success && PareceNome(LimparNome(m.Groups[1].Value)))
                pessoas.Add(new PessoaCrc(LimparNome(m.Groups[1].Value), Regex.IsMatch(texto, @"\bfalecida\b|\bnascida\b", Op), null));
        }
        return pessoas;
    }

    /// <summary>Uma sugestão por comunicação (um PDF de lote da CRC traz várias).</summary>
    public static IReadOnlyList<SugestaoComunicado> ExtrairTodos(string texto, IReadOnlyList<ModeloComunicado> modelos, DateTime hoje) =>
        SepararComunicacoes(texto).Select(b => Extrair(b, modelos, hoje)).ToList();

    /// <summary>Modelo para a comunicação da CRC, pelo título ("Comunicação de Casamento Civil").</summary>
    private static string? ModeloCrc(ComunicacaoCrc crc)
    {
        var plano = SemAcento(crc.Tipo + " " + crc.TipoAssento).ToUpperInvariant();
        var nome = Tipos.FirstOrDefault(x => x.Regra(plano)).Modelo;
        if (nome == "Casamento" && crc.Pessoas.Count(p => p.NovoNome is not null) >= 2) return "Casamento – os dois mudaram o nome";
        return nome;
    }

    /// <summary>Preenche os campos com os dados da comunicação da CRC (têm preferência sobre o resto).</summary>
    private static void PreencherCrc(ComunicacaoCrc crc, string modelo, Action<string, string?> por)
    {
        if (crc.Lft is { } lft) { por("Livro", lft.Livro); por("Folha", lft.Folha); por("Termo", lft.Termo); }
        por("Cartório", crc.Cartorio);

        var registrado = crc.Registrado;
        var outro = crc.Pessoas.FirstOrDefault(p => p != registrado);
        switch (modelo)
        {
            case "Casamento":
            case "Casamento – os dois mudaram o nome":
                por("Registrado(a)", registrado?.Nome);
                por("Cônjuge", outro?.Nome);
                por("Data do casamento", crc.Data);
                por("Novo nome do registrado(a)", registrado?.NovoNome);
                por("Novo nome do cônjuge", outro?.NovoNome);
                por("Contraente passou a assinar", registrado?.NovoNome ?? outro?.NovoNome);
                break;
            case "Óbito – foi registrado o óbito de…":
                por("Falecido(a)", registrado?.Nome);
                por("Data do registro", crc.Data);
                por("Data do óbito", DataApos(crc.Corpo, @"falecid[oa]\s+(?:em|aos|no\s+dia)|faleceu\s+(?:em|aos|no\s+dia)|ocorrid[oa]\s+(?:em|aos|no\s+dia)"));
                break;
            default:
                foreach (var nome in new[] { registrado, outro })
                    if (nome is not null) por(nome == registrado ? "Registrado(a)" : "Cônjuge", nome.Nome);
                break;
        }
    }

    /// <summary>Resumo para o usuário: código, origem e onde anotar neste cartório.</summary>
    private static string ResumoCrc(ComunicacaoCrc crc)
    {
        var partes = new List<string> { $"CRC {crc.Codigo} – {crc.Tipo}" + (crc.Cartorio.Length > 0 ? $", de {crc.Cartorio}" : "") };
        if (crc.LftAqui is { } a)
            partes.Add($"Anotar em: L: {a.Livro} F: {a.Folha} T: {a.Termo}" + (crc.Registrado is { } r ? $" ({r.Nome})" : ""));
        if (crc.Observacoes.Length > 0) partes.Add("Obs.: " + crc.Observacoes);
        return string.Join(". ", partes) + ".";
    }

}
