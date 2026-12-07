using CertidaoInteiroTeor.Core.Etiquetas;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace CertidaoInteiroTeor.Tests;

public class EtiquetasTests
{
    private static ModeloComunicado Modelo(string nome) => ModeloComunicado.Padrao.Single(m => m.Nome == nome);

    private static string Montar(string modelo, params (string Campo, string Valor)[] valores)
    {
        var m = Modelo(modelo);
        foreach (var (campo, _) in valores)
            Assert.Contains(m.Campos, c => c.Nome == campo); // o teste não pode usar campo que não existe
        return Marcacao.Escrever(m.Montar(valores.ToDictionary(v => v.Campo, v => v.Valor)));
    }

    [Fact]
    public void Casamento_IgualAoModeloDoCartorio()
    {
        var texto = Montar("Casamento",
            ("Data do casamento", "26092026"), ("Registrado(a)", "JUAREZ RODRIGUES DE SOUZA MENESES JUNIO"),
            ("Cônjuge", "JOYCE CALISTO DUARTE"), ("Livro", "31 B-AUX"), ("Folha", "97"), ("Termo", "11653"),
            ("Cartório", "Divinópolis, MG"), ("Data do registro", "28/09/2026"), ("Data do comunicado", "05/10/2026"));
        Assert.Equal("Em 26/09/2026, **JUAREZ RODRIGUES DE SOUZA MENESES JUNIO** casou-se com: **JOYCE CALISTO DUARTE**, " +
                     "sem alteração nos nomes, conforme L: 31 B-AUX F: 97 T: 11653 do Cartório de Divinópolis, MG, registrado aos 28/09/2026. **05/10/2026**", texto);
    }

    [Fact]
    public void Casamento_ComNovoNome_DesteCartorio_SemDataDeRegistro()
    {
        var texto = Montar("Casamento",
            ("Data do casamento", "11/11/2026"), ("Registrado(a)", "DANILO HENRIQUE BORGES"), ("Cônjuge", "YASMIN CARVALHO PRATA"),
            ("Contraente passou a assinar", "YASMIN CARVALHO PRATA BORGES"), ("Livro", "238 B"), ("Folha", "215"), ("Termo", "73869"),
            ("Data do comunicado", "11/11/2026"));
        Assert.Equal("Em 11/11/2026, **DANILO HENRIQUE BORGES** casou-se com: **YASMIN CARVALHO PRATA**, passando a contraente a assinar: " +
                     "**YASMIN CARVALHO PRATA BORGES**, conforme L: 238 B F: 215 T: 73869 deste cartório. **11/11/2026**", texto);
    }

    [Fact]
    public void ObitoRegistrado()
    {
        var texto = Montar("Óbito – foi registrado o óbito de…",
            ("Data do registro", "10/11/2026"), ("Falecido(a)", "JOSE NONATO ANDRADE"), ("Data do óbito", "10/11/2026"),
            ("Livro", "235 C"), ("Folha", "211"), ("Termo", "84722"), ("Data do comunicado", "11/11/2026"));
        Assert.Equal("Aos 10/11/2026, foi registrado o óbito de **JOSE NONATO ANDRADE**, ocorrido em 10/11/2026 conforme: " +
                     "**L: 235 C F: 211 T: 84722** deste cartório. **11/11/2026**", texto);
    }

    [Fact]
    public void ObitoFaleceu_SemNome_UsaORegistrado()
    {
        var texto = Montar("Óbito – faleceu aos…",
            ("Data do óbito", "17/10/2026"), ("Livro", "235 C"), ("Folha", "41"), ("Termo", "84552"), ("Data do comunicado", "19/10/2026"));
        Assert.Equal("O registrado faleceu aos 17/10/2026 conforme: L: 235 C F: 41 T: 84552 deste cartório. **19/10/2026**", texto);

        var comNome = Montar("Óbito – faleceu aos…",
            ("Falecido(a)", "VANDICO GOMES DO PRADO"), ("Data do óbito", "26/06/2026"), ("Livro", "512 C"), ("Folha", "122"),
            ("Termo", "181153"), ("Cartório", "Belo Horizonte, MG"), ("Data do comunicado", "11/11/2026"));
        Assert.Equal("**VANDICO GOMES DO PRADO**, faleceu aos 26/06/2026 conforme: L: 512 C F: 122 T: 181153 do Cartório de Belo Horizonte, MG. **11/11/2026**", comNome);
    }

