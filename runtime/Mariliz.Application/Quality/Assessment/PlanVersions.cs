using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Quality.Assessment;

/// <param name="Hash">Impressão curta do cenário já normalizado: é o que permite dizer, na versão seguinte, quais cenários mudaram.</param>
public sealed record PlanVersionScenario(string Id, string Title, string Hash);

/// <summary>O que mudou em relação à versão anterior, por id de cenário.</summary>
public sealed record PlanVersionChanges(IReadOnlyList<string> Added, IReadOnlyList<string> Removed, IReadOnlyList<string> Changed)
{
    public bool Any => Added.Count + Removed.Count + Changed.Count > 0;
}

/// <summary>
/// Uma aprovação do plano, guardada como ela foi: o número, a impressão do plano, o momento, os cenários e o que mudou em relação à
/// anterior. Nunca é alterada depois de gravada. A primeira versão não tem "o que mudou".
/// </summary>
public sealed record PlanVersion(int Number, string Hash, DateTimeOffset ApprovedAt, IReadOnlyList<PlanVersionScenario> Scenarios, PlanVersionChanges? Changes);

/// <summary>
/// As versões aprovadas de uma avaliação. Uma versão nasce quando a pessoa aprova e manda executar um plano que não é o da última
/// versão; aprovar de novo o mesmo plano não cria outra. Voltar a um plano antigo cria uma versão nova (é uma aprovação nova), com o
/// que mudou em relação à última.
/// </summary>
public static class PlanVersions
{
    /// <returns>A lista a gravar (a mesma, se o plano é o da última versão) e a versão que vale para esta execução.</returns>
    public static (IReadOnlyList<PlanVersion> Versions, PlanVersion Current, bool Created) Approve(IReadOnlyList<PlanVersion> versions, StoredPlan plan, DateTimeOffset now)
    {
        var last = versions.Count > 0 ? versions[^1] : null;
        if (last is not null && string.Equals(last.Hash, plan.Hash, StringComparison.Ordinal)) return (versions, last, false);

        var scenarios = plan.Plan.Scenarios.Select(scenario => new PlanVersionScenario(scenario.Id, scenario.Title, ScenarioHash(scenario))).ToList();
        var changes = last is null ? null : Compare(last.Scenarios, scenarios);
        var created = new PlanVersion((last?.Number ?? 0) + 1, plan.Hash, now, scenarios, changes);
        return ([.. versions, created], created, true);
    }

    public static PlanVersion? Of(IReadOnlyList<PlanVersion> versions, string hash) =>
        versions.LastOrDefault(version => string.Equals(version.Hash, hash, StringComparison.Ordinal));

    private static PlanVersionChanges Compare(IReadOnlyList<PlanVersionScenario> before, IReadOnlyList<PlanVersionScenario> after)
    {
        var previous = before.ToDictionary(item => item.Id, item => item.Hash, StringComparer.Ordinal);
        var current = after.ToDictionary(item => item.Id, item => item.Hash, StringComparer.Ordinal);
        return new PlanVersionChanges(
            [.. after.Where(item => !previous.ContainsKey(item.Id)).Select(item => item.Id)],
            [.. before.Where(item => !current.ContainsKey(item.Id)).Select(item => item.Id)],
            [.. after.Where(item => previous.TryGetValue(item.Id, out var hash) && hash != item.Hash).Select(item => item.Id)]);
    }

    private static string ScenarioHash(PlanScenario scenario) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(scenario, IntegrationJson.Options)))).ToLowerInvariant()[..12];
}
