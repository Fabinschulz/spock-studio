using Mariliz.Application.Context;

namespace Mariliz.Application.Quality;

internal sealed record DependentTest(ImpactDependent Dependent, string State);

/// <summary>
/// Quais dependentes de código, fora da alteração, o mapa liga a um teste. A pergunta é uma só para o juiz de dependências, para o resumo que a revisão
/// grava e, por ele, para o risco residual da entrega: a mesma regra nos três. Teste direto é um arquivo que o mapa liga ao dependente pela convenção de
/// teste (relação <see cref="MapKinds.Tests"/>), que na rota do impacto é o penúltimo passo; um teste que só importa o arquivo, sem a convenção, não
/// é visto como dele. Puro e sem veredito: "sem teste direto" é fato do mapa, nunca motivo para reprovar.
/// </summary>
internal static class DependentTests
{
    /// <summary>
    /// Os dependentes de código que ficaram fora da alteração, do mais perto e firme ao mais longe e fraco: a ordem em que o corte de texto da revisão tira o
    /// que menos provavelmente quebra. Teste que depende do arquivo é o esperado e não entra.
    /// </summary>
    public static IReadOnlyList<ImpactDependent> Outside(ImpactReport impact, IReadOnlySet<string> inChange) =>
        [.. impact.Dependents.Where(item => item.Kind != MapKinds.Tests && !inChange.Contains(item.Path))
            .OrderBy(Distance).ThenBy(item => ImpactStrength.Order(item.Way?.Strength ?? ImpactStrength.Possible)).ThenBy(item => item.Path, StringComparer.Ordinal)];

    /// <summary>Um item por arquivo. O teste de um dependente aparece no impacto um salto além dele: no último salto a travessia não chega lá.</summary>
    public static IReadOnlyList<DependentTest> Classify(ImpactReport impact, IReadOnlyList<ImpactDependent> outside)
    {
        var tested = impact.Dependents.Where(item => item.Kind == MapKinds.Tests && item.Way is { Route.Count: >= 3 })
            .Select(item => item.Way!.Route[^2]).ToHashSet(StringComparer.Ordinal);
        return [.. outside.DistinctBy(item => item.Path, StringComparer.Ordinal).Select(item => new DependentTest(item, State(item, tested, impact.Reach.Depth)))];
    }

    public static int Distance(ImpactDependent item) => item.Way?.Distance ?? 1;

    private static string State(ImpactDependent item, IReadOnlySet<string> tested, int depth) =>
        tested.Contains(item.Path) ? DependentTestStates.Direct : Distance(item) >= depth ? DependentTestStates.NotVerifiable : DependentTestStates.None;
}
