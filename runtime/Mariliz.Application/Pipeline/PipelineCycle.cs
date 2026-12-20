using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Planning;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Core.Text;

namespace Mariliz.Application.Pipeline;

/// <summary>O que aconteceu ao abrir a tarefa do ciclo para um pedido. Nunca é um erro: sem <see cref="TaskId"/>, o pedido segue e <see cref="Warning"/> diz o motivo.</summary>
/// <param name="Tracker">O que o Spock escreveu no card do provedor ao abrir a tarefa; nulo quando a atualização do card está desligada ou não se aplica.</param>
public sealed record CycleOpening(string? TaskId, string? Key, bool Created, string? Status, string? Warning, TrackerUpdate? Tracker = null);

/// <param name="Result"><c>registered</c> (artefato novo), <c>unchanged</c> (já estava registrado igual), <c>pending</c> (o Spock ainda não tem o que ler) ou <c>failed</c> (o registro recusou).</param>
/// <param name="Advanced">O passo foi a <c>done</c> nesta rodada.</param>
public sealed record CycleSyncItem(string Source, string StepId, string Result, bool Advanced, string? Code, string? Detail);

public sealed record CycleSyncOutcome(PipelineTaskView View, IReadOnlyList<CycleSyncItem> Items);

/// <summary>Grava na trilha de auditoria o que mexeu na tarefa do ciclo, com o <c>taskId</c> como <c>traceId</c>. Só ids e vocabulário fechado: nada de chave do item, título nem conteúdo.</summary>
public sealed class PipelineTrail(IAuditLog? audit)
{
    public const string TraceIdKey = "traceId";

    public void Progress(string projectId, string taskId, string outcome, string? stepId, string? kind, string? basis, string actor, string? source = null, string? runId = null, string? bootId = null)
    {
        if (audit is null) return;
        var detail = new JsonObject
        {
            ["projectId"] = projectId, [TraceIdKey] = taskId, ["outcome"] = outcome, ["actor"] = actor
        };
        if (stepId is not null) detail["step"] = stepId;
        if (kind is not null) detail["kind"] = kind;
        if (basis is not null) detail["basis"] = basis;
        if (source is not null) detail["source"] = source;
        if (runId is not null) detail["runId"] = runId;
        if (bootId is not null) detail["bootId"] = bootId;
        try
        {
            audit.Record(AuditActions.PipelineProgress, detail);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A trilha é complemento: perdê-la não pode derrubar o ciclo.
        }
    }
}

