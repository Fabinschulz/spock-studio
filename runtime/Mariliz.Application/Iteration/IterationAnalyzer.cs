using System.Globalization;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Quality.Delivery;

namespace Mariliz.Application.Iteration;

/// <param name="Evaluation">A avaliação final lida agora; nula quando não há revisão da tarefa para avaliar.</param>
/// <param name="PersonSteps">Os passos de onde a pessoa mandou recomeçar (a escolha dela, ou o plano refeito por mudança de escopo); valem além do que a causa indicar.</param>
/// <param name="ForceImplementation">Rejeitar a implementação sempre refaz a implementação.</param>
public sealed record AnalysisInput(
    PipelineTask Task,
    int Iteration,
    DeliveryEvaluation? Evaluation,
    IterationPlanFacts Plan,
    IReadOnlyList<DivergenceRef> PersonEvidence,
    IReadOnlyList<string> PersonSteps,
    bool ForceImplementation);

/// <summary>
/// A análise crítica de uma entrega que a pessoa não aceitou. É determinística e não usa modelo: lê o que os indicadores da avaliação da entrega já mediram, o estado
/// da tarefa e o que o plano aprovado dizia, acha onde a entrega divergiu e classifica a causa de cada divergência por uma regra escrita, com o
/// dado que a sustenta. Quando a regra não tem dado para decidir, a causa é <c>undetermined</c>: o Spock não adivinha. A classificação é uma hipótese
/// para a pessoa conferir, não um veredito.
/// </summary>
public static class IterationAnalyzer
{
    private static readonly string[] KindOrder =
    [
        DivergenceKinds.CriterionWithoutEvidence, DivergenceKinds.PlanStepUntouched, DivergenceKinds.ExtraScope, DivergenceKinds.OpenFinding,
        DivergenceKinds.TestsFailed, DivergenceKinds.TestMissing, DivergenceKinds.TestDeleted, DivergenceKinds.TestRegression,
        DivergenceKinds.TestsNotObserved, DivergenceKinds.JudgeNotRun, DivergenceKinds.ReviewNotFresh, DivergenceKinds.IndicatorNotMeasurable, DivergenceKinds.Reported
    ];

    private static readonly string[] Limitations =
    [
        "Regra escrita, sem modelo: classifica só o que os indicadores da avaliação final e o estado da tarefa mostram. Não lê o código nem o ticket.",
        "Causa indeterminada quando a regra não tem dado para decidir; o Spock não adivinha. A classificação é uma hipótese a conferir, não um veredito.",
        "O plano só é conferível contra o diff quando declara arquivos; sem isso, divergência de plano aparece como 'sem plano conferível'.",
        "Uma divergência que a pessoa apontou e nenhum indicador mediu entra como 'reported', de causa indeterminada."
    ];

    private sealed record Context(
        bool ContextMissing, bool ContextOmitted, bool CriteriaInferred, bool PlanMeasured, bool PlanApproved, bool ImpactMissing, string? PlanNote);