    [Fact]
    public void Cpf_FormatadoComoNoModelo()
    {
        var texto = Montar("CPF (Provimento 63/2017)",
            ("Data", "28/02/2025"), ("CPF", "171.271.966-13"), ("Nº de controle", "C-1754/25"));
        Assert.Equal("Em 28/02/2025, nos termos do provimento nº 63/2017 do CNJ, averbo o CPF nº 171 271 966-13, à margem do termo do nascimento. C-1754/25", texto);
    }

    [Fact]
    public void Divorcio_VoltandoAoNomeDeSolteira()
    {
        var texto = Montar("Divórcio",
            ("Data da averbação", "21/07/2026"), ("Cônjuge 1", "KEILA MARIA DAS MERCES VITORINO"), ("Cônjuge 2", "ÁVILA ISMAEL VITORINO"),
            ("Nomes", "voltando a contraente a assinar o nome de solteira"), ("Nome que passou a assinar", "KEILA MARIA DAS MERCES"),
            ("Livro", "140 B"), ("Folha", "90"), ("Termo", "44344"), ("Data do comunicado", "23/07/2026"));
        Assert.Equal("Aos **21/07/2026**, foi averbado à margem do termo de casamento o Divórcio do casal: **KEILA MARIA DAS MERCES VITORINO e ÁVILA ISMAEL VITORINO,** " +
                     "voltando a contraente a assinar o nome de solteira, ou seja: **KEILA MARIA DAS MERCES**, conforme L: 140 B F: 90 T: 44344 deste cartório. **23/07/2026**", texto);
    }

    [Fact]
    public void CampoObrigatorioVazio_MostraLacuna()
    {
        var texto = Montar("Identificação do termo (Nas – L F T)", ("Livro", "57"), ("Folha", "70"), ("Nome", "MERCÊS FERNANDES"));
        Assert.Equal("**Nas – L: 57 F: 70 T: ____ – MERCÊS FERNANDES**", texto);
    }

    [Fact]
    public void TodosOsModelos_TemCampos_EMontamSemSobras()
    {
        foreach (var modelo in ModeloComunicado.Padrao)
        {
            Assert.NotEmpty(modelo.Campos);
            var valores = modelo.Campos.ToDictionary(c => c.Nome, c => c.Tipo switch
            {
                TipoCampo.Data => "01/02/2026",
                TipoCampo.Cpf => "12345678909",
                TipoCampo.Cartorio => "",
                _ => c.Opcoes.Count > 0 ? c.Opcoes[0] : "X",
            });
            var texto = Marcacao.Escrever(modelo.Montar(valores));
            Assert.DoesNotContain("____", texto);
            Assert.DoesNotContain("{", texto);
            Assert.DoesNotContain("[", texto);
            Assert.DoesNotContain("||", texto);
            Assert.DoesNotContain("  ", texto);
            // com tudo vazio também não pode quebrar
            _ = modelo.Montar(new Dictionary<string, string>());
        }
    }

    [Theory]
    [InlineData("26092026", "26/09/2026")]
    [InlineData("5/3/26", "05/03/2026")]
    [InlineData("05.03.2026", "05/03/2026")]
    [InlineData("março de 2026", "março de 2026")]
    public void FormatarData(string entrada, string esperado) => Assert.Equal(esperado, ModeloComunicado.FormatarData(entrada));

    [Theory]
    [InlineData("", "deste cartório")]
    [InlineData("Belo Horizonte, MG", "do Cartório de Belo Horizonte, MG")]
    [InlineData("do Cartório do Barreiro, Belo Horizonte, MG", "do Cartório do Barreiro, Belo Horizonte, MG")]
    [InlineData("Cartório de Igarapé, MG", "do Cartório de Igarapé, MG")]
    public void FraseCartorio(string entrada, string esperado) => Assert.Equal(esperado, ModeloComunicado.FraseCartorio(entrada));

