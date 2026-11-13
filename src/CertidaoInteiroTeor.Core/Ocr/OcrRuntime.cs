using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CertidaoInteiroTeor.Core.Errors;

namespace CertidaoInteiroTeor.Core.Ocr;

/// <summary>
/// Extrai o motor Tesseract e o idioma português (embutidos na DLL) para
/// %LOCALAPPDATA%\CertidaoInteiroTeor\ocr\&lt;versão&gt;\ e prepara o carregamento das DLLs nativas.
/// Esses arquivos não contêm nenhum dado de certidão.
/// </summary>
public static class OcrRuntime
{
    private const string PrefixoNativo = "ocr.native.";
    private const string RecursoIdioma = "ocr.tessdata.por.traineddata";
    private static readonly object Trava = new();
    private const string PrefixoPaddle = "ocr.paddle.";
    private static string? _pastaTessdata;
    private static string? _pastaPaddle;

    /// <summary>Pasta com os modelos ONNX do PaddleOCR.</summary>
    public static string PastaModelosPaddle => _pastaPaddle ?? throw new InvalidOperationException("OCR não inicializado.");

    /// <summary>Pasta com o por.traineddata (pronta para o TesseractEngine).</summary>
    public static string PastaTessdata => _pastaTessdata ?? throw new InvalidOperationException("OCR não inicializado.");

    /// <summary>
    /// Inicializa o OCR. <paramref name="pastaNativaExterna"/> permite usar bibliotecas do sistema
    /// (Linux, nos testes) em vez das DLLs embutidas para Windows.
    /// </summary>
    public static void Inicializar(string? pastaBase = null, string? pastaNativaExterna = null)
    {
        lock (Trava)
        {
            if (_pastaTessdata is not null) return;
            try
            {
                var asm = typeof(OcrRuntime).Assembly;
                pastaBase ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CertidaoInteiroTeor", "ocr");
                var raiz = Path.Combine(pastaBase, Impressao(asm));
                var tessdata = Path.Combine(raiz, "tessdata");
                var x64 = Path.Combine(raiz, "x64");
                Directory.CreateDirectory(tessdata);
                Directory.CreateDirectory(x64);

                Extrair(asm, RecursoIdioma, Path.Combine(tessdata, "por.traineddata"));

                var paddle = Path.Combine(raiz, "paddle");
                Directory.CreateDirectory(paddle);
                foreach (var nome in asm.GetManifestResourceNames().Where(n => n.StartsWith(PrefixoPaddle, StringComparison.Ordinal)))
                    Extrair(asm, nome, Path.Combine(paddle, nome[PrefixoPaddle.Length..]));
                _pastaPaddle = paddle;

                if (pastaNativaExterna is not null)
                {
                    Tesseract.TesseractEnviornment.CustomSearchPath = pastaNativaExterna;
                }
                else if (OperatingSystem.IsWindows())
                {
                    foreach (var nome in asm.GetManifestResourceNames().Where(n => n.StartsWith(PrefixoNativo, StringComparison.Ordinal)))
                        Extrair(asm, nome, Path.Combine(x64, nome[PrefixoNativo.Length..]));

                    // Faz o Windows achar o runtime do Visual C++ ao lado do tesseract50.dll.
                    SetDllDirectory(x64);
                    Tesseract.TesseractEnviornment.CustomSearchPath = raiz;
                }

                _pastaTessdata = tessdata;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new CertidaoException(CertidaoErrorKind.OcrIndisponivel,
                    "Não foi possível preparar o leitor de texto (OCR) nesta máquina: " + ex.Message, ex);
            }
        }
    }

    /// <summary>Pasta por versão do conteúdo embutido: atualizações do programa não reaproveitam arquivos antigos.</summary>
    private static string Impressao(Assembly asm)
    {
        using var sha = SHA256.Create();
        foreach (var nome in asm.GetManifestResourceNames().Where(n => n.StartsWith("ocr.", StringComparison.Ordinal)).Order())
        {
            using var s = asm.GetManifestResourceStream(nome)!;
            var bytesNome = System.Text.Encoding.UTF8.GetBytes(nome + ":" + s.Length);
            sha.TransformBlock(bytesNome, 0, bytesNome.Length, null, 0);
        }
        sha.TransformFinalBlock([], 0, 0);
        return Convert.ToHexString(sha.Hash!)[..12].ToLowerInvariant();
    }

    private static void Extrair(Assembly asm, string recurso, string destino)
    {
        using var origem = asm.GetManifestResourceStream(recurso)
            ?? throw new FileNotFoundException("Recurso do OCR ausente no programa: " + recurso);
        if (File.Exists(destino) && new FileInfo(destino).Length == origem.Length) return;

        var temporario = destino + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        using (var arquivo = File.Create(temporario)) origem.CopyTo(arquivo);
        File.Move(temporario, destino, overwrite: true);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetDllDirectory(string lpPathName);
}
