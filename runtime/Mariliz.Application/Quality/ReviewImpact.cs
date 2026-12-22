using Mariliz.Application.Context;

namespace Mariliz.Application.Quality;

public static class ReviewImpactStates
{
    /// <summary>O mapa respondeu: o resumo traz o que ele alcançou.</summary>
    public const string Read = "read";

    /// <summary>O mapa não foi consultado (sem mapa nesta sessão, ou nenhum arquivo de código alterado).</summary>
    public const string NotRun = "not_run";

    /// <summary>O mapa foi consultado e não respondeu (projeto sem índice, motor fora do ar ou resposta fora do contrato).</summary>
    public const string Unavailable = "unavailable";
}

/// <summary>Se o mapa liga um teste ao dependente. É o que o mapa mostra, não a prova de que o dependente é ou não testado.</summary>
public static class DependentTestStates
{
    /// <summary>Há um teste ligado ao dependente pela convenção de teste, dentro do que a travessia alcançou.</summary>
    public const string Direct = "direct";

    /// <summary>A travessia chegou até onde o teste dele apareceria e não achou nenhum.</summary>
    public const string None = "none";

    /// <summary>O dependente está no último salto: o teste dele ficaria um salto além da profundidade lida.</summary>
    public const string NotVerifiable = "not_verifiable";
}

/// <param name="Test">Um de <see cref="DependentTestStates"/>.</param>
/// <param name="Route">Do arquivo alterado até o dependente, os arquivos do caminho (os dois pontas incluídas).</param>
public sealed record ReviewImpactItem(string Path, string Kind, int Distance, string Strength, IReadOnlyList<string> Route, string Test);

/// <summary>
/// O resumo do impacto de um diff como a revisão o gravou: quem depende dos arquivos alterados e ficou fora da alteração, a distância e a força de cada um,
/// se o mapa mostra um teste direto dele, o corte dos tetos, os pontos cegos e o que mudou depois da indexação. É fato do mapa e nunca entra no veredito
/// (DD-PBI-13): informa, com o texto da regra, e não reprova. Faixas nomeadas, nenhum campo é probabilidade; <see cref="BlindSpots"/> nunca vem vazio.
/// </summary>
/// <param name="State">Um de <see cref="ReviewImpactStates"/>.</param>
/// <param name="Reason">Por que o mapa não respondeu; nulo quando respondeu.</param>
/// <param name="Seeds">Quantos arquivos alterados foram perguntados ao mapa.</param>
/// <param name="Total">Quantos dependentes de código, fora da alteração, o mapa alcançou (a lista de <see cref="Dependents"/> mostra os primeiros).</param>
/// <param name="WithoutTest">Quantos deles o mapa não liga a nenhum teste, dentro do que a travessia alcançou.</param>
/// <param name="WithoutTestPaths">Os primeiros deles, do mais perto e firme ao mais longe e fraco.</param>
/// <param name="NotVerifiable">Quantos estão no último salto e por isso não dá para dizer.</param>
/// <param name="CutOmitted">Quantos arquivos a travessia viu e os tetos do motor não mostraram: um teste cortado pode existir.</param>
public sealed record ReviewImpact(
    string State, string? Reason, int Seeds, int Depth, int? GraphRevision, int Total, IReadOnlyList<ReviewImpactItem> Dependents, int WithoutTest,
    IReadOnlyList<string> WithoutTestPaths, int NotVerifiable, int CutOmitted, IReadOnlyList<ReachBlindSpot> BlindSpots, bool StaleChecked, IReadOnlyList<string> StaleFiles);

/// <summary>Do impacto que o motor respondeu (<see cref="ReviewImpactReader"/>) ao resumo que a revisão grava. Puro: não pergunta nada a ninguém.</summary>
internal static class ReviewImpactSummary
{
    public const int MaxDependents = 15;
    public const int MaxWithoutTest = 15;
    private const int MaxBlindSpots = 30;
    private const int MaxStale = 20;

    public static ReviewImpact Of(ImpactReport impact, IReadOnlySet<string> inChange)
    {
        var states = DependentTests.Classify(impact, DependentTests.Outside(impact, inChange));
        var reach = impact.Reach;
        var without = states.Where(item => item.State == DependentTestStates.None).ToList();
        return new ReviewImpact(
            ReviewImpactStates.Read, null, impact.Definitions.Count, reach.Depth, reach.GraphRevision, states.Count,
            [.. states.Take(MaxDependents).Select(item => new ReviewImpactItem(
                item.Dependent.Path, item.Dependent.Kind, item.Dependent.Way?.Distance ?? 1, item.Dependent.Way?.Strength ?? ImpactStrength.Possible,
                item.Dependent.Way?.Route ?? [], item.State))],
            without.Count, [.. without.Take(MaxWithoutTest).Select(item => item.Dependent.Path)], states.Count(item => item.State == DependentTestStates.NotVerifiable),
            reach.Cut.Omitted, [.. reach.BlindSpots.Take(MaxBlindSpots)], reach.Stale.Checked, [.. reach.Stale.Files.Take(MaxStale)]);
    }

    /// <summary>O mapa não respondeu: o ponto cego é o próprio motivo, para a resposta nunca parecer "nenhum dependente".</summary>
    public static ReviewImpact NotRead(string state, string reason, int seeds)
    {
        var spots = ImpactReach.NothingSearched(reason).BlindSpots;
        return new ReviewImpact(state, reason, seeds, 0, null, 0, [], 0, [], 0, 0, spots, false, []);
    }
}
