using CertidaoInteiroTeor.Core.Etiquetas;

namespace CertidaoInteiroTeor.Tests;

public class ExtratorComunicadoTests
{
    private static readonly DateTime Hoje = new(2026, 12, 7);
    private static readonly IReadOnlyList<ModeloComunicado> Modelos = ModeloComunicado.Padrao;

    private static string Amostra(string nome)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "CartorioSuite.sln"))) dir = Path.GetDirectoryName(dir);
        return File.ReadAllText(Path.Combine(dir!, "tests", "ConferenciaMandado", "amostras", nome));
    }

    private static string Texto(SugestaoComunicado s) =>
        Marcacao.Escrever(Modelos.Single(m => m.Nome == s.Modelo).Montar(s.Campos));

    [Fact]
    public void ComunicadoDeObito_DeOutroCartorio()
    {
        const string doc = """
            CARTÓRIO DO REGISTRO CIVIL DAS PESSOAS NATURAIS DE BELO HORIZONTE - MG
            COMUNICAÇÃO DE ÓBITO
            Ao Oficial do Registro Civil das Pessoas Naturais de Betim/MG
            Comunicamos, para fins de anotação, que foi lavrado neste cartório o registro de óbito abaixo:
            Nome do falecido: VANDICO GOMES DO PRADO
            Data do óbito: 26/06/2026
            Data do registro: 30/06/2026
            Livro C-512, folha 122, termo 181.153
            Nascimento: Livro A-40, folha 15, termo 12345 do Cartório de Betim.
            """;
        var s = ExtratorComunicado.Extrair(doc, Modelos, Hoje);
        Assert.Equal("Óbito – foi registrado o óbito de…", s.Modelo);
        Assert.Equal("Aos 30/06/2026, foi registrado o óbito de **VANDICO GOMES DO PRADO**, ocorrido em 26/06/2026 conforme: " +
                     "**L: 512 C F: 122 T: 181153** do Cartório de Belo Horizonte, MG. **07/12/2026**", Texto(s));
    }

    [Fact]
    public void ComunicadoDeCasamento_ComNovoNome()
    {
        const string doc = """
            Ofício do Registro Civil das Pessoas Naturais de Divinópolis/MG
            COMUNICAÇÃO DE CASAMENTO
            Comunicamos que em 26 de setembro de 2026 foi celebrado o casamento de JUAREZ RODRIGUES DE SOUZA e JOYCE CALISTO DUARTE,
            passando a contraente a assinar: JOYCE CALISTO DUARTE SOUZA,
            conforme termo lavrado no Livro B-AUX 31, folha 97, termo 11653, registrado em 28/09/2026.
            """;
        var s = ExtratorComunicado.Extrair(doc, Modelos, Hoje);
        Assert.Equal("Casamento", s.Modelo);
        Assert.Equal("Em 26/09/2026, **JUAREZ RODRIGUES DE SOUZA** casou-se com: **JOYCE CALISTO DUARTE**, passando a contraente a assinar: " +
                     "**JOYCE CALISTO DUARTE SOUZA**, conforme L: 31 B-AUX F: 97 T: 11653 do Cartório de Divinópolis, MG, registrado aos 28/09/2026. **07/12/2026**", Texto(s));
    }

    [Fact]
    public void MatriculaDaLivroFolhaTermo()
    {
        // matrícula de casamento (tipo de livro 2): livro 152, folha 87, termo 45678
        var d30 = "123456" + "01" + "55" + "2011" + "2" + "00152" + "087" + "0045678";
        var matricula = CertidaoInteiroTeor.Core.Services.Matricula.ComDigitosVerificadores(d30);
        var doc = $"Comunicação de casamento de FULANO DE TAL e BELTRANA DE TAL. Matrícula: {matricula}";
        var s = ExtratorComunicado.Extrair(doc, Modelos, Hoje);
        Assert.Equal("Casamento", s.Modelo);
        Assert.Equal("152 B", s.Campos["Livro"]);
        Assert.Equal("87", s.Campos["Folha"]);
        Assert.Equal("45678", s.Campos["Termo"]);
    }

    [Fact]
    public void MandadoDeDivorcio_DaAmostra()
    {
        var s = ExtratorComunicado.Extrair(Amostra("1-completo.txt"), Modelos, Hoje);
        Assert.Equal("Divórcio", s.Modelo);
        Assert.Equal("JOÃO CARLOS DA SILVA", s.Campos["Cônjuge 1"]);
        Assert.Equal("MARIA APARECIDA SOUZA DA SILVA", s.Campos["Cônjuge 2"]);
        Assert.Equal("voltando a contraente a assinar o nome de solteira", s.Campos["Nomes"]);
        Assert.Equal("MARIA APARECIDA SOUZA", s.Campos["Nome que passou a assinar"]);
        Assert.Equal("45 B", s.Campos["Livro"]);
        Assert.Equal("120", s.Campos["Folha"]);
        Assert.Equal("15432", s.Campos["Termo"]);
        Assert.Equal("deste cartório", s.Campos["Cartório"]); // Betim é este cartório
    }

    [Fact]
    public void DadosDaConferencia_TemPreferencia()
    {
        var s = ExtratorComunicado.Extrair(Amostra("1-completo.txt"), Modelos, Hoje, new DadosMandado
        {
            Partes = ["JOÃO CARLOS DA SILVA", "MARIA APARECIDA SOUZA DA SILVA"],
            NomesSolteiro = ["MARIA APARECIDA SOUZA"],
            Quem = "ela", Livro = "B-45", Folha = "120", Termo = "15432", Cartorio = "Betim",
        });
        Assert.Equal("45 B", s.Campos["Livro"]);
        Assert.Equal("Betim", s.Campos["Cartório"]);
        Assert.Equal("MARIA APARECIDA SOUZA", s.Campos["Nome que passou a assinar"]);
    }

    [Fact]
    public void DadosDaConferencia_ComDefeitos_SaoCorrigidos()
    {
        // OCR cortou o primeiro nome e o termo veio com ponto
        var s = ExtratorComunicado.Extrair(Amostra("1-completo.txt"), Modelos, Hoje, new DadosMandado
        {
            Partes = ["CARLOS DA SILVA", "MARIA APARECIDA SOUZA DA SILVA"], Termo = "15.432",
        });
        Assert.Equal("JOÃO CARLOS DA SILVA", s.Campos["Cônjuge 1"]);
        Assert.Equal("15432", s.Campos["Termo"]);

        // a Conferência devolveu o curador nos dois lugares
        var i = ExtratorComunicado.Extrair(Amostra("int-2-mandado.txt"), Modelos, Hoje, new DadosMandado
        {
            Curador = "CARLOS ALBERTO MOURA", Interditado = "CARLOS ALBERTO MOURA",
        });
        Assert.Equal("PAULO MOURA", i.Campos["Interditado(a)"]);
        Assert.Equal("CARLOS ALBERTO MOURA", i.Campos["Curador(a)"]);
    }

    [Fact]
    public void MandadoDeInterdicao_DaAmostra()
    {
        var s = ExtratorComunicado.Extrair(Amostra("int-2-mandado.txt"), Modelos, Hoje);
        Assert.Equal("Interdição", s.Modelo);
        Assert.Equal("PAULO MOURA", s.Campos["Interditado(a)"]);
        Assert.Equal("CARLOS ALBERTO MOURA", s.Campos["Curador(a)"]);
        Assert.Equal("foi nomeado curador", s.Campos["Nomeação"]);
        Assert.Equal("02/03/2025", s.Campos["Data da sentença"]);
    }

    [Fact]
    public void Cpf()
    {
        const string doc = "Requerimento de averbação do CPF nos termos do Provimento nº 63/2017. CPF: 529.982.247-25. Data: 28/02/2025.";
        var s = ExtratorComunicado.Extrair(doc, Modelos, Hoje);
        Assert.Equal("CPF (Provimento 63/2017)", s.Modelo);
        Assert.Equal("Em 28/02/2025, nos termos do provimento nº 63/2017 do CNJ, averbo o CPF nº 529 982 247-25, à margem do termo do nascimento.", Texto(s));
    }

    [Fact]
    public void DocumentoSemTipoConhecido_ViraTextoLivre()
    {
        var s = ExtratorComunicado.Extrair("Ofício nº 12/2026 – pedido de informações.", Modelos, Hoje);
        Assert.Equal("Texto livre", s.Modelo);
    }

    [Theory]
    [InlineData("B-45", "45 B")]
    [InlineData("31 B-AUX", "31 B-AUX")]
    [InlineData("B-AUX 31", "31 B-AUX")]
    [InlineData("235 C", "235 C")]
    [InlineData("20E", "20 E")]
    [InlineData("0152", "152")]
    public void FormatarLivro(string entrada, string esperado) => Assert.Equal(esperado, ExtratorComunicado.FormatarLivro(entrada));

    [Fact]
    public void Faltando_ListaOsCamposObrigatoriosVazios()
    {
        var s = ExtratorComunicado.Extrair("COMUNICAÇÃO DE ÓBITO de JOSÉ DA SILVA SANTOS", Modelos, Hoje);
        var faltando = s.Faltando(Modelos.Single(m => m.Nome == s.Modelo));
        Assert.Contains("Data do óbito", faltando);
        Assert.Contains("Livro", faltando);
        Assert.DoesNotContain("Falecido(a)", faltando);
    }
}