/// <summary>
/// Liga o ciclo tarefa → pull request ao que o Spock já faz: abre a tarefa quando um pedido nasce de um item (idempotente, e a falha só vira aviso) e,
/// a cada <see cref="SyncAsync"/>, lê os registros que os outros serviços já gravam (ticket preparado, entrega de contexto, plano aprovado, ambiente,
/// revisão, avaliação da entrega, pull request sincronizado) e os registra como artefato <b>observado</b>, avançando o passo quando a guarda do passo deixa.
/// Não executa agente, não escreve em tracker nem em git, não escolhe por ninguém: o que não tem produtor no Spock fica <c>pending</c> até o agente registrar
/// pelo <see cref="PipelineAgentPort"/>. A leitura é por demanda (quem chama decide quando sincronizar); nada fica observando em segundo plano.
/// </summary>
public sealed class PipelineCycle(
    PipelineService pipeline, IPipelineStore store, PipelineAttachments attachments, PipelineTrail trail, IClock clock, IPlanStore? plans = null,
    TaskProgressTracker? tracker = null)
{
    /// <summary>
    /// A ordem em que as fontes são lidas: a do ciclo, com a revisão antes dos testes e dos juízes, que leem o que ela gravou (o catálogo é a verdade; isto só diz
    /// qual adaptador leva a qual passo). Viabilidade e plano técnico são derivados por regra escrita (<c>basis=observed</c>, com o nome da regra nos fatos); o agente
    /// continua podendo declarar os dois quando a regra não tem de onde ler.
    /// </summary>
    public static readonly IReadOnlyList<(string Source, string StepId)> Feeds =
    [
        (ArtifactSources.TicketSnapshot, StepIds.Intake),
        (ArtifactSources.ContextDelivery, StepIds.Context),
        (ArtifactSources.FeasibilityRules, StepIds.Feasibility),
        (ArtifactSources.ContextKnowledge, StepIds.Knowledge),
        (ArtifactSources.ContextImpact, StepIds.Impact),
        (ArtifactSources.RiskRules, StepIds.Risk),
        (ArtifactSources.TechPlanRules, StepIds.TechPlan),
        (ArtifactSources.Plan, StepIds.PlanValidation),
        (ArtifactSources.TaskEnvironment, StepIds.Workspace),
        (ArtifactSources.BranchChanges, StepIds.Implementation),
        (ArtifactSources.Review, StepIds.CodeReview),
        (ArtifactSources.ReviewTests, StepIds.Tests),
        (ArtifactSources.ReviewJudges, StepIds.Judges),
        (ArtifactSources.HarnessEvals, StepIds.Evals),
        (ArtifactSources.DeliveryEvaluation, StepIds.Evidence),
        (ArtifactSources.PullRequest, StepIds.PullRequest)
    ];

    private static readonly IReadOnlySet<string> NotYet = new HashSet<string>(StringComparer.Ordinal)
    {
        PipelineErrors.SourceNotFound, PipelineErrors.SourceUnavailable, PipelineErrors.SourceMismatch, PipelineErrors.PlanMismatch, PipelineErrors.EvalNotRun, ProtocolErrorCodes.InvalidParams,
        Mariliz.Application.Readiness.ReadinessErrors.TaskBlocked
    };

    // Fontes que leem a revisão da tarefa: sem o passo da revisão registrado, não há o que ler (e o motor não escolhe outra por ela).
    private static readonly IReadOnlySet<string> NeedReview = new HashSet<string>(StringComparer.Ordinal)
    {
        ArtifactSources.DeliveryEvaluation, ArtifactSources.ReviewTests, ArtifactSources.ReviewJudges
    };

    // ------------------------------------------------------------------------------------------------------------------------------
    // Abrir
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Cria (ou devolve) a tarefa do item. Qualquer falha vira aviso: o pedido do usuário nunca depende do ciclo.</summary>
    public CycleOpening Open(string projectId, string key, string? request, string? runId, string actor = PipelineActors.Person, string? bootId = null)
    {
        try
        {
            var outcome = pipeline.Create(new PipelineCreateRequest(projectId, key, [], null, null, request, null, null, actor));
            var task = outcome.View.Task;
            trail.Progress(projectId, task.TaskId, outcome.Created ? "opened" : "reopened_request", null, null, null, actor, runId: runId, bootId: bootId);
            return new CycleOpening(task.TaskId, task.Key, outcome.Created, outcome.View.Status, null);
        }
        // Projeto não autorizado é erro de quem chama, não falha do ciclo: o aviso só cobre o que dá errado ao criar.
        catch (Exception ex) when (ex is not OperationCanceledException and not EngineException { Code: "PROJECT_NOT_AUTHORIZED" })
        {
            return new CycleOpening(null, key, false, null, WarningOf(ex));
        }
    }

    /// <summary>
    /// Abre a tarefa e, quando ela nasce agora e a pessoa ligou a atualização do card do provedor para este projeto, comenta e move o card. A tarefa que
    /// já existia não escreve de novo. A falha do provedor vira registro na trilha e aviso no resultado, nunca erro do pedido.
    /// </summary>
    public async Task<CycleOpening> OpenAsync(string projectId, string key, string? request, string? runId, CancellationToken ct, string? bootId = null)
    {
        var opening = Open(projectId, key, request, runId, bootId: bootId);
        if (!opening.Created || opening.TaskId is null || tracker is null) return opening;

        TrackerUpdate? update;
        try
        {
            update = await tracker.AnnounceStartAsync(projectId, key, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            update = new TrackerUpdate(TrackerUpdate.Failed, false, null, "Não foi possível atualizar o card do provedor agora.");
        }

        if (update is null) return opening;
        trail.Progress(projectId, opening.TaskId, update.State == TrackerUpdate.Failed ? "tracker_failed" : "tracker_updated", null, null, null, PipelineActors.Person, runId: runId, bootId: bootId);
        return opening with { Tracker = update };
    }

    /// <summary>Uma tarefa por item selecionado da versão aprovada do plano, cada uma ligada a ela. Só a versão mais recente e aprovada abre tarefa.</summary>
    public async Task<IReadOnlyList<CycleOpening>> OpenForPlanAsync(string projectId, string planId, int version, CancellationToken ct)
    {
        if (plans is null || !PlanIds.IsValid(planId)) return [];
        PlanVersionRecord? record;
        try
        {
            var versions = plans.Versions(projectId, planId);
            record = versions.FirstOrDefault(item => item.Version == version);
            if (record is null || record.Status != PlanStatuses.Approved || record.Version != versions[^1].Version) return [];
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException)
        {
            return [];
        }

        var openings = new List<CycleOpening>();
        foreach (var key in record.Content.Selection.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var outcome = pipeline.Create(new PipelineCreateRequest(projectId, key, [], null, null, null, planId, version, PipelineActors.Person));
                var task = outcome.View.Task;
                trail.Progress(projectId, task.TaskId, outcome.Created ? "opened_from_plan" : "linked_to_plan", null, null, null, PipelineActors.Person);
                await SyncAsync(projectId, task.TaskId, null, [ArtifactSources.Plan], null, ct);
                openings.Add(new CycleOpening(task.TaskId, task.Key, outcome.Created, outcome.View.Status, null));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                openings.Add(new CycleOpening(null, key, false, null, WarningOf(ex)));
            }
        }
        return openings;
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Sincronizar
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <param name="sources">Quais adaptadores ler; nulo lê todos, na ordem do ciclo.</param>
    /// <param name="branch">A branch que o pedido escolheu para a tarefa: sem ela, o ambiente só é lido depois de a branch estar ligada à tarefa.</param>
    public async Task<CycleSyncOutcome> SyncAsync(string projectId, string? taskId, string? key, IReadOnlyCollection<string>? sources, string? branch, CancellationToken ct)
    {
        var view = pipeline.Get(projectId, taskId, key);
        if (branch is not null) branch = PipelineInput.Branch(branch, "branch");
        var wanted = sources ?? [.. Feeds.Select(feed => feed.Source)];
        if (wanted.Any(source => Feeds.All(feed => feed.Source != source)))
            throw new EngineException(ProtocolErrorCodes.InvalidParams, $"'sources' aceita só: {string.Join(", ", Feeds.Select(feed => feed.Source))}.");
        var items = new List<CycleSyncItem>();

        foreach (var (source, stepId) in Feeds.Where(feed => wanted.Contains(feed.Source, StringComparer.Ordinal)))
        {
            ct.ThrowIfCancellationRequested();
            var step = PipelineGuard.Step(view.Task, stepId);
            if (step.Applicability == Applicability.Dismissed || step.State is StepStates.Skipped)
            {
                items.Add(new CycleSyncItem(source, stepId, "pending", false, null, $"O passo '{step.Name}' está dispensado para esta tarefa."));
                continue;
            }
            // O pedido atual usa outra branch que a da tarefa (o título mudou e o ambiente é outro): a tarefa acompanha o ambiente atual, às claras.
            if (source == ArtifactSources.TaskEnvironment && branch is not null && view.Task.Branch is { } bound && !string.Equals(bound, branch, StringComparison.Ordinal))
            {
                var followed = await FollowEnvironmentAsync(view, stepId, branch, ct);
                items.Add(followed.Item);
                view = followed.View;
                continue;
            }

            if (step.State is StepStates.Done)
            {
                items.Add(new CycleSyncItem(source, stepId, "unchanged", false, null, null));
                continue;
            }

            // A avaliação da entrega lê o git; os testes e os juízes leem o que a revisão gravou: só vale a pena depois de haver uma revisão da tarefa registrada.
            if (NeedReview.Contains(source) && PipelineGuard.LatestOf(view.Task, ArtifactKinds.ReviewReport) is null)
            {
                items.Add(new CycleSyncItem(source, stepId, "pending", false, null, "Falta a revisão de código da tarefa."));
                continue;
            }

            try
            {
                var outcome = await pipeline.RegisterAsync(Request(view.Task, stepId, source, branch), ct);
                view = outcome.View;
                var latest = PipelineGuard.Step(view.Task, stepId);
                if (outcome.Created) trail.Progress(projectId, view.Task.TaskId, "registered", stepId, latest.Output, ArtifactBasis.Observed, PipelineActors.Engine, source);
                items.Add(new CycleSyncItem(source, stepId, outcome.Created ? "registered" : "unchanged", false, null, null));
            }
            catch (EngineException ex) when (NotYet.Contains(ex.Code))
            {
                items.Add(new CycleSyncItem(source, stepId, "pending", false, ex.Code, ex.Message));
            }
            catch (EngineException ex)
            {
                items.Add(new CycleSyncItem(source, stepId, "failed", false, ex.Code, ex.Message));
            }
        }

        var advanced = Advance(projectId, view.Task.TaskId);
        view = pipeline.Get(projectId, view.Task.TaskId, null);
        return new CycleSyncOutcome(view, [.. items.Select(item => advanced.Contains(item.StepId) ? item with { Advanced = true } : item)]);
    }

    // Religa a tarefa ao ambiente do pedido atual quando o motor deixa (mesma tarefa, ambiente existente, passo ainda não concluído). Quando não deixa, a ligação
    // fica como estava e o item diz por quê: nunca se troca em silêncio, e nunca se adota o ambiente de outra tarefa.
    private async Task<(CycleSyncItem Item, PipelineTaskView View)> FollowEnvironmentAsync(PipelineTaskView view, string stepId, string branch, CancellationToken ct)
    {
        var task = view.Task;
        var bound = task.Branch!;
        try
        {
            var outcome = await pipeline.RebindEnvironmentAsync(task.ProjectId, task.TaskId, branch, PipelineActors.Engine, ct);
            trail.Progress(task.ProjectId, task.TaskId, "environment_rebound", stepId, ArtifactKinds.TaskEnvironment, ArtifactBasis.Observed, PipelineActors.Engine, ArtifactSources.TaskEnvironment);
            return (new CycleSyncItem(ArtifactSources.TaskEnvironment, stepId, "registered", false, null,
                $"A tarefa passou da branch '{bound}' para a '{branch}', o ambiente do pedido atual."), outcome.View);
        }
        catch (EngineException ex) when (NotYet.Contains(ex.Code))
        {
            return (new CycleSyncItem(ArtifactSources.TaskEnvironment, stepId, "pending", false, ex.Code,
                $"O pedido atual usa a branch '{branch}', cujo ambiente ainda não existe: a tarefa segue ligada à '{bound}', de um pedido anterior. Prepare o ambiente deste pedido."), view);
        }
        catch (EngineException ex)
        {
            return (new CycleSyncItem(ArtifactSources.TaskEnvironment, stepId, "failed", false, ex.Code, ex.Message), view);
        }
    }

    // Conclui, em ordem, todo passo que já tem a saída registrada e que a guarda deixa terminar. O ator é o de quem produziu o artefato: o motor para o que ele
    // observou, o agente para o que declarou, e a pessoa só para a aprovação do plano que o motor leu do registro (a decisão foi dela, na tela).
    private HashSet<string> Advance(string projectId, string taskId)
    {
        var done = new HashSet<string>(StringComparer.Ordinal);
        for (var round = 0; round < PipelineCatalog.All.Count; round++)
        {
            var view = pipeline.Get(projectId, taskId, null);
            var next = view.Task.Steps.OrderBy(step => step.Order).FirstOrDefault(step =>
                step.Applicability != Applicability.Dismissed && step.State is StepStates.Pending or StepStates.Running
                && view.Readiness.First(item => item.StepId == step.Id).CanComplete && ActorFor(view.Task, step) is not null);
            if (next is null) break;
            var actor = ActorFor(view.Task, next)!;
            try
            {
                pipeline.Advance(projectId, taskId, next.Id, StepStates.Done, ReasonFor(next), actor);
                trail.Progress(projectId, taskId, "advanced", next.Id, next.Output, null, actor);
                done.Add(next.Id);
            }
            catch (EngineException)
            {
                break;
            }
        }
        return done;
    }

    private static string? ActorFor(PipelineTask task, PipelineStep step)
    {
        var artifact = PipelineGuard.LatestOf(task, step.Output);
        if (artifact is null || artifact.StepId != step.Id) return null;
        return step.Owner switch
        {
            StepOwners.Person => artifact.Basis == ArtifactBasis.Observed && artifact.Source == ArtifactSources.Plan ? PipelineActors.Person : null,
            StepOwners.Agent => artifact.RegisteredBy == PipelineActors.Agent ? PipelineActors.Agent : artifact.Basis == ArtifactBasis.Observed ? PipelineActors.Engine : null,
            _ => artifact.Basis == ArtifactBasis.Observed || artifact.RegisteredBy == PipelineActors.Agent ? PipelineActors.Engine : null
        };
    }

    private static string? ReasonFor(PipelineStep step) =>
        step.Owner == StepOwners.Person ? "A aprovação do plano foi lida do registro do plano (EP-3): a decisão é da pessoa, tomada na tela." : null;

    private static PipelineRegisterRequest Request(PipelineTask task, string stepId, string source, string? branch) =>
        new(task.ProjectId, task.TaskId, stepId, source, PipelineActors.Engine, null, null, new Dictionary<string, string>(), null, null,
            source == ArtifactSources.TaskEnvironment ? branch ?? task.Branch : null, null, null, null, null);

    // ------------------------------------------------------------------------------------------------------------------------------
    // Passagem ao agente
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Registra que a tarefa foi levada ao agente (<c>agent_handoff</c>): o hash cobre a tarefa, a branch, a worktree e o pacote de contexto que valia; o texto
    /// do pedido nunca entra. É o que fecha o <c>handoff_not_recorded</c> do Execution Trace.
    /// </summary>
    public AttachOutcome RecordHandoff(string projectId, string? taskId, string? key, string? agent)
    {
        var view = pipeline.Get(projectId, taskId, key);
        var task = view.Task;
        pipeline.RequireReleased(task, "levá-la ao agente");
        var context = PipelineGuard.LatestOf(task, ArtifactKinds.ContextPackage);
        var hash = Hashing.Sha256($"{task.TaskId}\n{task.Branch}\n{task.WorktreePath}\n{context?.Hash}");
        var facts = new Dictionary<string, string> { ["agent"] = HandoffAgent(agent) };
        var outcome = attachments.Attach(projectId, task.TaskId, AuxiliaryArtifactKinds.AgentHandoff, hash, $"handoff-{task.TaskId}", facts, PipelineActors.Person);
        if (outcome is { Registered: true, Changed: true })
            trail.Progress(projectId, task.TaskId, "handoff", PipelineAttachments.AnchorStep, AuxiliaryArtifactKinds.AgentHandoff, ArtifactBasis.Observed, PipelineActors.Person);
        return outcome;
    }

    private static string HandoffAgent(string? agent) =>
        agent is { Length: > 0 and <= 32 } && agent.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ? agent.ToLowerInvariant() : "unknown";

    private static string WarningOf(Exception ex) => ex is EngineException engine
        ? $"A tarefa do ciclo não foi aberta ({engine.Code}): o pedido segue sem ela."
        : "A tarefa do ciclo não foi aberta agora: o pedido segue sem ela.";
}
