using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Windows;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.App.Services;

/// <summary>
/// Troca o próprio CartorioSuite.exe por uma versão nova publicada no GitHub e abre o programa de novo.
/// O Windows deixa renomear um .exe em uso: o atual vira "CartorioSuite.exe.antigo" (apagado na
/// próxima abertura) e o baixado toma o lugar dele. As configurações ficam em %APPDATA% e não mudam.
/// </summary>
internal static class Atualizador
{
    public static Version VersaoAtual { get; } = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0);
    public static string VersaoTexto => $"{VersaoAtual.Major}.{VersaoAtual.Minor}.{Math.Max(VersaoAtual.Build, 0)}";

    private static string? Exe => Environment.ProcessPath;

    /// <summary>Só faz sentido atualizar o .exe publicado (não ao depurar).</summary>
    public static bool Disponivel => !Debugger.IsAttached && Exe is { } e && e.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

    public static Task<VersaoPublicada?> ProcurarAsync(string? token = null) =>
        new Atualizacoes().ProcurarAsync(VersaoAtual, token ?? ApiKeyStore.GitHub().Carregar());

    /// <summary>Apaga o .exe antigo que ficou da última atualização (espera o processo anterior terminar).</summary>
    public static void LimparVersaoAntiga()
    {
        if (Exe is not { } exe) return;
        _ = Task.Run(async () =>
        {
            for (var tentativa = 0; tentativa < 6; tentativa++)
            {
                try
                {
                    var pasta = Path.GetDirectoryName(exe)!;
                    var restantes = Directory.GetFiles(pasta, Path.GetFileName(exe) + "*.antigo");
                    foreach (var f in restantes) File.Delete(f);
                    return;
                }
                catch (Exception) { await Task.Delay(5000); }
            }
        });
    }

    /// <summary>Baixa, troca o .exe e reinicia o programa. Lança InvalidOperationException com mensagem para o usuário.</summary>
    public static async Task InstalarAsync(VersaoPublicada versao, IProgress<double>? progresso)
    {
        if (Exe is not { } exe) throw new InvalidOperationException("Não encontrei o arquivo do programa.");
        var pasta = Path.GetDirectoryName(exe)!;
        var novo = Path.Combine(pasta, Path.GetFileNameWithoutExtension(exe) + ".novo.exe");
        try
        {
            await new Atualizacoes().BaixarAsync(versao, novo, ApiKeyStore.GitHub().Carregar(), progresso);
        }
        catch (UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"Sem permissão para gravar na pasta “{pasta}”. Mova o CartorioSuite.exe para uma pasta sua " +
                                                $"(por exemplo, Documentos ou Área de Trabalho) e tente de novo, ou baixe a versão nova em {versao.Pagina}.");
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("A conexão caiu durante o download. Tente de novo.");
        }

        if (!Trocar(exe, novo)) TrocarDepoisDeFechar(exe, novo);
        Application.Current.Shutdown();
    }

    /// <summary>Renomeia o .exe em uso e põe o novo no lugar, já abrindo a versão nova.</summary>
    private static bool Trocar(string exe, string novo)
    {
        var antigo = exe + ".antigo";
        try
        {
            if (File.Exists(antigo))
            {
                try { File.Delete(antigo); }
                catch (Exception) { antigo = $"{exe}.{DateTime.Now:yyyyMMddHHmmss}.antigo"; }
            }
            File.Move(exe, antigo);
        }
        catch (Exception) { return false; }

        try
        {
            File.Move(novo, exe);
        }
        catch (Exception)
        {
            try { File.Move(antigo, exe); } catch (Exception) { /* fica o .antigo; o script abaixo resolve */ }
            return false;
        }
        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! });
        return true;
    }

    /// <summary>Plano B: um script espera o programa fechar, troca os arquivos e abre a versão nova.</summary>
    private static void TrocarDepoisDeFechar(string exe, string novo)
    {
        var script = Path.Combine(Path.GetTempPath(), $"cartoriosuite-atualizar-{Environment.ProcessId}.cmd");
        var conteudo = $"""
            @echo off
            chcp 65001 >nul
            set /a n=0
            :de_novo
            move /y "{novo}" "{exe}" >nul 2>&1 && goto pronto
            set /a n+=1
            if %n% geq 60 goto fim
            ping -n 2 127.0.0.1 >nul
            goto de_novo
            :pronto
            start "" "{exe}"
            :fim
            del "%~f0"
            """;
        File.WriteAllText(script, conteudo.ReplaceLineEndings("\r\n"), new UTF8Encoding(false));
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{script}\"") { CreateNoWindow = true, UseShellExecute = false });
    }
}
