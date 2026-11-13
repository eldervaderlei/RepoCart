namespace CertidaoInteiroTeor.Core.Services;

public enum TipoCertidao { Nascimento, Casamento, Obito }

/// <summary>
/// Matrícula do Registro Civil (32 dígitos):
/// CNS(6) acervo(2) serviço(2) ano(4) tipo do livro(1) livro(5) folha(3) termo(7) dígitos verificadores(2).
/// Os dígitos verificadores (módulo 11, pesos 2, 3, 4… da direita para a esquerda) permitem
/// conferir se a leitura está correta.
/// </summary>
public sealed record Matricula(string Digitos)
{
    public string Cns => Digitos[..6];
    public string Ano => Digitos[10..14];
    public int TipoLivro => Digitos[14] - '0';
    public int Livro => int.Parse(Digitos[15..20]);
    public int Folha => int.Parse(Digitos[20..23]);
    public string FolhaTexto => Digitos[20..23];
    public int Termo => int.Parse(Digitos[23..30]);

    /// <summary>Letra do livro pelo tipo: 1=A (nascimento), 2=B (casamento), 3=B Auxiliar, 4=C (óbito), 5=C Auxiliar, 6=D, 7=E.</summary>
    public string LetraLivro => TipoLivro switch
    {
        1 => "A", 2 => "B", 3 => "B-AUX", 4 => "C", 5 => "C-AUX", 6 => "D", 7 => "E", _ => "",
    };

    public TipoCertidao? Tipo => TipoLivro switch
    {
        1 => TipoCertidao.Nascimento,
        2 or 3 => TipoCertidao.Casamento,
        4 or 5 => TipoCertidao.Obito,
        _ => null,
    };

    /// <summary>"123456 01 55 2011 2 00152 087 0045678 07"</summary>
    public string Formatada =>
        $"{Digitos[..6]} {Digitos[6..8]} {Digitos[8..10]} {Digitos[10..14]} {Digitos[14]} {Digitos[15..20]} {Digitos[20..23]} {Digitos[23..30]} {Digitos[30..]}";

    public override string ToString() => Formatada;

    public static string SoDigitos(string? texto) => new((texto ?? "").Where(char.IsDigit).ToArray());

    /// <summary>Matrícula válida (32 dígitos e dígitos verificadores corretos) ou null.</summary>
    public static Matricula? Ler(string? texto)
    {
        var d = SoDigitos(texto);
        return d.Length == 32 && DigitosVerificadoresCorretos(d) ? new Matricula(d) : null;
    }

    public static bool DigitosVerificadoresCorretos(string d32) =>
        d32.Length == 32 && d32.All(char.IsDigit) &&
        Dv(d32[..30]) == d32[30] - '0' && Dv(d32[..31]) == d32[31] - '0';

    /// <summary>Módulo 11 com pesos 2, 3, 4… a partir do dígito mais à direita; 10 e 11 viram 0.</summary>
    public static int Dv(string digitos)
    {
        var soma = 0;
        for (int i = digitos.Length - 1, peso = 2; i >= 0; i--, peso++) soma += (digitos[i] - '0') * peso;
        var dv = 11 - soma % 11;
        return dv >= 10 ? 0 : dv;
    }

    /// <summary>Completa os 2 dígitos verificadores de uma matrícula de 30 dígitos.</summary>
    public static string ComDigitosVerificadores(string d30)
    {
        var d1 = Dv(d30);
        return d30 + d1 + Dv(d30 + d1);
    }

    /// <summary>
    /// Procura a matrícula nas leituras do OCR. Se nenhuma leitura bate com os dígitos verificadores,
    /// tenta trocar UM dígito (erro típico de OCR: 5↔6, 3↔8…) e só aceita a correção se ela for única
    /// E confirmada por outra fonte (o número do termo lido no cabeçalho ou na vertical).
    /// </summary>
    public static Matricula? Encontrar(IEnumerable<string> leituras, IReadOnlyCollection<int>? termosConfirmados = null)
    {
        var candidatos = new List<string>();
        foreach (var t in leituras)
        {
            var d = SoDigitos(t);
            for (var i = 0; i + 32 <= d.Length; i++) candidatos.Add(d.Substring(i, 32));
            if (d.Length == 30) candidatos.Add(d); // leitura sem os dígitos verificadores
        }

        foreach (var c in candidatos.Where(c => c.Length == 32))
            if (DigitosVerificadoresCorretos(c)) return new Matricula(c);

        // Só corrige dígitos do campo TERMO (posições 23–29), e só se o termo corrigido for confirmado.
        var correcoes = new HashSet<string>();
        foreach (var c in candidatos.Where(c => c.Length == 32).Distinct())
        {
            for (var i = 23; i < 30; i++)
                for (var dig = '0'; dig <= '9'; dig++)
                {
                    if (c[i] == dig) continue;
                    var v = c[..i] + dig + c[(i + 1)..];
                    if (DigitosVerificadoresCorretos(v) && v[..14] == c[..14]) correcoes.Add(v);
                }
        }

        // Correção só é aceita se outra fonte confirmar o termo — nunca "no escuro".
        if (termosConfirmados is not { Count: > 0 }) return null;
        var confirmadas = correcoes.Select(v => new Matricula(v)).Where(m => termosConfirmados.Contains(m.Termo)).ToList();
        return confirmadas.Count == 1 ? confirmadas[0] : null;
    }
}
