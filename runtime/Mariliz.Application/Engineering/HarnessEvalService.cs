using Mariliz.Application.Execution;
using Mariliz.Application.Validation;
using Mariliz.Application.Workspace;
using Mariliz.Core.Evals;

namespace Mariliz.Application.Engineering;

// Só lê o que o diário já guardou: não roda eval nenhum. Quem aplica ou valida o Harness continua sendo a tela.
public sealed class HarnessEvalService(WorkspaceAuthorizer workspace, IRunStore store)
{
    public HarnessEvals Read(string projectId)
    {
        workspace.RequireRoot(projectId);

        var latest = store.ListJournals(projectId)
            .Where(journal => journal.Kind is RunKinds.Apply or RunKinds.Validate && journal.Evals.Count > 0)
            .OrderByDescending(journal => journal.StartedAt)
            .FirstOrDefault();
        if (latest is null) return new HarnessEvals(projectId, null, []);

        var run = new HarnessEvalRun(latest.RunId, latest.Kind, latest.State, latest.FinishedAt ?? latest.StartedAt);
        return new HarnessEvals(projectId, run, latest.Evals.Where(eval => eval.Id != RetiredJudgeId).Select(Item).ToList());
    }

    // O juiz por modelo já foi um item do catálogo que só devolvia "não rodou". Diários antigos ainda o guardam: sem este filtro o
    // relatório do agente listaria como não verificado algo que o Harness nunca checou. O juiz de verdade vive no fluxo de engenharia.
    private const string RetiredJudgeId = JournalJudgment.EvalId;

    // O diário guarda só id, estado e se era exigido; o nome e o tipo vêm do catálogo. Um id que o catálogo atual já não tem fica pelo id.
    private static HarnessEvalItem Item(EvalSummary eval)
    {
        var spec = EvalCatalog.Specs.FirstOrDefault(candidate => candidate.Id == eval.Id);
        var kind = spec?.Kind == EvalKind.Model ? "model" : "deterministic";
        return new HarnessEvalItem(eval.Id, spec?.Name ?? eval.Id, kind, eval.Required, Status(eval.Status));
    }

    private static string Status(string status) => string.IsNullOrEmpty(status) ? status : char.ToLowerInvariant(status[0]) + status[1..];
}
