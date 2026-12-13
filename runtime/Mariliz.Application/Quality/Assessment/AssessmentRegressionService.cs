using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Quality.Assessment;

/// <summary>
/// Regressão pelo diff: lê o que mudou no projeto (só leitura do git), cruza com o mapa de telas e endpoints da avaliação e sugere quais
/// cenários do plano rodar de novo e quais telas mudaram sem cenário. Não roda nada, não chama modelo e não grava: a sugestão é
/// calculada na hora, para nunca descrever um diff que já não é o do projeto.
/// </summary>
public sealed class AssessmentRegressionService(
    AssessmentSurfaceService surface,
    AssessmentExecutionService execution,
    WorkspaceAuthorizer workspace,
    GitChangeReader git,
    IClock clock)
{
    public async Task<RegressionSuggestion> SuggestAsync(string projectId, string assessmentId, string? baseRef, CancellationToken ct)
    {
        var map = surface.Get(projectId, assessmentId)
            ?? throw new EngineException("REGRESSION_NO_MAP", "Leia as rotas do código desta avaliação antes: sem o mapa não há como ligar o que mudou às telas.");
        var plan = execution.GetPlan(projectId, assessmentId);
        var root = workspace.RequireRoot(projectId);

        var fromBase = !string.IsNullOrWhiteSpace(baseRef);
        var changes = fromBase
            ? await git.ReadBranchAsync(root, baseRef!.Trim(), null, ct)
            : await git.ReadWorkingTreeAsync(root, ct);

        // As linhas do mapa são as da pasta de trabalho: só nas alterações locais elas são as mesmas do diff.
        var selection = RegressionSelector.Select(map.Items, changes.Files, lineAccurate: !fromBase, plan?.Plan);
        return new RegressionSuggestion(
            RegressionContract.Version, assessmentId, clock.UtcNow, fromBase ? RegressionSources.Branch : RegressionSources.WorkingTree,
            fromBase ? baseRef!.Trim() : null, plan?.Hash, map.ScannedAt, changes.Files.Count, selection.Changed, selection.Rerun, selection.Untouched,
            selection.Uncovered, Limitations(fromBase, changes, map, plan, selection), selection.Impact, selection.Unknown);
    }

    private static List<string> Limitations(bool fromBase, ChangeSet changes, StoredSurface map, StoredPlan? plan, RegressionSelection selection)
    {
        var limits = new List<string>
        {
            "A conta é sobre o texto do diff e o mapa de rotas lido do código (React Router, ASP.NET): um arquivo comum que a tela importa e que não é o dela não liga a tela ao que mudou.",
            $"O mapa foi lido em {map.ScannedAt:yyyy-MM-dd HH:mm} UTC: rota criada ou movida depois disso só entra quando as rotas forem lidas de novo."
        };
        if (fromBase)
            limits.Add("Na comparação com uma base as linhas do mapa são as da pasta de trabalho, não as do commit: o motor só separa a tela pelo arquivo do componente e pelo arquivo que a declara (relacionado), sem apontar a linha.");
        if (plan is null)
            limits.Add("Esta avaliação não tem plano de testes: não há cenário a sugerir, só as telas e os endpoints que mudaram.");
        if (selection.Unmatchable > 0)
            limits.Add($"{selection.Unmatchable} item(ns) mudaram com o caminho montado em tempo de execução: o motor não os liga a nenhum cenário.");
        limits.AddRange(changes.Limitations);
        return limits;
    }
}
