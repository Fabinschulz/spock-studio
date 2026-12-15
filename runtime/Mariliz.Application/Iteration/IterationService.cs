using System.Text.Json;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Planning;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;

namespace Mariliz.Application.Iteration;

public sealed record ScopeAddInput(string Key, string Title);

/// <param name="ReopenFrom">Um passo de onde recomeçar, escolhido pela pessoa; vale além do que a análise indicar.</param>
/// <param name="MaxIterations">Sobe (ou fixa) o limite de iterações da tarefa; é uma decisão registrada junto da rejeição.</param>
public sealed record DecisionRequest(
    string ProjectId,
    string TaskId,
    string Kind,
    string? Actor,
    string? Reason,
    string? Problem,
    string? Expected,
    string? Guidance,
    IReadOnlyList<DivergenceRef> Evidence,
    string? ReopenFrom,
    IReadOnlyList<string> ScopeRemove,
    IReadOnlyList<ScopeAddInput> ScopeAdd,
    int? MaxIterations);

/// <summary>
/// O ciclo de rejeição e iteração. A pessoa aprova a avaliação do Spock, pede alterações ou rejeita a implementação; as duas últimas fecham a
/// iteração, recebem uma análise crítica determinística (<see cref="IterationAnalyzer"/>) e reabrem só os passos que a divergência afeta, pelo
/// <see cref="PipelineService.Reopen"/> do ciclo. Nada aqui apaga o que a execução anterior produziu: o ciclo marca os artefatos como substituídos e a
/// decisão guarda o retrato deles. Aprovar a avaliação não aprova o pull request nem faz o merge: isso é do provedor Git, e nenhuma operação
/// daqui o toca.
/// </summary>
public sealed class IterationService(
    WorkspaceAuthorizer workspace, IPipelineStore pipelineStore, PipelineService pipeline, IIterationStore store, IIterationEvidence evidence, IClock clock,
    PlanningService? planning = null, int defaultMaxIterations = IterationLimits.DefaultMaxIterations, IIterationLessonSink? lessons = null)
{
    public const int MinReason = 10;

    private static readonly string[] OutsideSpock = ["approve_pull_request", "merge"];

    public IterationView Get(string projectId, string taskId)
    {
        workspace.RequireRoot(projectId);
        RequireTaskId(taskId);
        return pipelineStore.Locked(projectId, () =>
        {
            var task = Require(projectId, taskId);
            return ViewOf(Load(task));
        });
    }

    /// <summary>A análise crítica da entrega como ela está agora. Só lê e calcula: nada é gravado nem reaberto.</summary>
    public async Task<CriticalAnalysis> AnalyzeAsync(string projectId, string taskId, IReadOnlyList<DivergenceRef> reported, string? reopenFrom, CancellationToken ct)
    {
        workspace.RequireRoot(projectId);
        RequireTaskId(taskId);
        var cleaned = Evidence(reported);
        var (task, doc) = pipelineStore.Locked(projectId, () => { var found = Require(projectId, taskId); return (found, Load(found)); });
        var chosen = Chosen(task, reopenFrom);
        var facts = await evidence.ReadAsync(task, null, ct);
        return IterationAnalyzer.Analyze(new AnalysisInput(task, Current(doc), facts.Evaluation, facts.Plan, cleaned, chosen, false));
    }

    public async Task<DecisionOutcome> DecideAsync(DecisionRequest request, CancellationToken ct)
    {
        workspace.RequireRoot(request.ProjectId);
        RequireTaskId(request.TaskId);
        var kind = request.Kind;
        if (!DecisionKinds.All.Contains(kind, StringComparer.Ordinal)) throw Invalid($"'kind' precisa ser um destes: {string.Join(", ", DecisionKinds.All)}.");
        var actor = PipelineInput.Actor(request.Actor);
        if (actor != PipelineActors.Person)
            throw new EngineException(IterationErrors.PersonRequired, "Aprovar a avaliação, pedir alterações e rejeitar são decisões da pessoa: o agente não decide no lugar dela.");

        var closing = DecisionKinds.Closes(kind);
        var reason = Reason(request.Reason, "reason", required: true);
        var problem = closing ? Reason(request.Problem, "problem", required: true) : OptionalText(request.Problem, "problem");
        var expected = closing ? Reason(request.Expected, "expected", required: true) : OptionalText(request.Expected, "expected");
        var guidance = OptionalText(request.Guidance, "guidance");
        var refs = Evidence(request.Evidence);
        var scopeRemove = request.ScopeRemove.Select(key => PipelineInput.Key(key, "scopeRemove")).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var scopeAdd = request.ScopeAdd.Select(item => new ScopeAdd(PipelineInput.Key(item.Key, "scopeAdd.key"), Reason(item.Title, "scopeAdd.title", required: true))).DistinctBy(item => item.Key, StringComparer.OrdinalIgnoreCase).ToList();
        if (scopeRemove.Count + scopeAdd.Count > IterationLimits.MaxScopeKeys) throw Invalid($"A mudança de escopo passa de {IterationLimits.MaxScopeKeys} chaves.");
        if (!closing && (scopeRemove.Count > 0 || scopeAdd.Count > 0 || request.ReopenFrom is not null || request.MaxIterations is not null))
            throw Invalid("Escopo, passo de recomeço e limite de iterações só se informam ao pedir alterações ou rejeitar.");
        if (request.MaxIterations is { } wanted && (wanted < 1 || wanted > IterationLimits.HardMaxIterations))
            throw Invalid($"'maxIterations' precisa ser de 1 a {IterationLimits.HardMaxIterations}.");

        var (task, doc) = pipelineStore.Locked(request.ProjectId, () => { var found = Require(request.ProjectId, request.TaskId); return (found, Load(found)); });
        var chosen = Chosen(task, request.ReopenFrom);
        if (scopeRemove.Any(key => task.Keys.Contains(key, StringComparer.OrdinalIgnoreCase)))
            throw Invalid("A chave da própria tarefa não sai da seleção do plano.");
        var scopeChanged = scopeRemove.Count > 0 || scopeAdd.Count > 0;
        if (scopeChanged && task.Plan is null) throw new EngineException(IterationErrors.NoPlan, "A tarefa não está ligada a um plano do EP-3: não há versão para gerar. Ligue a tarefa ao plano antes de mudar o escopo.");
        if (scopeChanged && planning is null) throw new EngineException(PipelineErrors.SourceUnavailable, "Este motor não tem o planejamento ligado ao ciclo.");

        var contentKey = KeyOf(kind, reason, problem, expected, guidance, refs, chosen, scopeRemove, scopeAdd);
        if (doc.Decisions.LastOrDefault() is { } last && last.Key == contentKey && !task.Artifacts.Any(item => item.RegisteredAt > last.At))
        {
            // O mesmo pedido de novo, sem que o ciclo tenha andado desde então: é a mesma decisão (resposta perdida, clique repetido).
            if (last.State == DecisionStates.Recorded) last = await ApplyAsync(request.ProjectId, request.TaskId, last, ct);
            Offer(request.ProjectId, request.TaskId, last);
            return new DecisionOutcome(last, ViewNow(request.ProjectId, request.TaskId), false);
        }

        var iteration = Current(doc);
        var max = Math.Max(doc.MaxIterations, request.MaxIterations ?? 0);
        if (closing && iteration >= max)
            throw new EngineException(IterationErrors.LimitReached,
                $"A tarefa já está na iteração {iteration} de {max}: o limite foi atingido. Uma pessoa precisa assumir à mão, ou subir o limite de propósito ('maxIterations') ao rejeitar.");

        var facts = await evidence.ReadAsync(task, null, ct);
        if (kind == DecisionKinds.ApproveEvaluation)
        {
            var gates = facts.Evaluation?.Gates.Outcome ?? throw new EngineException(IterationErrors.NoEvaluation, $"Não há avaliação final para aprovar: {facts.Note ?? "a tarefa não tem revisão registrada."}");
            if (gates == "blocked")
                throw new EngineException(IterationErrors.GatesBlocked, "Um gate bloqueante falhou na avaliação final: não se aprova a avaliação com gate bloqueado. Peça alterações ou rejeite.");
            return await RecordAsync(request.ProjectId, request.TaskId, Build(task, kind, contentKey, iteration, max, reason, problem, expected, guidance, refs, facts, null, null, DecisionStates.Applied), null, ct);
        }

        var personSteps = new List<string>(chosen);
        if (scopeChanged) personSteps.Add(StepIds.TechPlan);
        var input = new AnalysisInput(task, iteration, facts.Evaluation, facts.Plan, refs, personSteps, kind == DecisionKinds.Reject);
        var analysis = IterationAnalyzer.Analyze(input);
        // Causa indeterminada e a pessoa não disse de onde recomeçar: a implementação é o que ela pediu para mudar, e a regra diz isso no resultado.
        if (analysis.StartSteps.Count == 0) analysis = IterationAnalyzer.Analyze(input with { ForceImplementation = true });
        var scope = scopeChanged ? new ScopeChange(scopeRemove, scopeAdd, task.Plan!.PlanId, task.Plan.Version, null) : null;
        var record = Build(task, kind, contentKey, iteration, max, reason, problem, expected, guidance, refs, facts, analysis, scope, DecisionStates.Recorded);
        var saved = await RecordAsync(request.ProjectId, request.TaskId, record, max, ct);
        return saved;
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Gravar e aplicar
    // ------------------------------------------------------------------------------------------------------------------------------

    private async Task<DecisionOutcome> RecordAsync(string projectId, string taskId, DecisionRecord record, int? max, CancellationToken ct)
    {
        pipelineStore.Locked(projectId, () =>
        {
            var task = Require(projectId, taskId);
            var doc = Load(task);
            var now = clock.UtcNow;
            var stamped = record with { At = now };
            store.Save(doc with { MaxIterations = max ?? doc.MaxIterations, UpdatedAt = now, Decisions = Trim([.. doc.Decisions, stamped]) });
            return 0;
        });
        var current = pipelineStore.Locked(projectId, () => Load(Require(projectId, taskId)).Decisions.Last(item => item.Id == record.Id));
        if (current.State == DecisionStates.Recorded) current = await ApplyAsync(projectId, taskId, current, ct);
        Offer(projectId, taskId, current);
        return new DecisionOutcome(current, ViewNow(projectId, taskId), true);
    }

    // Aplica o que a decisão pede, nesta ordem: a nova versão do plano (se o escopo mudou) e a reabertura dos passos. Cada etapa grava o que fez antes da
    // seguinte; se o app fechar no meio, repetir o mesmo pedido retoma de onde parou, sem reabrir duas vezes nem criar outra versão do plano.
    private async Task<DecisionRecord> ApplyAsync(string projectId, string taskId, DecisionRecord record, CancellationToken ct)
    {
        var current = record;
        if (current.Scope is { NewVersion: null } scope && planning is not null)
        {
            var outcome = await planning.AdjustAsync(projectId, scope.PlanId!, scope.FromVersion!.Value,
                [.. scope.Add.Select(item => new PlanItemInput(item.Key, item.Title, "task", "medium", "To Do", Mariliz.Application.Planning.StatusCategories.Todo, "", [], [], null, [], [], []))], scope.Remove, ct);
            current = Update(projectId, taskId, current, item => item with { Scope = scope with { NewVersion = outcome.Plan.Version } });
            var taskKey = Require(projectId, taskId).Key;
            pipeline.Create(new PipelineCreateRequest(projectId, taskKey, [], null, null, null, outcome.Plan.PlanId, outcome.Plan.Version, PipelineActors.Person));
        }

        var reopened = new List<ReopenedStep>(current.Reopened);
        var why = $"Iteração {current.Iteration} {(current.Kind == DecisionKinds.Reject ? "rejeitada" : "com alterações pedidas")}: {Clip(current.Reason, 400)}";
        foreach (var stepId in record.Analysis!.StartSteps)
        {
            if (reopened.Any(item => item.StepId == stepId)) continue;
            var view = pipeline.Get(projectId, taskId, null);
            var step = view.Task.Steps.First(item => item.Id == stepId);
            if (step.Applicability == Applicability.Dismissed) { reopened.Add(new ReopenedStep(stepId, ReopenResults.Dismissed, step.ApplicabilityReason)); continue; }
            if (step.State == StepStates.Pending) { reopened.Add(new ReopenedStep(stepId, ReopenResults.AlreadyPending, "Já estava pendente (reaberto pela cascata de outro passo).")); continue; }
            try
            {
                pipeline.Reopen(projectId, taskId, stepId, why, PipelineActors.Person);
                reopened.Add(new ReopenedStep(stepId, ReopenResults.Reopened, "Reaberto com a cascata do EP-7."));
            }
            catch (EngineException ex) when (ex.Code == PipelineErrors.TransitionInvalid)
            {
                reopened.Add(new ReopenedStep(stepId, ReopenResults.AlreadyPending, ex.Message));
            }
        }
        return Update(projectId, taskId, current, item => item with { Reopened = reopened, State = DecisionStates.Applied });
    }

    private DecisionRecord Update(string projectId, string taskId, DecisionRecord record, Func<DecisionRecord, DecisionRecord> change) =>
        pipelineStore.Locked(projectId, () =>
        {
            var task = Require(projectId, taskId);
            var doc = Load(task);
            var updated = change(doc.Decisions.First(item => item.Id == record.Id));
            store.Save(doc with { UpdatedAt = clock.UtcNow, Decisions = [.. doc.Decisions.Select(item => item.Id == record.Id ? updated : item)] });
            return updated;
        });

    private static DecisionRecord Build(
        PipelineTask task, string kind, string key, int iteration, int max, string reason, string? problem, string? expected, string? guidance,
        IReadOnlyList<DivergenceRef> refs, IterationFacts facts, CriticalAnalysis? analysis, ScopeChange? scope, string state) =>
        new("dec-" + Hashing.Sha256($"{key}|{iteration}")[..12], key, iteration, kind, state, default, PipelineActors.Person, reason, problem, expected, guidance, refs,
            facts.Evaluation?.ReviewId, facts.Evaluation?.InputsHash, facts.Evaluation?.Gates.Outcome, facts.Plan.Version,
            analysis, Snapshot(task), [], scope, max);

    // A rejeição só gera uma lição proposta, na camada da tarefa; falhar em propor não desfaz a decisão da pessoa.
    private void Offer(string projectId, string taskId, DecisionRecord record)
    {
        if (lessons is null || !DecisionKinds.Closes(record.Kind) || record.State != DecisionStates.Applied) return;
        try { lessons.OnDecisionClosed(projectId, taskId, record); }
        catch (EngineException) { }
    }

    // O retrato do que existia quando a pessoa decidiu: reabrir o passo marca o artefato como substituído, e este registro é o que prova o que havia.
    private static IReadOnlyList<PreservedArtifact> Snapshot(PipelineTask task) =>
        [.. task.Artifacts.Where(item => !item.Superseded).Select(item => new PreservedArtifact(item.Id, item.StepId, item.Kind, item.Hash, item.Ref))];

    // ------------------------------------------------------------------------------------------------------------------------------
    // Leitura e validação
    // ------------------------------------------------------------------------------------------------------------------------------

    private IterationView ViewOf(TaskIterations doc)
    {
        var iteration = Current(doc);
        return new IterationView(doc.TaskId, iteration, doc.MaxIterations, iteration >= doc.MaxIterations, doc.Decisions, OutsideSpock);
    }

    private IterationView ViewNow(string projectId, string taskId) => ViewOf(pipelineStore.Locked(projectId, () => Load(Require(projectId, taskId))));

    private static int Current(TaskIterations doc) => 1 + doc.Decisions.Count(item => DecisionKinds.Closes(item.Kind));

    private TaskIterations Load(PipelineTask task) =>
        store.Find(task.ProjectId, task.TaskId) ?? new TaskIterations(IterationContract.Version, task.ProjectId, task.TaskId, defaultMaxIterations, clock.UtcNow, []);

    private static IReadOnlyList<DecisionRecord> Trim(IReadOnlyList<DecisionRecord> decisions) =>
        decisions.Count <= IterationLimits.MaxDecisions ? decisions : [.. decisions.Skip(decisions.Count - IterationLimits.MaxDecisions)];

    private PipelineTask Require(string projectId, string taskId) => pipelineStore.Find(projectId, taskId)
        ?? throw new EngineException(PipelineErrors.NotFound, $"A tarefa '{taskId}' não existe neste projeto.");

    private static void RequireTaskId(string taskId)
    {
        if (!PipelineIds.IsValid(taskId)) throw Invalid("'taskId' fora do formato esperado.");
    }

    private static IReadOnlyList<string> Chosen(PipelineTask task, string? stepId)
    {
        if (stepId is null) return [];
        var step = task.Steps.FirstOrDefault(item => item.Id == stepId)
            ?? throw new EngineException(IterationErrors.StepInvalid, $"'reopenFrom' precisa ser um destes: {string.Join(", ", task.Steps.Select(item => item.Id))}.");
        if (step.Applicability == Applicability.Dismissed)
            throw new EngineException(IterationErrors.StepInvalid, $"O passo '{step.Name}' está dispensado pela política ({step.ApplicabilityReason}): não se reabre.");
        return [step.Id];
    }

    private static IReadOnlyList<DivergenceRef> Evidence(IReadOnlyList<DivergenceRef> items)
    {
        if (items.Count > IterationLimits.MaxEvidence) throw Invalid($"'evidence' passa de {IterationLimits.MaxEvidence} itens.");
        return [.. items.Select(item =>
        {
            if (!DivergenceRefKinds.All.Contains(item.Kind, StringComparer.Ordinal)) throw Invalid($"'evidence.kind' precisa ser um destes: {string.Join(", ", DivergenceRefKinds.All)}.");
            var reference = PipelineInput.Ref(item.Ref, "evidence.ref");
            // O caminho vai por referência relativa: nada de caminho absoluto, de unidade nem de subida de pasta.
            if (reference.StartsWith('/') || (reference.Length > 1 && reference[1] == ':')) throw Invalid("'evidence.ref' não leva caminho absoluto.");
            return new DivergenceRef(item.Kind, reference, PipelineInput.OptionalReason(item.Note, "evidence.note") ?? "");
        }).DistinctBy(item => (item.Kind, item.Ref))];
    }

    private static string Reason(string? text, string field, bool required)
    {
        var clean = PipelineInput.Reason(text, field);
        if (required && clean.Length < MinReason) throw Invalid($"'{field}' precisa ter ao menos {MinReason} caracteres.");
        return clean;
    }

    private static string? OptionalText(string? text, string field) => string.IsNullOrWhiteSpace(text) ? null : PipelineInput.Reason(text, field);

    private static string KeyOf(string kind, string reason, string? problem, string? expected, string? guidance, IReadOnlyList<DivergenceRef> refs, IReadOnlyList<string> chosen,
        IReadOnlyList<string> remove, IReadOnlyList<ScopeAdd> add) =>
        Hashing.Sha256(JsonSerializer.Serialize(new
        {
            kind, reason, problem, expected, guidance, refs = refs.OrderBy(item => item.Kind, StringComparer.Ordinal).ThenBy(item => item.Ref, StringComparer.Ordinal),
            chosen, remove = remove.Order(StringComparer.OrdinalIgnoreCase), add = add.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
        }, IntegrationJson.Options));

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];

    private static EngineException Invalid(string message) => new(ProtocolErrorCodes.InvalidParams, message);
}
