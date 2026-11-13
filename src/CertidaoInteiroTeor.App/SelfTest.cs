using System.IO;
using CertidaoInteiroTeor.Core.Ocr;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.App;

/// <summary>Verificação rápida do executável publicado (usada no CI). Retorna 0 se tudo funcionar.</summary>
internal static class SelfTest
{
    public static int Executar()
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

            // Conferência de Mandados: motor de regras (JavaScript) embutido funcionando
            var conf = ConferenciaMandado.Motor.Analisar("divorcio",
                "MANDADO DE AVERBAÇÃO. A presente sentença servirá como mandado. Transitou em julgado em 10/01/2025.");
            if (conf.Itens.Count != 4) return 5;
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
