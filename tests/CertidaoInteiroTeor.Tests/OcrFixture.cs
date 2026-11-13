using CertidaoInteiroTeor.Core.Ocr;

namespace CertidaoInteiroTeor.Tests;

/// <summary>
/// No Windows usa as DLLs embutidas. No Linux (CI/desenvolvimento) usa a libtesseract do sistema
/// (pacotes tesseract-ocr e libleptonica-dev), com os nomes que a biblioteca .NET procura.
/// </summary>
public static class OcrFixture
{
    private static readonly Lazy<bool> Pronto = new(() =>
    {
        var basePasta = Path.Combine(Path.GetTempPath(), "cit-ocr-testes");
        if (OperatingSystem.IsWindows())
        {
            OcrRuntime.Inicializar(basePasta);
            return true;
        }

        var x64 = Path.Combine(basePasta, "linux-native", "x64");
        Directory.CreateDirectory(x64);
        var lept = new[] { "/usr/lib/x86_64-linux-gnu/libleptonica.so.6", "/usr/lib/x86_64-linux-gnu/liblept.so.5" }.FirstOrDefault(File.Exists);
        var tess = "/usr/lib/x86_64-linux-gnu/libtesseract.so.5";
        if (lept is null || !File.Exists(tess)) return false;
        // A biblioteca .NET do Tesseract procura "libdl" sem versão; no glibc recente só existe libdl.so.2.
        var libdl = new[] { "/lib/x86_64-linux-gnu/libdl.so.2", "/usr/lib/x86_64-linux-gnu/libdl.so.2" }.FirstOrDefault(File.Exists);
        if (libdl is not null && !File.Exists(Path.Combine(AppContext.BaseDirectory, "libdl.so")))
            Vincular(Path.Combine(AppContext.BaseDirectory, "libdl.so"), libdl);
        Vincular(Path.Combine(x64, "libleptonica-1.82.0.so"), lept);
        Vincular(Path.Combine(x64, "libtesseract50.so"), tess);
        OcrRuntime.Inicializar(basePasta, Path.Combine(basePasta, "linux-native"));
        return true;
    });

    public static bool Disponivel => Pronto.Value;

    private static void Vincular(string link, string alvo)
    {
        if (File.Exists(link)) File.Delete(link);
        File.CreateSymbolicLink(link, alvo);
    }
}