    [Fact]
    public void Marcacao_IdaEVolta()
    {
        var trechos = Marcacao.Ler("Em 01/01/2026, **FULANO** casou-se com: **BELTRANA**.");
        Assert.Equal(5, trechos.Count);
        Assert.True(trechos[1].Negrito);
        Assert.Equal("Em 01/01/2026, **FULANO** casou-se com: **BELTRANA**.", Marcacao.Escrever(trechos));
    }

    [Fact]
    public void ModeloProprio_SubstituiOPadraoDeMesmoNome_ENovoFicaAntesDoTextoLivre()
    {
        var lista = ModeloComunicado.Combinar([
            new ModeloSalvo { Nome = "Casamento", Texto = "Casou: **{Nome}**" },
            new ModeloSalvo { Nome = "Meu modelo", Texto = "Teste {Campo}" },
        ]);
        Assert.Equal(ModeloComunicado.Padrao.Count + 1, lista.Count);
        Assert.Equal("Casou: **{Nome}**", lista.Single(m => m.Nome == "Casamento").Texto);
        Assert.Equal("Meu modelo", lista[^2].Nome);
        Assert.Equal("Texto livre", lista[^1].Nome);
    }

    [Fact]
    public void Docx_TemOMesmoLayoutDoModelo()
    {
        using var ms = new MemoryStream();
        DocxEtiquetas.Exportar(ms, [Marcacao.Ler("Primeira **NEGRITO**"), Marcacao.Ler("Segunda")]);
        ms.Position = 0;
        using var doc = WordprocessingDocument.Open(ms, false);
        var corpo = doc.MainDocumentPart!.Document.Body!;
        var paragrafos = corpo.Elements<Paragraph>().ToList();
        Assert.Equal(2, paragrafos.Count);
        Assert.Equal(JustificationValues.Both, paragrafos[0].ParagraphProperties!.Justification!.Val!.Value);
        var runs = paragrafos[0].Elements<Run>().ToList();
        Assert.Null(runs[0].RunProperties!.Bold);
        Assert.NotNull(runs[1].RunProperties!.Bold);
        Assert.Equal("16", runs[1].RunProperties!.FontSize!.Val!.Value);
        Assert.Equal("Arial", runs[1].RunProperties!.RunFonts!.Ascii!.Value);
        var margem = corpo.GetFirstChild<SectionProperties>()!.GetFirstChild<PageMargin>()!;
        Assert.Equal(3915u, margem.Left!.Value);
        Assert.Equal(4818u, margem.Right!.Value);
        Assert.Equal(426, margem.Top!.Value);
    }

    [Fact]
    public void Config_SalvaECarrega()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "etiquetas-teste-" + Guid.NewGuid().ToString("N"));
        try
        {
            var servico = new EtiquetasConfigService(pasta);
            var cfg = new EtiquetasConfig { Impressora = @"\\RECEPCAO\HP", InicioMm = 35, Folha = ["**A** b"] };
            cfg.Ajustes["HP"] = new AjusteImpressora { DireitaMm = 1.5, AbaixoMm = -2 };
            cfg.Modelos.Add(new ModeloSalvo { Nome = "X", Texto = "{Y}" });
            servico.Salvar(cfg);

            var lido = servico.Carregar();
            Assert.Equal(@"\\RECEPCAO\HP", lido.Impressora);
            Assert.Equal(35, lido.InicioMm);
            Assert.Equal(-2, lido.Ajuste("hp").AbaixoMm); // nome da impressora sem diferenciar maiúsculas
            Assert.Equal("**A** b", Assert.Single(lido.Folha));
            Assert.Equal("{Y}", Assert.Single(lido.Modelos).Texto);
        }
        finally
        {
            if (Directory.Exists(pasta)) Directory.Delete(pasta, true);
        }
    }
}
