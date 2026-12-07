using CertidaoInteiroTeor.Core.Etiquetas;

namespace CertidaoInteiroTeor.Tests;

/// <summary>PDF "Impressão e Cumprimento em Lote de Comunicações Civis Recebidas" da CRC Nacional (dados fictícios).</summary>
public class ComunicacaoCrcTests
{
    private static readonly DateTime Hoje = new(2026, 12, 7);
    private static readonly IReadOnlyList<ModeloComunicado> Modelos = ModeloComunicado.Padrao;

    private const string Cabecalho = "07/12/2026, 10:26 Impressão e Cumprimento em Lote de Comunicações Civis Recebidas\n";
    private const string Rodape = "https://sistema.registrocivil.org.br/recebidas/comunicacao_imprimir_arquivar_lote.cfm?requestTimeout=1000 1/2\n";

    private const string Casamento = """
        Comunicação de Casamento Civil
        Embu das Artes (acervo recolhido CNS 147199) - SP
        Ao Betim - MG
        Código da comunicação: 39340001
        Aos 28/02/2009 no livro B número 0101, folhas 183F, termo 0029573 foi lavrado o assento de casamento civil de:
        PEDRO FICTICIO DOS SANTOS, o qual continuou com o mesmo nome, e ANA EXEMPLO DOS SANTOS, a qual
        continuou com o mesmo nome.
        Ela registrada nesse registro civil no livro A número 41, às folhas 283, sob número 28156, filha de JOSÉ EXEMPLO
        DOS SANTOS e MARIA EXEMPLO SANTOS, nascida aos 16/09/1971.
        OBSERVAÇÕES: 2°CASAMENTO
        Embu das Artes - SP, 21/10/2026
        Operador: Fulana de Tal

        """;

    private const string CasamentoComNovoNome = """
        Comunicação de Casamento Civil
        Belo Horizonte - MG
        Ao Betim - MG
        Código da comunicação: 39340002
        Aos 05/09/2026 no livro B Auxiliar número 0031, folhas 097V, termo 0011653 foi lavrado o assento de casamento civil de:
        JOAO TESTE DA SILVA, o qual continuou com o mesmo nome, e CLARA MODELO PEREIRA, a qual
        passou a se chamar CLARA MODELO PEREIRA DA SILVA.
        Ele registrado nesse registro civil no livro A número 102, às folhas 15, sob número 54321, filho de PAI TESTE DA SILVA e
        MAE TESTE DA SILVA, nascido aos 01/01/1990.
        Belo Horizonte - MG, 10/09/2026
        Operador: Beltrano

        """;

    private const string Obito = """
        Comunicação de Óbito
        Contagem - MG
        Ao Betim - MG
        Código da comunicação: 39340003
        Aos 12/11/2026 no livro C número 0300, folhas 010, termo 0123456 foi lavrado o assento de óbito de:
        ANTONIO EXEMPLO FERREIRA, falecido aos 10/11/2026.
        Ele registrado nesse registro civil no livro A número 20, às folhas 5, sob número 7000, filho de X.
        Contagem - MG, 12/11/2026

        """;

    private static string Texto(SugestaoComunicado s) =>
        Marcacao.Escrever(Modelos.Single(m => m.Nome == s.Modelo).Montar(s.Campos));

    [Fact]
    public void Casamento_SemAlteracaoDeNome_RegistradoEhQuemEstaNesteCartorio()
    {
        var s = ExtratorComunicado.Extrair(Casamento, Modelos, Hoje);
        Assert.Equal("Casamento", s.Modelo);
        Assert.Equal("Em 28/02/2009, **ANA EXEMPLO DOS SANTOS** casou-se com: **PEDRO FICTICIO DOS SANTOS**, sem alteração nos nomes, " +
                     "conforme L: 101 B F: 183 T: 29573 do Cartório de Embu das Artes, SP. **07/12/2026**", Texto(s));
        Assert.Contains("Anotar em: L: 41 A F: 283 T: 28156 (ANA EXEMPLO DOS SANTOS)", s.Observacao);
        Assert.Contains("CRC 39340001", s.Observacao);
        Assert.Contains("2°CASAMENTO", s.Observacao);
    }