    public static CriticalAnalysis Analyze(AnalysisInput input)
    {
        var task = input.Task;
        var context = ContextOf(input);
        var raw = Collect(input.Evaluation);
        var divergences = new List<Divergence>();
        foreach (var item in raw.OrderBy(item => Array.IndexOf(KindOrder, item.Kind)).ThenBy(item => item.Ref, StringComparer.Ordinal))
            divergences.Add(Classify(item, context, input, divergences.Count + 1));

        foreach (var reported in input.PersonEvidence)
        {
            var match = divergences.FindIndex(item => string.Equals(item.Ref, reported.Ref, StringComparison.OrdinalIgnoreCase));
            if (match >= 0)
            {
                var found = divergences[match];
                divergences[match] = found with { Evidence = [.. found.Evidence, new CauseEvidence("person", reported.Ref, reported.Note)] };
            }
            else
            {
                divergences.Add(new Divergence($"D{divergences.Count + 1}", DivergenceKinds.Reported, reported.Ref, reported.Note.Length > 0 ? reported.Note : $"Divergência apontada em {reported.Kind} {reported.Ref}.",
                    CauseKinds.Undetermined, "R-UND-01", [new CauseEvidence("person", reported.Ref, $"A pessoa apontou ({reported.Kind}); nenhum indicador mediu isto.")], null,
                    "Dizer, na decisão, de que passo o trabalho deve recomeçar: a causa não saiu de nenhum indicador."));
            }
        }

        var truncated = divergences.Count > IterationLimits.MaxDivergences;
        if (truncated) divergences = divergences.Take(IterationLimits.MaxDivergences).ToList();

        var causes = divergences.GroupBy(item => item.Cause).Select(group => new CauseTally(group.Key, group.Count()))
            .OrderBy(item => Array.IndexOf(CauseKinds.Order.ToArray(), item.Cause)).ToList();
        var primary = causes.Where(item => item.Cause != CauseKinds.Undetermined).OrderByDescending(item => item.Count)
            .ThenBy(item => Array.IndexOf(CauseKinds.Order.ToArray(), item.Cause)).FirstOrDefault()?.Cause ?? CauseKinds.Undetermined;

        var fromCause = divergences.Where(item => item.StartStep is not null).Select(item => item.StartStep!).Distinct(StringComparer.Ordinal).ToList();
        var starts = new List<string>(fromCause);
        string basis = fromCause.Count > 0 ? "cause" : "none";
        foreach (var chosen in input.PersonSteps.Where(chosen => !starts.Contains(chosen, StringComparer.Ordinal)))
        {
            starts.Add(chosen);
            if (basis == "none") basis = "person";
        }
        if (input.ForceImplementation && !starts.Contains(StepIds.Implementation, StringComparer.Ordinal))
        {
            starts.Add(StepIds.Implementation);
            if (basis == "none") basis = "default";
        }
        var ordered = starts.OrderBy(id => Order(task, id)).ToList();

        var limitations = truncated ? [.. Limitations, $"A lista passou de {IterationLimits.MaxDivergences} divergências e foi cortada."] : Limitations;
        var evaluation = input.Evaluation;
        return new CriticalAnalysis(IterationContract.MethodVersion, task.TaskId, input.Iteration, evaluation?.ReviewId, evaluation?.InputsHash,
            evaluation?.Gates.Outcome ?? "unknown", input.Plan.Version, input.Plan.Status, divergences, causes, primary, ordered, basis,
            AffectedBy(task, ordered, divergences), Proposals(divergences), limitations);
    }

    private sealed record RawDivergence(string Kind, string Ref, string Description, string? IndicatorId = null);

    private static List<RawDivergence> Collect(DeliveryEvaluation? evaluation)
    {
        var list = new List<RawDivergence>();
        if (evaluation is null) return list;
        var indicators = evaluation.Indicators;

        foreach (var risk in indicators.Risk.Items)
        {
            var kind = risk.Kind switch
            {
                RiskKinds.OpenBlockingFinding or RiskKinds.OpenNeedsCheckFinding => DivergenceKinds.OpenFinding,
                RiskKinds.CriterionWithoutEvidence => DivergenceKinds.CriterionWithoutEvidence,
                RiskKinds.JudgeNotRun => DivergenceKinds.JudgeNotRun,
                RiskKinds.ExtraScope => DivergenceKinds.ExtraScope,
                RiskKinds.ReviewNotFresh => DivergenceKinds.ReviewNotFresh,
                RiskKinds.TestsFailed => DivergenceKinds.TestsFailed,
                RiskKinds.TestsNotObserved => DivergenceKinds.TestsNotObserved,
                RiskKinds.IndicatorNotMeasurable => DivergenceKinds.IndicatorNotMeasurable,
                _ => null
            };
            if (kind is not null) list.Add(new RawDivergence(kind, risk.Ref, risk.Description, risk.Kind == RiskKinds.IndicatorNotMeasurable ? risk.Ref : null));
        }

        foreach (var step in indicators.Plan.StepResults.Where(step => step.State == PlanStepStates.Untouched))
            list.Add(new RawDivergence(DivergenceKinds.PlanStepUntouched, step.Id, $"O passo do plano '{step.Title}' não aparece no diff."));
        foreach (var path in indicators.Tests.ProductionWithoutTest)
            list.Add(new RawDivergence(DivergenceKinds.TestMissing, path, "Arquivo de produção alterado sem teste correspondente alterado."));
        foreach (var path in indicators.Tests.DeletedTestFiles)
            list.Add(new RawDivergence(DivergenceKinds.TestDeleted, path, "Arquivo de teste removido pela mudança."));
        foreach (var finding in indicators.Tests.RegressionFindings)
            list.Add(new RawDivergence(DivergenceKinds.TestRegression, Clip(finding, 80), "Achado de regressão nos testes."));
        return list.DistinctBy(item => (item.Kind, item.Ref)).ToList();
    }

