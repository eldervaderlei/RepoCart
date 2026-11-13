using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.Tests;

public class ConfigServiceTests
{
    [Fact]
    public void SalvarECarregar_PreservaTextosComAcentos()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "cit-test-" + Guid.NewGuid());
        try
        {
            var svc = new ConfigService(pasta);
            var cfg = svc.Carregar();
            Assert.Equal(AppConfig.TextoAberturaPadrao, cfg.TextoAbertura);

            cfg.TextoFechamento = "Era o que continha; dou fé.";
            cfg.ConfiancaMinima = 60;
            svc.Salvar(cfg);

            var lido = new ConfigService(pasta).Carregar();
            Assert.Equal("Era o que continha; dou fé.", lido.TextoFechamento);
            Assert.Equal(60, lido.ConfiancaMinima);
            Assert.Contains("dou fé", File.ReadAllText(svc.CaminhoArquivo));
        }
        finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
    }

    [Fact]
    public void Carregar_ArquivoCorrompidoVoltaAoPadrao()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "cit-test-" + Guid.NewGuid());
        try
        {
            Directory.CreateDirectory(pasta);
            File.WriteAllText(Path.Combine(pasta, "config.json"), "{ isto não é json");
            var cfg = new ConfigService(pasta).Carregar();
            Assert.Equal(AppConfig.TextoAberturaPadrao, cfg.TextoAbertura);
        }
        finally { Directory.Delete(pasta, true); }
    }
}
