using Mariliz.Application.Quality.Checks;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Quality.Delivery;

/// <summary>
/// As verificações do projeto que valem para o código que está na pasta dele agora, das duas fontes que já existem: o que o Spock executou a
/// pedido do agente (<see cref="CheckEvidenceReader"/>) e o que a revisão mais recente rodou, só enquanto ela ainda é da pasta de agora. Só lê:
/// não executa verificação nenhuma e não grava.
/// </summary>
public sealed class ProjectCheckReader(WorkspaceAuthorizer workspace, ICheckStore checks, IReviewReader reviews, GitChangeReader git)
{
    public async Task<CheckEvidenceReading> ReadAsync(string projectId, CancellationToken ct)
    {
        if (!workspace.TryGetRoot(projectId, out var root)) return CheckEvidenceReading.None;
        var executed = await CheckEvidenceReader.ReadAsync(checks, git, projectId, root, ct);
        if (reviews.List(projectId).FirstOrDefault() is not { Gates.Count: > 0 } review) return executed;

        var freshness = (await DeliveryFreshnessReader.ReadAsync(root, review, FreshnessReaders.Of(git), ct)).Freshness;
        return freshness.State == DeliveryFreshnessValues.Fresh
            ? new CheckEvidenceReading([.. executed.Current, .. review.Gates], executed.Notes)
            : new CheckEvidenceReading(executed.Current,
                [.. executed.Notes, $"As verificações da revisão {review.Id} não contam: não dá para afirmar que o código da pasta é o que ela leu."]);
    }
}
