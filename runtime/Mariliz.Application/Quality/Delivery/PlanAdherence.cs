using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality.Delivery;

/// <summary>
/// Aderência ao plano: passos conferíveis com algum arquivo tocado ÷ passos conferíveis, mais a lista de arquivos alterados que nenhum
/// passo cobre (escopo extra). Só vale para passo que declara arquivos ou áreas: o brief do Boot e o plano do workflow descrevem etapas
/// de processo (contexto, testes, revisão) que não apontam arquivos, e esses passos aparecem como "não conferíveis", não como cumpridos.
/// </summary>
internal static class PlanAdherence
{
    public const string Method =
        "plan-adherence/1: aderência = passos conferíveis com ao menos um arquivo alterado que casa com os caminhos do passo ÷ passos conferíveis. "
        + "Conferível é o passo que declara caminhos (arquivo, pasta terminada em / ou padrão com * e **). Escopo extra = arquivo alterado que nenhum passo cobre; "
        + "gerado e de terceiros não entram, e um arquivo de teste fica coberto quando o de produção que ele corresponde (pelo nome) está num passo. Sem plano, ou sem passo conferível: não mensurável.";

    private static readonly string[] Limitations =
    [
        "Um arquivo tocado pelo passo não prova que o passo foi feito, só que o trabalho aconteceu na área dele.",
        "Passos sem arquivos ou áreas declarados não são conferidos contra o diff.",
        "O plano é o que quem o forneceu escreveu: o Spock não o julga, só o compara com o diff."
    ];

    public static PlanIndicator Evaluate(DeliveryInputs inputs)
    {
        var review = inputs.View.Review;
        var sources = new List<IndicatorSource>();
        if (inputs.Plan is { } plan)
            sources.Add(new("plan", plan.Source, DeliveryHash.Of(string.Join('\n', plan.Steps.Select(step => $"{step.Id}|{step.Title}|{string.Join(',', step.Paths.Order(StringComparer.Ordinal))}").Order(StringComparer.Ordinal)))));
        if (inputs.Changes is { } known) sources.Add(new("diff", review.Mode, DeliveryHash.OfChanges(known)));

        PlanIndicator None(string reason) => new(IndicatorIds.Plan, "Aderência ao plano", IndicatorStates.NotMeasurable, reason, Method, sources, [], Limitations, 0, 0, 0, null, [], [], []);

        if (inputs.Plan is null || inputs.Plan.Steps.Count == 0) return None("Não há plano: sem passos, não há o que comparar com o diff.");
        var steps = Normalize(inputs.Plan.Steps);
        var mappable = steps.Where(step => step.Paths.Count > 0).ToList();
        if (mappable.Count == 0)
            return None("Nenhum passo do plano declara arquivos ou áreas: eles descrevem etapas de processo, e não há como conferi-los contra o diff.") with { Steps = steps.Count };
        if (inputs.Changes is null) return None("O diff não está disponível (não foi lido, ou a pasta mudou depois da revisão).") with { Steps = steps.Count, Mappable = mappable.Count };

        var files = inputs.Changes.OrderBy(file => file.Path, StringComparer.Ordinal).ToList();
        var ignored = files.Where(file => file.SkippedReason is SkipReasons.Generated or SkipReasons.ThirdParty).Select(file => file.Path).ToList();
        var relevant = files.Where(file => !ignored.Contains(file.Path)).ToList();

        var results = new List<PlanStepResult>();
        var covered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var step in steps)
        {
            if (step.Paths.Count == 0)
            {
                results.Add(new PlanStepResult(step.Id, step.Title, PlanStepStates.Unmappable, []));
                continue;
            }
            var touched = relevant.Where(file => step.Paths.Any(path => PlanPaths.Matches(path, file.Path))).Select(file => file.Path).ToList();
            covered.UnionWith(touched);
            results.Add(new PlanStepResult(step.Id, step.Title, touched.Count > 0 ? PlanStepStates.Touched : PlanStepStates.Untouched, touched));
        }

        // Teste de um arquivo coberto não é escopo extra: o plano raramente lista os testes um a um.
        var coveredProduction = relevant.Where(file => covered.Contains(file.Path) && TestPairing.IsProduction(file)).ToList();
        var extra = relevant.Where(file => !covered.Contains(file.Path)
                && !(TestPairing.IsTest(file) && coveredProduction.Any(production => TestPairing.Pairs(production, file))))
            .Select(file => file.Path).ToList();

        var touchedSteps = results.Count(result => result.State == PlanStepStates.Touched);
        var evidence = extra.Select(path => new IndicatorEvidence("extra-scope", path, path, null, "Arquivo alterado que nenhum passo do plano cobre.")).ToList();
        return new(IndicatorIds.Plan, "Aderência ao plano", IndicatorStates.Measured, null, Method, sources, evidence, Limitations,
            steps.Count, mappable.Count, touchedSteps, Math.Round(touchedSteps / (double)mappable.Count, 4), results, extra, ignored);
    }

    private static List<DeliveryPlanStep> Normalize(IReadOnlyList<DeliveryPlanStep> steps)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var kept = new List<DeliveryPlanStep>();
        foreach (var step in steps.OrderBy(step => step.Id, StringComparer.Ordinal).ThenBy(step => step.Title, StringComparer.Ordinal))
        {
            var id = string.IsNullOrWhiteSpace(step.Id) ? "s-" + DeliveryHash.Of(step.Title)[..8] : step.Id.Trim();
            if (!seen.Add(id)) continue;
            var paths = step.Paths.Where(path => !string.IsNullOrWhiteSpace(path)).Select(path => path.Trim()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            kept.Add(step with { Id = id, Paths = paths });
        }
        return kept;
    }
}
