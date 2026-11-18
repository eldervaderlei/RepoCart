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
        /// <summary>A foto original (sem a melhoria automática) leu melhor.</summary>
        public bool UsouOriginal { get; init; }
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

    /// <summary>
    /// Lê a foto como está na tela (já melhorada) e também a foto original, e fica com a leitura
    /// melhor (mais palavras reais em português). Assim a melhoria automática nunca piora o resultado.
    /// Com áreas marcadas, lê só a foto da tela (as áreas foram marcadas nela).
    /// </summary>
    public static Resultado LerComparando(LeitorHibrido ocr, PreparedImage exibida, PreparedImage? original, IReadOnlyList<Retangulo> areas,
        float confiancaMinima, Func<PreparedImage, TermoLido?>? segundoLeitor = null, CancellationToken ct = default)
    {
        var melhorada = Ler(ocr, exibida, areas, confiancaMinima, segundoLeitor, ct);
        if (original is null || ReferenceEquals(original, exibida) || areas.Count > 0) return melhorada;
        var daOriginal = Ler(ocr, original, areas, confiancaMinima, segundoLeitor, ct);
        // A original é a referência (o resultado de hoje); a melhorada só vence se ler claramente melhor.
        var (escolhida, usouMelhorada) = PontuacaoLeitura.Escolher(daOriginal.Lido, melhorada.Lido);
        var base_ = usouMelhorada ? melhorada : daOriginal;
        return base_ with { Lido = escolhida, UsouOriginal = !usouMelhorada };
    }

    /// <summary>Leitura que vale tentar de novo: falta Livro/Folha/Termo ou há muitos trechos ilegíveis.</summary>
    private static bool Suspeita(TermoLido lido) =>
        lido.Livro.Length == 0 || lido.Folha.Length == 0 || lido.Termo.Length == 0 || lido.TrechosIlegiveis >= 5;
}
