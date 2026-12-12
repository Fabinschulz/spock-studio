using Mariliz.Application.Boot;
using Mariliz.Application.Mcp;
using Mariliz.Application.Quality;

namespace Mariliz.Application.Trace;

// O brief que o spock_boot entregou nesta sessão, como a auditoria o guarda: só vocabulário fechado.
internal sealed record TraceBrief(string Kind, string Risk, IReadOnlyList<string> Steps, IReadOnlyList<string> Required);

// O que o Spock sabe de uma decisão da pessoa sobre uma revisão da sessão.
internal sealed record TraceDecision(DateTimeOffset At, string ReviewId, string Name);

// Estado e lacunas saem só do que foi visto, e cada regra diz o que viu. Quem não aparece aqui não foi visto, não necessariamente não aconteceu:
// por isso as lacunas falam em "não visto".
internal static class TraceJudgement
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromHours(24);

    // O passo do brief que uma chamada de ferramenta cumpre. "tests" fica de fora: o Spock não roda os testes pelo MCP e não vê quem os rodou.
    private static readonly IReadOnlyDictionary<string, string> StepTools = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["context"] = ContextBootstrapTool.Name,
        ["impact"] = ImpactTool.Name,
        ["version_check"] = VersionCheckTool.Name,
        ["architecture_reference"] = ArchitectureReferenceTool.Name,
        ["delivery"] = DeliveryCheckTool.Name,
        ["decisions"] = "decisions",
        ["architecture_assessment"] = "spock_architecture_assessment_prepare",
        [TaskBriefComposer.KnowledgeStepId] = KnowledgeProposeTool.Name
    };

    public static (TracePlan? Plan, IReadOnlyList<string> Missing) Plan(TraceBrief? brief, IReadOnlyList<TraceStep> steps)
    {
        if (brief is null) return (null, []);
        bool Seen(string id) => id switch
        {
            "review" => steps.Any(step => step.Kind == TraceStepKinds.Review),
            TaskBriefComposer.KnowledgeStepId => steps.Any(step => step is { Kind: TraceStepKinds.Tool, Name: KnowledgeProposeTool.Name, Outcome: "ok" }),
            "context" => steps.Any(step => step.Kind == TraceStepKinds.Context || step is { Kind: TraceStepKinds.Tool, Name: ContextBootstrapTool.Name }),
            _ => StepTools.TryGetValue(id, out var tool) && steps.Any(step => step.Kind == TraceStepKinds.Tool && step.Name == tool)
        };
        var done = brief.Steps.Where(Seen).ToList();
        var missing = brief.Required.Where(id => !Seen(id) && (id == "review" || StepTools.ContainsKey(id))).ToList();
        return (new TracePlan(brief.Steps, brief.Required, done), missing);
    }

    public static (string State, IReadOnlyList<string> Gaps) Judge(
        IReadOnlyList<TraceStep> steps, IReadOnlyList<TraceDecision> decisions, IReadOnlyList<string> missingRequired, bool bootRecordGone, bool overlapping, DateTimeOffset now)
    {
        var gaps = missingRequired.Select(id => $"required_step_not_seen:{id}").ToList();

        var reviews = steps.Where(step => step.Kind == TraceStepKinds.Review).OrderBy(step => step.At).ToList();
        var lastReview = reviews.Count > 0 ? reviews[^1] : null;
        var changesRead = steps.Where(step => step is { Kind: TraceStepKinds.Tool, Name: GitChangesTool.Name }).Select(step => (DateTimeOffset?)step.At).Max();
        var fixAsked = decisions.Where(decision => decision.Name == "fix_requested").Select(decision => (DateTimeOffset?)decision.At).Max();

        var editsAfterReview = false;
        if (changesRead is { } read && (lastReview is null || read > lastReview.At))
        {
            editsAfterReview = true;
            gaps.Add("review_not_run_after_changes");
        }
        if (fixAsked is { } asked && lastReview is not null && asked > lastReview.At)
        {
            editsAfterReview = true;
            gaps.Add("fix_requested_not_rechecked");
        }
        if (lastReview is { Outcome: ReviewVerdicts.Rejected } && !editsAfterReview) gaps.Add("last_review_rejected");
        if (bootRecordGone) gaps.Add("boot_record_not_found");
        if (overlapping) gaps.Add("overlapping_connections");

        var delivered = lastReview?.Ref is { } id && decisions.Any(decision => decision.ReviewId == id && decision.Name == "delivery_approved" && decision.At >= lastReview.At);
        var lastActivity = steps.Count == 0 ? now : steps.Max(step => step.At);

        var state = editsAfterReview ? TraceStates.Implementing
            : delivered ? TraceStates.Delivered
            : lastReview is not null ? TraceStates.Verifying
            : TraceStates.Open;
        // Pendência é o que o próprio trace diz que falta: um aviso de janela ambígua ou de registro podado não faz uma tarefa parada virar abandonada.
        var pending = gaps.Any(gap => gap is not ("overlapping_connections" or "boot_record_not_found"));
        if (state != TraceStates.Delivered && now - lastActivity > StaleAfter) state = pending ? TraceStates.Abandoned : TraceStates.Closed;
        return (state, gaps);
    }
}
