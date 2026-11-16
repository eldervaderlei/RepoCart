using System.Text.Encodings.Web;
using System.Text.Json;
using CertidaoInteiroTeor.Core.Models;

namespace CertidaoInteiroTeor.Core.Services;

/// <summary>Lê e grava %APPDATA%\CertidaoInteiroTeor\config.json.</summary>
public sealed class ConfigService
{
    private static readonly JsonSerializerOptions Opcoes = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // mantém acentos legíveis no arquivo
    };

    public string Pasta { get; }
    public string CaminhoArquivo => Path.Combine(Pasta, "config.json");

    public ConfigService(string? pasta = null)
    {
        Pasta = pasta ?? PastaPadrao();
    }

    public static string PastaPadrao() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CertidaoInteiroTeor");

    public AppConfig Carregar()
    {
        try
        {
            if (!File.Exists(CaminhoArquivo)) return new AppConfig();
            var json = File.ReadAllText(CaminhoArquivo);
            var config = JsonSerializer.Deserialize<AppConfig>(json, Opcoes) ?? new AppConfig();
            config.ConfiancaMinima = Math.Clamp(config.ConfiancaMinima, 0, 95);
            // 3200 era o padrão antigo (reduzia as fotos de celular): passa para a qualidade máxima.
            if (config.LadoMaximoImagem is < 1000 or > 8000 or 3200) config.LadoMaximoImagem = AppConfig.LadoMaximoImagemPadrao;
            return config;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Arquivo corrompido ou inacessível: volta para os padrões sem derrubar o app.
            return new AppConfig();
        }
    }

    public void Salvar(AppConfig config)
    {
        Directory.CreateDirectory(Pasta);
        var temporario = CaminhoArquivo + ".tmp";
        File.WriteAllText(temporario, JsonSerializer.Serialize(config, Opcoes));
        File.Move(temporario, CaminhoArquivo, overwrite: true);
    }
}
