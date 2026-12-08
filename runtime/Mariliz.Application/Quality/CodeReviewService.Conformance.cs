using Mariliz.Application.Execution;
using Mariliz.Application.Engineering;
using Mariliz.Application.Quality.Conformance;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Quality.Rules;

namespace Mariliz.Application.Quality;

public sealed partial class CodeReviewService
{
    // A conformidade só roda com a revisão por modelo: é ela que a pessoa escolheu para o texto do projeto ir ao provedor. Sem provedor
    // configurado a revisão por modelo já diz isso, e não há o que acrescentar aqui.
    private async Task<ConformanceReport?> CheckConformanceAsync(string projectId, string root, ChangeSet changes, List<FindingDraft> drafts, List<string> limitations, CancellationToken ct)
    {
        if (modelReviewer is not { Available: true }) return null;

        var rubric = BuildRubric(projectId, root, limitations);
        var selection = RubricSelector.For(rubric, changes);
        var outcome = selection.Applicable.Count == 0
            ? new ConformanceOutcome(new ModelRun("conformance", ModelRunStates.Skipped, null, null, null, 0, 0, 0, 0,
                rubric.IsEmpty ? ConformanceFailureCodes.RubricEmpty : ConformanceFailureCodes.RubricNotApplicable), [])
            : await modelReviewer.CheckConformanceAsync(changes, selection.Applicable, ct);

        foreach (var found in outcome.Findings)
            drafts.Add(new FindingDraft(ReviewRules.Conformance, found.Path, found.Line, found.Excerpt, EvidenceRelations.AddedLine, null,
                $"Regra {found.RuleId}: \"{found.RuleQuote}\". {found.Explanation}", "conformance", Title: found.Title, Source: "model"));

        // Só a chamada que foi feita entra em ModelRuns, que é o registro do que saiu do computador.
        if (outcome.Run.State != ModelRunStates.Skipped)
        {
            limitations.Add($"O texto de {selection.Applicable.Count} regra(s) e skill(s) do Harness e das regras declaradas em rules: (ids: {string.Join(", ", selection.Applicable.Select(rule => rule.Id))}) foi enviado ao provedor de IA junto com o diff, a seu pedido, para conferir se a alteração as seguiu.");
            if (outcome.Run.Discarded > 0) limitations.Add($"{outcome.Run.Discarded} resposta(s) do modelo sobre as regras foram descartadas por não citarem uma regra enviada nem uma linha adicionada do diff.");
        }
        return new ConformanceReport(outcome.Run, outcome.Findings, [.. selection.Applicable.Select(rule => rule.Id)], selection.NotApplicable, rubric.Omissions);
    }

    // O estado do Harness que o motor já conhece e as regras que o projeto declarou; falhar em ler o estado tira só as regras do Harness.
    private HarnessRubric BuildRubric(string projectId, string root, List<string> limitations)
    {
        HarnessStatus? status = null;
        try
        {
            status = harness?.Inspect(projectId);
        }
        catch (EngineException)
        {
            limitations.Add("O estado do Harness não pôde ser lido nesta revisão: a conferência de conformidade usou só as regras declaradas em rules:.");
        }
        var files = filesFactory.Open(root);
        return HarnessRubricExtractor.Extract(status, files, ProjectRuleReader.Read(files));
    }
}
