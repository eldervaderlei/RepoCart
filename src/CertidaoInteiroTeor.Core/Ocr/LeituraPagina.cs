using CertidaoInteiroTeor.Core.Models;
using CertidaoInteiroTeor.Core.Services;

namespace CertidaoInteiroTeor.Core.Ocr;

/// <summary>
/// Leitura local de uma página, com as mesmas etapas no app e nos testes:
/// 1) se parece impressão matricial, lê também com os pontos unidos e fica com a melhor leitura
///    (o detector às vezes confunde textura de papel ou manuscrito com pontinhos);
/// 2) se houver um segundo leitor (OCR do Windows), fica com a leitura de mais palavras reais.
/// </summary>
public static class LeituraPagina
{
    public sealed record Resultado(TermoLido Lido, bool UsouPontosUnidos, bool UsouSegundoLeitor)
    {
        public bool Endireitou { get; init; }
    }

    public static Resultado Ler(LeitorHibrido ocr, PreparedImage imagem, IReadOnlyList<Retangulo> areas, float confiancaMinima,
        Func<PreparedImage, TermoLido?>? segundoLeitor = null, CancellationToken ct = default)
    {
        TermoLido LerCom(PreparedImage img, bool endireitar = false)
        {
            if (areas.Count == 0)
                return TermoTextBuilder.Montar(ocr.Ler(img, null, endireitar, ct), null, confiancaMinima, filtrarColunaPrincipal: true);
            var termo = ocr.Ler(img, areas[0], endireitar, ct);
            var averbacoes = areas.Skip(1).Select(a => ocr.Ler(img, a, endireitar, ct)).ToList();
            return TermoTextBuilder.Montar(termo, averbacoes, confiancaMinima, filtrarColunaPrincipal: false);
        }

        var imagemLida = imagem;
        var lido = LerCom(imagem);
        var usouPontos = false;
        if (MelhoriaImagem.PareceImpressaoMatricial(imagem))
        {
            var unida = MelhoriaImagem.UnirPontosMatricial(imagem);
            var (escolhida, usouOriginal) = PontuacaoLeitura.Escolher(LerCom(unida), lido);
            usouPontos = !usouOriginal;
            if (usouPontos) imagemLida = unida;
            lido = escolhida;
        }

        // Foto tirada de lado ou com a página curvada: o cabeçalho some ou há muitos trechos ilegíveis.
        // Lê de novo com a página endireitada e fica com a melhor leitura (medido em fotos reais:
        // 76% → 87% numa página inclinada; páginas boas não passam por aqui).
        var endireitou = false;
        if (Suspeita(lido))
        {
            var (escolhida, usouEndireitada) = PontuacaoLeitura.Escolher(lido, LerCom(imagemLida, endireitar: true));
            lido = escolhida;
            endireitou = usouEndireitada;
        }

        var usouSegundo = false;
        if (segundoLeitor is not null)
        {
            (lido, usouSegundo) = PontuacaoLeitura.Escolher(lido, segundoLeitor(imagemLida));
        }
        return new Resultado(lido, usouPontos, usouSegundo) { Endireitou = endireitou };
    }

    /// <summary>Leitura que vale tentar de novo: falta Livro/Folha/Termo ou há muitos trechos ilegíveis.</summary>
    private static bool Suspeita(TermoLido lido) =>
        lido.Livro.Length == 0 || lido.Folha.Length == 0 || lido.Termo.Length == 0 || lido.TrechosIlegiveis >= 5;
}
