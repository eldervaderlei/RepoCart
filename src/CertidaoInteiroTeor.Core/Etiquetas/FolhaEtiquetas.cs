using System.Text.Encodings.Web;
using System.Text.Json;
using CertidaoInteiroTeor.Core.Services;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace CertidaoInteiroTeor.Core.Etiquetas;

/// <summary>
/// Medidas da folha de comunicados, iguais às do arquivo "comunicados_modelo" do cartório:
/// A4, coluna de 5,6 cm a 6,9 cm da borda esquerda, Arial 8 justificado, 10 pt entre um comunicado e outro.
/// </summary>
public static class LayoutEtiqueta
{
    public const double TwipsPorMm = 1440 / 25.4;

    // Valores do modelo, em twips (1/20 de ponto), como estão no Word
    public const int PaginaLarguraTw = 11906, PaginaAlturaTw = 16838;
    public const int MargemTopoTw = 426, MargemEsquerdaTw = 3915, MargemDireitaTw = 4818, MargemInferiorTw = 1417;
    public const int RecuoEsquerdoTw = 57;      // recuo do parágrafo
    public const int EspacoDepoisTw = 200;      // 10 pt depois de cada comunicado
    public const double Entrelinhas = 276 / 240.0; // 1,15
    public const double FontePt = 8;
    public const string Fonte = "Arial";

    public const int LarguraTextoTw = PaginaLarguraTw - MargemEsquerdaTw - MargemDireitaTw;

    public static double Mm(int twips) => twips / TwipsPorMm;
}

/// <summary>Ajuste fino de posição de uma impressora (cada uma puxa o papel de um jeito).</summary>
public sealed class AjusteImpressora
{
    /// <summary>Deslocamento para a direita, em mm (negativo = para a esquerda).</summary>
    public double DireitaMm { get; set; }
    /// <summary>Deslocamento para baixo, em mm (negativo = para cima).</summary>
    public double AbaixoMm { get; set; }
}

/// <summary>Preferências da aba Etiquetas, em %APPDATA%\CertidaoInteiroTeor\etiquetas.json.</summary>
public sealed class EtiquetasConfig
{
    public string? Impressora { get; set; }
    public Dictionary<string, AjusteImpressora> Ajustes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<ModeloSalvo> Modelos { get; set; } = [];
    /// <summary>Comunicados que estão na folha, esperando a impressão (marcação ** = negrito).</summary>
    public List<string> Folha { get; set; } = [];
    public string? UltimoModelo { get; set; }
    /// <summary>Onde começa o primeiro comunicado, em mm a partir do topo (para reaproveitar folha já usada).</summary>
    public double InicioMm { get; set; }

    public AjusteImpressora Ajuste(string? impressora) =>
        impressora is not null && Ajustes.TryGetValue(impressora, out var a) ? a : new AjusteImpressora();
}

public sealed class EtiquetasConfigService(string? pasta = null)
{
    private static readonly JsonSerializerOptions Opcoes = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string Pasta { get; } = pasta ?? ConfigService.PastaPadrao();
    public string CaminhoArquivo => Path.Combine(Pasta, "etiquetas.json");

    public EtiquetasConfig Carregar()
    {
        try
        {
            if (!File.Exists(CaminhoArquivo)) return new EtiquetasConfig();
            var cfg = JsonSerializer.Deserialize<EtiquetasConfig>(File.ReadAllText(CaminhoArquivo), Opcoes) ?? new EtiquetasConfig();
            cfg.Ajustes = new Dictionary<string, AjusteImpressora>(cfg.Ajustes ?? [], StringComparer.OrdinalIgnoreCase);
            cfg.Modelos ??= [];
            cfg.Folha ??= [];
            cfg.InicioMm = Math.Clamp(cfg.InicioMm, 0, 250);
            return cfg;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new EtiquetasConfig();
        }
    }

    public void Salvar(EtiquetasConfig config)
    {
        Directory.CreateDirectory(Pasta);
        var temporario = CaminhoArquivo + ".tmp";
        File.WriteAllText(temporario, JsonSerializer.Serialize(config, Opcoes));
        File.Move(temporario, CaminhoArquivo, overwrite: true);
    }
}

/// <summary>Gera o .docx com os comunicados no mesmo formato do arquivo modelo do cartório.</summary>
public static class DocxEtiquetas
{
    public static void Exportar(string caminho, IEnumerable<IReadOnlyList<Trecho>> etiquetas, double inicioMm = 0)
    {
        using var ms = new MemoryStream();
        Exportar(ms, etiquetas, inicioMm);
        File.WriteAllBytes(caminho, ms.ToArray());
    }

    public static void Exportar(Stream destino, IEnumerable<IReadOnlyList<Trecho>> etiquetas, double inicioMm = 0)
    {
        using var doc = WordprocessingDocument.Create(destino, WordprocessingDocumentType.Document, true);
        var main = doc.AddMainDocumentPart();
        var corpo = new Body();

        foreach (var etiqueta in etiquetas)
        {
            var p = new Paragraph(new ParagraphProperties(
                new SpacingBetweenLines { After = LayoutEtiqueta.EspacoDepoisTw.ToString(), Line = "276", LineRule = LineSpacingRuleValues.Auto },
                new Indentation { Left = LayoutEtiqueta.RecuoEsquerdoTw.ToString() },
                new Justification { Val = JustificationValues.Both }));
            foreach (var t in etiqueta)
            {
                var props = new RunProperties(new RunFonts { Ascii = LayoutEtiqueta.Fonte, HighAnsi = LayoutEtiqueta.Fonte, ComplexScript = LayoutEtiqueta.Fonte });
                if (t.Negrito) props.Append(new Bold(), new BoldComplexScript());
                props.Append(new FontSize { Val = "16" }, new FontSizeComplexScript { Val = "16" });
                p.Append(new Run(props, new Text(t.Texto) { Space = SpaceProcessingModeValues.Preserve }));
            }
            corpo.Append(p);
        }

        corpo.Append(new SectionProperties(
            new PageSize { Width = (UInt32Value)(uint)LayoutEtiqueta.PaginaLarguraTw, Height = (UInt32Value)(uint)LayoutEtiqueta.PaginaAlturaTw },
            new PageMargin
            {
                Top = LayoutEtiqueta.MargemTopoTw + (int)Math.Round(inicioMm * LayoutEtiqueta.TwipsPorMm),
                Bottom = LayoutEtiqueta.MargemInferiorTw,
                Left = (UInt32Value)(uint)LayoutEtiqueta.MargemEsquerdaTw,
                Right = (UInt32Value)(uint)LayoutEtiqueta.MargemDireitaTw,
                Header = 0, Footer = 0, Gutter = 0,
            }));
        main.Document = new Document(corpo);
        main.Document.Save();
    }
}