    [Fact]
    public void Casamento_ComNovoNome_LivroAuxiliarEFolhaVerso()
    {
        var s = ExtratorComunicado.Extrair(CasamentoComNovoNome, Modelos, Hoje);
        Assert.Equal("Casamento", s.Modelo);
        Assert.Equal("Em 05/09/2026, **JOAO TESTE DA SILVA** casou-se com: **CLARA MODELO PEREIRA**, passando a contraente a assinar: " +
                     "**CLARA MODELO PEREIRA DA SILVA**, conforme L: 31 B-AUX F: 97v T: 11653 do Cartório de Belo Horizonte, MG. **07/12/2026**", Texto(s));
    }

    [Fact]
    public void ObitoRegistrado()
    {
        var s = ExtratorComunicado.Extrair(Obito, Modelos, Hoje);
        Assert.Equal("Óbito – foi registrado o óbito de…", s.Modelo);
        Assert.Equal("Aos 12/11/2026, foi registrado o óbito de **ANTONIO EXEMPLO FERREIRA**, ocorrido em 10/11/2026 conforme: " +
                     "**L: 300 C F: 10 T: 123456** do Cartório de Contagem, MG. **07/12/2026**", Texto(s));
    }

    [Fact]
    public void Lote_UmaEtiquetaPorComunicacao_MesmoComQuebraDePagina()
    {
        // o navegador repete cabeçalho e rodapé em cada página, às vezes no meio de uma comunicação
        var meio = CasamentoComNovoNome.IndexOf("Ele registrado", StringComparison.Ordinal);
        var lote = Cabecalho + Casamento + CasamentoComNovoNome[..meio] + Rodape + "\f" + Cabecalho + CasamentoComNovoNome[meio..] + Obito + Rodape;

        var blocos = ExtratorComunicado.SepararComunicacoes(lote);
        Assert.Equal(3, blocos.Count);
        Assert.DoesNotContain("registrocivil.org.br", blocos[1]);
        Assert.DoesNotContain("Impressão e Cumprimento", blocos[1]);

        var todas = ExtratorComunicado.ExtrairTodos(lote, Modelos, Hoje);
        Assert.Equal(["Casamento", "Casamento", "Óbito – foi registrado o óbito de…"], todas.Select(x => x.Modelo));
        Assert.Equal("JOAO TESTE DA SILVA", todas[1].Campos["Registrado(a)"]);
        Assert.All(todas, x => Assert.Empty(x.Faltando(Modelos.Single(m => m.Nome == x.Modelo))));
    }

    [Fact]
    public void DocumentoComum_NaoEhSeparado()
    {
        Assert.Single(ExtratorComunicado.SepararComunicacoes("COMUNICAÇÃO DE ÓBITO de JOSÉ DA SILVA SANTOS"));
        Assert.Null(ExtratorComunicado.LerCrc("COMUNICAÇÃO DE ÓBITO de JOSÉ DA SILVA SANTOS"));
    }
}

public class ComunicacaoForaDoPadraoTests
{
    [Fact]
    public void SemCodigoDaCrc_NaoPegaOsPaisComoCasal_EAchaLivroNumero()
    {
        // mesmo texto de comunicação, mas sem o cabeçalho da CRC (cai no extrator comum)
        const string doc = """
            Aos 28/02/2009 no livro B número 0101, folhas 183F, termo 0029573 foi lavrado o assento de casamento civil de:
            PEDRO FICTICIO DOS SANTOS, o qual continuou com o mesmo nome, e ANA EXEMPLO DOS SANTOS, a qual
            continuou com o mesmo nome.
            Ela registrada nesse registro civil no livro A número 41, às folhas 283, sob número 28156, filha de JOSÉ EXEMPLO
            DOS SANTOS e MARIA EXEMPLO SANTOS, nascida aos 16/09/1971.
            """;
        var s = ExtratorComunicado.Extrair(doc, ModeloComunicado.Padrao, new DateTime(2026, 12, 7));
        Assert.Equal("Casamento", s.Modelo);
        Assert.Equal("101 B", s.Campos["Livro"]);
        Assert.Equal("183", s.Campos["Folha"]);
        Assert.Equal("29573", s.Campos["Termo"]);
        Assert.DoesNotContain("MARIA EXEMPLO SANTOS", s.Campos.Values);
        Assert.NotEqual("DOS SANTOS", s.Campos.GetValueOrDefault("Registrado(a)"));
    }
}