    private static Context ContextOf(AnalysisInput input)
    {
        var task = input.Task;
        var package = PipelineGuard.LatestOf(task, ArtifactKinds.ContextPackage);
        var omitted = package is not null && package.Facts.TryGetValue("omitted", out var value) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count > 0;
        var impact = task.Steps.FirstOrDefault(step => step.Id == StepIds.Impact);
        var impactMissing = impact is { Applicability: Applicability.Required } && PipelineGuard.LatestOf(task, ArtifactKinds.ImpactMap) is null;
        var approved = input.Plan.Status == "approved" || PipelineGuard.LatestOf(task, ArtifactKinds.PlanApproval) is not null;
        var plan = input.Evaluation?.Indicators.Plan;
        return new Context(package is null, omitted, input.Evaluation?.Indicators.Coverage.CriteriaOrigin == CriteriaOrigins.Inferred,
            plan is { State: IndicatorStates.Measured }, approved, impactMissing, plan?.Reason);
    }

    private sealed record Rule(string Cause, string Id, IReadOnlyList<CauseEvidence> Evidence, string? Start, string Proposal);

    private static Rule R(string cause, string id, string? start, string proposal, params CauseEvidence[] evidence) => new(cause, id, evidence, start, proposal);

    // Cada regra tem um id estável, uma condição sobre dados que o Spock leu e o dado que a sustenta. Vale a primeira que casa, na ordem escrita.
    private static Divergence Classify(RawDivergence item, Context context, AnalysisInput input, int index)
    {
        var rule = item.Kind switch
        {
            DivergenceKinds.CriterionWithoutEvidence => CriterionRule(context),
            DivergenceKinds.PlanStepUntouched => R(CauseKinds.Execution, "R-EXE-02", StepIds.Implementation,
                "Fazer o passo do plano que ficou de fora, ou dizer por que deixou de valer.", new CauseEvidence("plan", item.Ref, "O passo do plano é conferível e o diff não o toca.")),
            DivergenceKinds.ExtraScope => ExtraScopeRule(context, input),
            DivergenceKinds.OpenFinding => R(CauseKinds.Execution, "R-EXE-06", StepIds.Implementation,
                "Corrigir o achado listado na revisão, sem enfraquecer teste nem regra.", new CauseEvidence("finding", item.Ref, "Achado da revisão ainda aberto.")),
            DivergenceKinds.TestsFailed => R(CauseKinds.Execution, "R-EXE-07", StepIds.Implementation,
                "Corrigir o código até a execução de testes passar.", new CauseEvidence("indicator", IndicatorIds.Tests, "Uma execução de testes concluída falhou.")),
            DivergenceKinds.TestMissing => R(CauseKinds.Execution, "R-EXE-04", StepIds.Implementation,
                "Escrever o teste do comportamento alterado neste arquivo.", new CauseEvidence("file", item.Ref, "Produção alterada sem teste alterado.")),
            DivergenceKinds.TestDeleted or DivergenceKinds.TestRegression => R(CauseKinds.Execution, "R-EXE-05", StepIds.Implementation,
                "Restaurar o teste e corrigir o código no lugar de removê-lo.", new CauseEvidence("indicator", IndicatorIds.Tests, "Teste removido ou enfraquecido pela mudança.")),
            DivergenceKinds.TestsNotObserved => R(CauseKinds.Validation, "R-VAL-01", StepIds.Tests,
                "Rodar os testes de forma que o Spock observe a execução.", new CauseEvidence("indicator", IndicatorIds.Tests, "Nenhuma execução de testes foi observada.")),
            DivergenceKinds.JudgeNotRun => R(CauseKinds.Validation, "R-VAL-02", StepIds.Judges,
                "Pedir os juízes da revisão que não rodaram.", new CauseEvidence("judge", item.Ref, "O juiz da revisão não rodou.")),
            DivergenceKinds.ReviewNotFresh => R(CauseKinds.Validation, "R-VAL-03", StepIds.CodeReview,
                "Rodar a revisão de novo sobre o código atual.", new CauseEvidence("review", item.Ref, "A revisão não vale para o código de agora.")),
            DivergenceKinds.IndicatorNotMeasurable => NotMeasurableRule(item),
            _ => R(CauseKinds.Undetermined, "R-UND-01", null, "Dizer o passo de onde recomeçar.", new CauseEvidence("rule", item.Kind, "Nenhuma regra cobre este tipo de divergência."))
        };
        var applicable = rule.Start is not null && input.Task.Steps.FirstOrDefault(step => step.Id == rule.Start) is { Applicability: not Applicability.Dismissed };
        return new Divergence($"D{index}", item.Kind, item.Ref, item.Description, rule.Cause, rule.Id, rule.Evidence, applicable ? rule.Start : null, rule.Proposal);
    }

