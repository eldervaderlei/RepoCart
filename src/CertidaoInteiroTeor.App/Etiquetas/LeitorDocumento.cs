using System.IO;
using CertidaoInteiroTeor.Core.Etiquetas;
using ConferenciaMandado;

namespace CertidaoInteiroTeor.App.Etiquetas;

/// <summary>
/// Lê um PDF (ou foto) e sugere o comunicado. Usa a mesma leitura da Conferência de Mandados:
/// texto digital do PDF e, nas páginas escaneadas, o OCR do próprio Windows. Nada sai do computador.
/// </summary>
internal static class LeitorDocumento
{
    public static bool Aceita(string caminho) => Leitura.Aceita(caminho);

    public static async Task<string> LerTextoAsync(string caminho)
    {
        var nome = Path.GetFileName(caminho);
        if (Leitura.EhImagem(caminho))
        {
            var foto = new Pagina { Arquivo = nome, Caminho = caminho, EhImagem = true, Numero = 1, Total = 1, Escaneada = true };
            await OcrWindows.LerImagem(foto);
            return foto.Texto;
        }
        var paginas = await Task.Run(() => Leitura.LerPdf(caminho, nome));
        var escaneadas = paginas.Where(p => p.Escaneada).ToArray();
        if (escaneadas.Length > 0)
        {
            try { await OcrWindows.LerPaginasPdf(caminho, escaneadas, null); }
            catch (Exception) when (paginas.Any(p => !p.Escaneada)) { /* fica com o texto digital que houver */ }
        }
        return Leitura.Juntar(paginas);
    }

    /// <summary>
    /// Uma sugestão por comunicado do arquivo: o PDF de "Impressão em Lote" da CRC traz várias comunicações;
    /// os outros documentos dão uma só.
    /// </summary>
    public static async Task<IReadOnlyList<SugestaoComunicado>> SugerirTodasAsync(string caminho, IReadOnlyList<ModeloComunicado> modelos)
    {
        var texto = await LerTextoAsync(caminho);
        if (Leitura.LetrasUteis(texto) < 20)
            throw new InvalidOperationException("Não consegui ler texto neste arquivo. Se for foto ou PDF escaneado, confira se está nítido.");

        if (ExtratorComunicado.SepararComunicacoes(texto).Count > 1 || ExtratorComunicado.LerCrc(texto) is not null)
            return ExtratorComunicado.ExtrairTodos(texto, modelos, DateTime.Today);
        return [await SugerirAsync(texto, modelos)];
    }

    private static async Task<SugestaoComunicado> SugerirAsync(string texto, IReadOnlyList<ModeloComunicado> modelos)
    {
        var previa = ExtratorComunicado.Extrair(texto, modelos, DateTime.Today);
        DadosMandado? mandado = null;
        // Mandados de divórcio e interdição: o motor da Conferência acha melhor as partes, o nome e o livro do casamento
        try
        {
            if (previa.Modelo is "Divórcio" or "Separação judicial" or "Restabelecimento da sociedade conjugal" or "Nulidade do casamento")
            {
                var r = await Task.Run(() => Motor.Analisar("divorcio", texto));
                mandado = new DadosMandado
                {
                    Partes = r.Partes, NomesSolteiro = r.NomesSolteiro, Quem = r.Quem ?? "",
                    Livro = r.Livro ?? "", Folha = r.Folha ?? "", Termo = r.Termo ?? "",
                    Cartorio = string.IsNullOrEmpty(r.Cartorio) ? "" : r.Cartorio.Equals("Betim", StringComparison.OrdinalIgnoreCase) ? "deste cartório" : r.Cartorio + ", MG",
                    Processo = r.Processo ?? "", Bens = r.Bens ?? "",
                };
            }
            else if (previa.Modelo is "Interdição" or "Substituição de curador")
            {
                var r = await Task.Run(() => Motor.Analisar("interdicao", texto));
                string Extra(string rotulo) => r.Extras.FirstOrDefault(e => e.Rotulo == rotulo && e.Achou)?.Valor?.ToUpperInvariant() ?? "";
                mandado = new DadosMandado { Curador = Extra("Curador(a)"), Interditado = Extra("Interditado(a)"), Processo = r.Processo ?? "" };
            }
        }
        catch (Exception) { /* sem o motor, fica o que o extrator achou sozinho */ }

        return mandado is null ? previa : ExtratorComunicado.Extrair(texto, modelos, DateTime.Today, mandado);
    }
}
