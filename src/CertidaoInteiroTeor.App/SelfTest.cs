using System.IO;
using CertidaoInteiroTeor.Core.Ocr;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.App;

/// <summary>Verificação rápida do executável publicado (usada no CI). Retorna 0 se tudo funcionar.</summary>
internal static class SelfTest
{
    public static int Executar(string? pdf = null)
    {
        try
        {
            // Imagem + OCR de ponta a ponta na página de demonstração (dados fictícios).
            var imagem = new ImagePreprocessor().Preparar(Recursos.PaginaDemo(), "demo.jpg", 3200);
            OcrRuntime.Inicializar();
            using var ocr = new LeitorHibrido();
            var lido = TermoTextBuilder.Montar(ocr.Ler(imagem), null, 45, filtrarColunaPrincipal: true);
            if (lido.Termo != "21345" || !lido.Corpo.Contains("ASEVEDO")) return 2;

            using (var ms = new MemoryStream())
            {
                DocxExporter.Exportar(ms, new DadosCertidao(TipoCertidao.Casamento, [new PessoaCertidao("Teste", "")],
                    "", DateTime.Today, TextFormatter.MontarCertidao("A", lido.Corpo, "F", true)));
                if (ms.Length == 0) return 3;
            }

            if (TextFormatter.RemoverBarras("166 / , Inga // Ela") != "166, Inga Ela") return 4;

            // Qualidade da foto: avaliar, melhorar e cortar (operações de imagem no Windows)
            if (!MelhoriaImagem.Avaliar(imagem).Boa && MelhoriaImagem.Avaliar(imagem).Tremida) return 8;
            if (MelhoriaImagem.Melhorar(imagem).Jpeg.Length == 0) return 9;
            _ = MelhoriaImagem.CortarEEndireitar(imagem);

            // Conferência de Mandados: motor de regras (JavaScript) embutido funcionando
            var conf = ConferenciaMandado.Motor.Analisar("divorcio",
                "MANDADO DE AVERBAÇÃO. A presente sentença servirá como mandado. Transitou em julgado em 10/01/2025.");
            if (conf.Itens.Count != 4) return 5;

            // Etiquetas: modelo do comunicado, folha para a impressora (WPF) e arquivo do Word
            var casamento = Core.Etiquetas.ModeloComunicado.Padrao.First(m => m.Nome == "Casamento");
            var etiqueta = casamento.Montar(new Dictionary<string, string>
            {
                ["Data do casamento"] = "26092026", ["Registrado(a)"] = "A", ["Cônjuge"] = "B",
                ["Livro"] = "1", ["Folha"] = "2", ["Termo"] = "3", ["Data do comunicado"] = "01/01/2026",
            });
            if (!Core.Etiquetas.Marcacao.TextoSimples(etiqueta).StartsWith("Em 26/09/2026, A casou-se com: B")) return 10;
            if (Etiquetas.ImpressaoEtiquetas.MontarDocumento([etiqueta, etiqueta], 0, new()).Pages.Count != 1) return 11;
            using (var ms = new MemoryStream())
            {
                Core.Etiquetas.DocxEtiquetas.Exportar(ms, [etiqueta]);
                if (ms.Length == 0) return 12;
            }

            // PDF na Certidão de Inteiro Teor: cada página vira imagem e passa pelo tratamento das fotos
            if (pdf is not null)
            {
                var pasta = Path.Combine(Path.GetTempPath(), "CartorioSuite-autoteste");
                var paginas = Task.Run(() => Services.PdfParaImagens.RenderizarAsync(pdf, pasta)).GetAwaiter().GetResult();
                if (paginas.Count == 0) return 6;
                var primeira = new ImagePreprocessor().Preparar(paginas[0], 3200);
                if (primeira.Largura < 1000) return 7;
                Directory.Delete(pasta, true);
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}

internal static class Recursos
{
    public static byte[] PaginaDemo()
    {
        using var s = typeof(Recursos).Assembly.GetManifestResourceStream("demo.pagina.jpg")!;
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }
}