    private static Rule CriterionRule(Context context)
    {
        if (context.ContextMissing)
            return R(CauseKinds.Context, "R-CTX-01", StepIds.Context, "Montar o pacote de contexto da tarefa e refazer o que partiu dele.",
                new CauseEvidence("artifact", ArtifactKinds.ContextPackage, "A tarefa não tem pacote de contexto registrado."));
        if (context.CriteriaInferred)
            return R(CauseKinds.Context, "R-CTX-02", StepIds.Context, "Confirmar os critérios de aceite com a pessoa e refazer o contexto com eles.",
                new CauseEvidence("indicator", IndicatorIds.Coverage, "Os critérios foram inferidos do texto do item, não informados nem conferidos."));
        if (!context.PlanMeasured)
            return R(CauseKinds.Planning, "R-PLAN-01", StepIds.TechPlan, "Refazer o plano técnico com passos e arquivos que cubram o critério.",
                new CauseEvidence("indicator", IndicatorIds.Plan, context.PlanNote ?? "Sem plano conferível contra o diff."));
        return R(CauseKinds.Execution, "R-EXE-01", StepIds.Implementation, "Implementar o critério e acrescentar a evidência (código e teste).",
            new CauseEvidence("indicator", IndicatorIds.Plan, "O plano é conferível e o diff não traz linha nem teste ligados ao critério."));
    }

    private static Rule ExtraScopeRule(Context context, AnalysisInput input)
    {
        var version = input.Plan.Version?.ToString(CultureInfo.InvariantCulture);
        if (context.ImpactMissing)
            return R(CauseKinds.Planning, "R-PLAN-02", StepIds.TechPlan, "Mapear o impacto e atualizar o plano para prever estes arquivos, ou desfazer a mudança fora do plano.",
                new CauseEvidence("artifact", ArtifactKinds.ImpactMap, "O mapa de impacto não foi registrado: o escopo não foi previsto."));
        if (!context.PlanApproved)
            return R(CauseKinds.Planning, "R-PLAN-02", StepIds.TechPlan, "Aprovar um plano que preveja estes arquivos antes de implementar.",
                new CauseEvidence("plan", version ?? "sem-plano", "Não havia plano aprovado quando o código mudou."));
        return R(CauseKinds.Execution, "R-EXE-03", StepIds.Implementation, "Desfazer a mudança fora do plano, ou levar a mudança ao plano antes.",
            new CauseEvidence("plan", version ?? "aprovado", "O plano estava aprovado e a mudança saiu dele."));
    }

    private static Rule NotMeasurableRule(RawDivergence item) => item.IndicatorId switch
    {
        IndicatorIds.Coverage => R(CauseKinds.Context, "R-CTX-03", StepIds.Context, "Informar os critérios de aceite da tarefa.", new CauseEvidence("indicator", IndicatorIds.Coverage, item.Description)),
        IndicatorIds.Plan => R(CauseKinds.Planning, "R-PLAN-03", StepIds.TechPlan, "Registrar um plano com passos e arquivos conferíveis.", new CauseEvidence("indicator", IndicatorIds.Plan, item.Description)),
        IndicatorIds.Tests => R(CauseKinds.Validation, "R-VAL-04", StepIds.Tests, "Fornecer o insumo que falta para medir a qualidade dos testes.", new CauseEvidence("indicator", IndicatorIds.Tests, item.Description)),
        _ => R(CauseKinds.Undetermined, "R-UND-01", null, "Dizer o passo de onde recomeçar.", new CauseEvidence("indicator", item.Ref, item.Description))
    };

    private static IReadOnlyList<AffectedStep> AffectedBy(PipelineTask task, IReadOnlyList<string> starts, IReadOnlyList<Divergence> divergences)
    {
        var result = new List<AffectedStep>();
        foreach (var id in starts)
        {
            var step = task.Steps.FirstOrDefault(item => item.Id == id);
            if (step is null || step.Applicability == Applicability.Dismissed || step.State == StepStates.Pending) continue;
            var cause = divergences.FirstOrDefault(item => item.StartStep == id)?.Cause ?? "decisão da pessoa";
            if (result.All(item => item.StepId != step.Id))
                result.Add(new AffectedStep(step.Id, step.Name, step.State, $"Início da reabertura ({cause})."));
            foreach (var dependent in PipelineGuard.Dependents(task, step))
                if (result.All(item => item.StepId != dependent.Id))
                    result.Add(new AffectedStep(dependent.Id, dependent.Name, dependent.State, $"Depende da saída de '{step.Name}'."));
        }
        return [.. result.OrderBy(item => Order(task, item.StepId))];
    }

    private static IReadOnlyList<string> Proposals(IReadOnlyList<Divergence> divergences) =>
        [.. divergences.Select(item => item.Proposal).Distinct(StringComparer.Ordinal)];

    private static int Order(PipelineTask task, string stepId) => task.Steps.FirstOrDefault(step => step.Id == stepId)?.Order ?? int.MaxValue;

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];
}
