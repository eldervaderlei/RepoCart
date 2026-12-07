using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace CertidaoInteiroTeor.Core.Services;

/// <summary>
/// Guarda a chave de um serviço online (OpenAI/ChatGPT, Google Gemini ou Anthropic/Claude) criptografada com DPAPI (escopo do usuário do Windows):
/// só o mesmo usuário, no mesmo computador, consegue ler.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ApiKeyStore
{
    private readonly byte[] _entropia;
    private readonly string _caminho;

    /// <param name="servico">"openai", "gemini" ou "anthropic": cada serviço tem a sua chave.</param>
    public ApiKeyStore(string servico, string? pasta = null)
    {
        _entropia = Encoding.UTF8.GetBytes($"CertidaoInteiroTeor.{servico}.v1");
        _caminho = Path.Combine(pasta ?? ConfigService.PastaPadrao(), $"{servico}.key");
    }

    public static ApiKeyStore OpenAi() => new("openai");
    public static ApiKeyStore Gemini() => new("gemini");
    public static ApiKeyStore Claude() => new("anthropic");
    /// <summary>Token de leitura do GitHub, só para baixar atualizações se o repositório for privado.</summary>
    public static ApiKeyStore GitHub() => new("github");

    public bool PossuiChave => File.Exists(_caminho);

    public void Salvar(string chave)
    {
        chave = chave.Trim();
        if (chave.Length == 0) { Remover(); return; }
        var protegido = ProtectedData.Protect(Encoding.UTF8.GetBytes(chave), _entropia, DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(_caminho)!);
        File.WriteAllBytes(_caminho, protegido);
    }

    public string? Carregar()
    {
        try
        {
            if (!File.Exists(_caminho)) return null;
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(_caminho), _entropia, DataProtectionScope.CurrentUser));
        }
        catch (CryptographicException)
        {
            return null; // arquivo de outro usuário/computador ou corrompido
        }
    }

    public void Remover()
    {
        if (File.Exists(_caminho)) File.Delete(_caminho);
    }

    /// <summary>Mostra só o começo e o fim da chave.</summary>
    public static string Mascarar(string? chave) =>
        string.IsNullOrEmpty(chave) || chave.Length < 12 ? "••••" : $"{chave[..6]}…{chave[^4..]}";
}
