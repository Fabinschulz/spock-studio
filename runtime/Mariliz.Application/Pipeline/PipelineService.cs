using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Management;
using Mariliz.Application.Planning;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;
using static Mariliz.Application.Protocol.ProtocolErrors;

namespace Mariliz.Application.Pipeline;

public sealed record PipelineCreateRequest(
    string ProjectId, string Key, IReadOnlyList<string> RelatedKeys, string? Kind, string? Risk, string? Request, string? PlanId, int? PlanVersion, string Actor);

/// <param name="Source"><c>declared</c> (o chamador diz tipo e hash) ou um adaptador de <see cref="ArtifactSources.Adapters"/> (o motor lê o registro).</param>
/// <param name="Kind">Só no passo <c>risk</c>: o tipo da tarefa que o brief apurou; reclassifica a tarefa e recalcula quais passos se aplicam.</param>
public sealed record PipelineRegisterRequest(
    string ProjectId, string TaskId, string StepId, string Source, string Actor,
    string? Hash, string? Ref, IReadOnlyDictionary<string, string> Facts, int? PrNumber, string? PrUrl, string? Branch,
    string? SourceId, int? SourceVersion, string? Kind, string? Risk);

/// <summary>
/// A tarefa do ciclo tarefa → pull request: a entidade, a máquina de estados dos 16 passos e a guarda que impede um passo de ser dado por feito sem
/// a saída registrada. Só guarda referências (tipo, hash, onde achar); não executa agente, não cria worktree, não abre pull request e não
/// escreve em tracker nem em git. Tudo o que muda a tarefa roda sob a trava do store: ler, conferir e gravar de uma vez.
/// </summary>
public sealed class PipelineService(
    WorkspaceAuthorizer workspace, IPipelineStore store, IClock clock, IPipelineEvidence? evidence = null, IPlanStore? plans = null,
    Mariliz.Application.Readiness.IReadinessGate? readiness = null, Mariliz.Application.Readiness.IReadinessSpecSync? specSync = null)
{
    // Com o ambiente da tarefa registrado, o histórico da prontidão que estava só nesta máquina vai para a spec da tarefa, na branch. Uma falha aqui fica dita no
    // estado da spec e não desfaz o registro do ambiente.
    private async Task<PipelineOutcome> WithSpecAsync(PipelineOutcome outcome, string stepId, CancellationToken ct)
    {
        if (stepId != StepIds.Workspace || specSync is null) return outcome;
        try
        {
            await specSync.SyncAsync(outcome.View.Task.ProjectId, outcome.View.Task.Key, ct);
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException)
        {
        }
        return outcome;
    }

    /// <summary>
    /// Tarefa impedida não é liberada para implementar: recusa levar a tarefa ao agente e registrar o ambiente ou a mudança enquanto houver pergunta obrigatória
    /// sem resposta. Vale para qualquer porta (tela, MCP, IDE), porque a guarda mora aqui e não em cada tratador.
    /// </summary>
    public void RequireReleased(PipelineTask task, string what) =>
        Mariliz.Application.Readiness.ReadinessGateGuard.Require(readiness, task.ProjectId, task.Key, what);

    private static bool Releases(string stepId) => stepId is StepIds.Workspace or StepIds.Implementation;

    // ------------------------------------------------------------------------------------------------------------------------------
    // Criar e ler
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Cria a tarefa do item, ou devolve a que já existe para o mesmo (projeto, chave): repetir não duplica.</summary>
    public PipelineOutcome Create(PipelineCreateRequest request)
    {
        workspace.RequireRoot(request.ProjectId);
        var key = PipelineInput.Key(request.Key, "key");
        var keys = new List<string> { key };
        foreach (var related in request.RelatedKeys.Select(item => PipelineInput.Key(item, "keys")))
            if (!keys.Contains(related, StringComparer.OrdinalIgnoreCase)) keys.Add(related);
        if (keys.Count > PipelineLimits.MaxKeys) throw Invalid($"'keys' passa de {PipelineLimits.MaxKeys} chaves.");
        var actor = PipelineInput.Actor(request.Actor);
        var classification = Classify(request);
        var link = request.PlanId is null ? null : PlanLink(request.ProjectId, request.PlanId, request.PlanVersion, keys);

        return store.Locked(request.ProjectId, () =>
        {
            var all = store.List(request.ProjectId);
            var existing = all.FirstOrDefault(task => string.Equals(task.Key, key, StringComparison.OrdinalIgnoreCase));
            var now = clock.UtcNow;
            if (existing is not null) return new PipelineOutcome(PipelineGuard.ViewOf(Refresh(existing, keys, link, actor, now)), false);
            if (all.Count >= PipelineLimits.MaxTasksPerProject) throw new EngineException(PipelineErrors.TooMany, $"O projeto já tem {PipelineLimits.MaxTasksPerProject} tarefas do ciclo.");

            var created = NewTask(request.ProjectId, key, keys, classification, link, actor, now);
            store.Save(created);
            return new PipelineOutcome(PipelineGuard.ViewOf(created), true);
        });
    }

    public PipelineTaskView Get(string projectId, string? taskId, string? key)
    {
        workspace.RequireRoot(projectId);
        if (taskId is null && key is null) throw Invalid("Informe 'taskId' ou 'key'.");
        return store.Locked(projectId, () => PipelineGuard.ViewOf(taskId is not null ? Require(projectId, taskId) : RequireByKey(projectId, PipelineInput.Key(key, "key"))));
    }

    /// <summary>As tarefas do projeto, da atualizada há menos tempo para a mais antiga; <paramref name="status"/> filtra por <see cref="TaskStatuses"/>.</summary>
    public IReadOnlyList<PipelineTaskSummary> List(string projectId, string? status)
    {
        workspace.RequireRoot(projectId);
        if (status is not (null or TaskStatuses.Done or TaskStatuses.Blocked or TaskStatuses.Open))
            throw Invalid($"'status' precisa ser um destes: {TaskStatuses.Open}, {TaskStatuses.Blocked}, {TaskStatuses.Done}.");
        return store.Locked(projectId, () => (IReadOnlyList<PipelineTaskSummary>)[.. store.List(projectId).Select(Summary).Where(item => status is null || item.Status == status)]);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Registrar artefato
    // ------------------------------------------------------------------------------------------------------------------------------

    public async Task<PipelineOutcome> RegisterAsync(PipelineRegisterRequest request, CancellationToken ct)
    {
        workspace.RequireRoot(request.ProjectId);
        var actor = PipelineInput.Actor(request.Actor);
        var definition = Definition(request.StepId);
        var task = store.Locked(request.ProjectId, () => Require(request.ProjectId, request.TaskId));
        if (Releases(definition.Id)) RequireReleased(task, definition.Id == StepIds.Workspace ? "preparar o ambiente" : "registrar a implementação");

        PipelineEvidence read;
        string basis;
        if (request.Source == ArtifactSources.Declared)
        {
            read = Declared(definition, request, actor);
            basis = ArtifactBasis.Declared;
        }
        else if (ArtifactSources.Adapters.Contains(request.Source, StringComparer.Ordinal))
        {
            if (evidence is null) throw new EngineException(PipelineErrors.SourceUnavailable, "Este motor não tem leitores de evidência ligados ao ciclo: registre o artefato pelo tipo e hash.");
            read = await evidence.ReadAsync(task, request.Source, new EvidenceQuery(request.SourceId, request.SourceVersion, request.Branch is null ? null : PipelineInput.Branch(request.Branch, "branch")), ct);
            basis = ArtifactBasis.Observed;
            if (read.StepId != definition.Id)
                throw new EngineException(PipelineErrors.ArtifactInvalid, $"A fonte '{request.Source}' alimenta o passo '{read.StepId}', não o '{definition.Id}'.");
        }
        else
        {
            throw Invalid($"'source' precisa ser um destes: {ArtifactSources.Declared}, {string.Join(", ", ArtifactSources.Adapters)}.");
        }

        var reclassify = Reclassification(definition, request);
        var outcome = store.Locked(request.ProjectId, () => Apply(Require(request.ProjectId, request.TaskId), definition, read, request.Source, basis, actor, reclassify));
        return await WithSpecAsync(outcome, definition.Id, ct);
    }

    /// <summary>
    /// Registra o pull request que o Spock criou ou atualizou no provedor a pedido da pessoa: artefato <c>pull_request</c> do passo de preparo,
    /// observado (o motor leu a resposta do provedor) e com origem <see cref="ArtifactSources.Spock"/>. Passa pela mesma guarda de qualquer registro
    /// (duplicidade, ligação da branch e do PR à tarefa, passo já concluído); o hash é o do corpo enviado.
    /// </summary>
    public PipelineOutcome RecordProviderPullRequest(string projectId, string taskId, int number, string url, string bodyHash, IReadOnlyDictionary<string, string> facts)
    {
        workspace.RequireRoot(projectId);
        var definition = Definition(StepIds.PullRequest);
        var evidence = new PipelineEvidence(definition.Id, definition.Output, PipelineInput.Hash(bodyHash, "hash"), PipelineInput.PullRequestUrl(url, "url"),
            PipelineInput.Facts(facts), PullRequestNumber: number, PullRequestUrl: url);
        return store.Locked(projectId, () => Apply(Require(projectId, taskId), definition, evidence, ArtifactSources.Spock, ArtifactBasis.Observed, PipelineActors.Engine, null));
    }

    private PipelineOutcome Apply(
        PipelineTask task, StepDefinition definition, PipelineEvidence read, string source, string basis, string actor, PipelineClassification? reclassify,
        PipelineTransition? lead = null)
    {
        var step = PipelineGuard.Step(task, definition.Id);
        if (step.Applicability == Applicability.Dismissed || step.State is StepStates.Done or StepStates.Skipped or StepStates.Failed)
            throw new EngineException(PipelineErrors.TransitionInvalid,
                $"O passo '{step.Name}' está {(step.Applicability == Applicability.Dismissed ? "dispensado" : step.State)}: " + (step.State == StepStates.Done ? "reabra-o antes de registrar outra saída." : "não recebe artefato."));

        var current = PipelineGuard.Live(task, read.Kind).FirstOrDefault(item => item.StepId == step.Id);
        if (current is not null && current.Hash == read.Hash && current.Ref == read.Ref
            && current.Facts.OrderBy(fact => fact.Key, StringComparer.Ordinal).SequenceEqual(read.Facts.OrderBy(fact => fact.Key, StringComparer.Ordinal))
            && !ChangesClassification(task, reclassify) && !ChangesBinding(task, read))
            return new PipelineOutcome(PipelineGuard.ViewOf(task), false);

        if (task.Artifacts.Count >= PipelineLimits.MaxArtifacts)
            throw new EngineException(PipelineErrors.TooMany, $"A tarefa já tem {PipelineLimits.MaxArtifacts} artefatos registrados.");

        var now = clock.UtcNow;
        var events = new List<PipelineTransition>();
        var bound = Bind(task, read, actor, now, events);
        var artifact = new PipelineArtifact($"a{task.Artifacts.Count + 1}", step.Id, read.Kind, read.Hash, read.Ref, basis, source,
            read.Facts.OrderBy(fact => fact.Key, StringComparer.Ordinal).ToDictionary(fact => fact.Key, fact => fact.Value, StringComparer.Ordinal), now, actor, false, read.Impact);
        events.Insert(0, new(now, actor, "artifact", step.Id, null, read.Kind, $"Artefato '{read.Kind}' registrado ({basis}, {source}); hash {read.Hash[..12]}."));
        if (lead is not null) events.Insert(0, lead);

        var next = bound with
        {
            Artifacts = [.. bound.Artifacts.Select(item => item.StepId == step.Id && item.Kind == read.Kind && !item.Superseded ? item with { Superseded = true } : item), artifact],
            UpdatedAt = now
        };
        if (reclassify is not null) next = Reclassify(next, reclassify, actor, now, events);
        next = next with { History = Trim([.. next.History, .. events]) };
        store.Save(next);
        return new PipelineOutcome(PipelineGuard.ViewOf(next), true);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Avançar, dispensar, reabrir
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Move o passo para <c>running</c>, <c>done</c>, <c>blocked</c> ou <c>failed</c>. Só entra em <c>done</c> com a saída registrada e o critério cumprido.</summary>
    public PipelineTaskView Advance(string projectId, string taskId, string stepId, string to, string? reason, string? actorName)
    {
        workspace.RequireRoot(projectId);
        var definition = Definition(stepId);
        if (to is not (StepStates.Running or StepStates.Done or StepStates.Blocked or StepStates.Failed))
            throw Invalid($"'to' precisa ser um destes: {StepStates.Running}, {StepStates.Done}, {StepStates.Blocked}, {StepStates.Failed}. Para dispensar use skip; para voltar atrás, reopen.");
        var actor = PipelineInput.Actor(actorName);
        var note = to is StepStates.Blocked or StepStates.Failed ? PipelineInput.Reason(reason, "reason") : PipelineInput.OptionalReason(reason, "reason");

        return store.Locked(projectId, () =>
        {
            var task = Require(projectId, taskId);
            var step = PipelineGuard.Step(task, definition.Id);
            if (step.State == to) return PipelineGuard.ViewOf(task);
            RequireOwner(step, actor);
            if (step.Applicability == Applicability.Dismissed)
                throw new EngineException(PipelineErrors.TransitionInvalid, $"O passo '{step.Name}' está dispensado ({step.ApplicabilityReason}): ele não anda.");
            if (!PipelineGuard.CanMove(step.State, to))
                throw new EngineException(PipelineErrors.TransitionInvalid,
                    $"O passo '{step.Name}' não vai de {step.State} para {to}." + (step.State is StepStates.Done or StepStates.Failed or StepStates.Skipped ? " Reabra o passo com um motivo antes." : ""));

            var gaps = to switch
            {
                StepStates.Running => PipelineGuard.StartGaps(task, step),
                StepStates.Done => PipelineGuard.CompleteGaps(task, step),
                _ => []
            };
            if (gaps.Count > 0) throw Refusal(step, to, gaps);

            var now = clock.UtcNow;
            var moved = step with
            {
                State = to,
                StateReason = note,
                StateBasis = null,
                StartedAt = to is StepStates.Running or StepStates.Done ? step.StartedAt ?? now : step.StartedAt,
                FinishedAt = to is StepStates.Done or StepStates.Failed ? now : null,
                UpdatedAt = now
            };
            var next = Replace(task, moved, now) with { History = Trim([.. task.History, new PipelineTransition(now, actor, "step", step.Id, step.State, to, note ?? $"Passo '{step.Name}' agora está {to}.")]) };
            store.Save(next);
            return PipelineGuard.ViewOf(next);
        });
    }

    /// <summary>Dispensa um passo <b>opcional</b>, sempre com motivo. Um passo obrigatório não se dispensa: não há como pular o ciclo.</summary>
    public PipelineTaskView Skip(string projectId, string taskId, string stepId, string? reason, string? actorName)
    {
        workspace.RequireRoot(projectId);
        var definition = Definition(stepId);
        var note = PipelineInput.Reason(reason, "reason");
        var actor = PipelineInput.Actor(actorName);

        return store.Locked(projectId, () =>
        {
            var task = Require(projectId, taskId);
            var step = PipelineGuard.Step(task, definition.Id);
            RequireOwner(step, actor);
            if (step.Applicability == Applicability.Required)
                throw new EngineException(PipelineErrors.StepRequired, $"O passo '{step.Name}' é obrigatório para uma tarefa {task.Classification.Kind} de risco {task.Classification.Risk}: não se dispensa. Se o tipo ou o risco estão errados, registre a avaliação de risco com o valor certo.");
            if (step.State == StepStates.Skipped) return PipelineGuard.ViewOf(task);
            if (step.State == StepStates.Done || step.State == StepStates.Failed)
                throw new EngineException(PipelineErrors.TransitionInvalid, $"O passo '{step.Name}' está {step.State}: reabra antes de dispensar.");

            var now = clock.UtcNow;
            var skipped = step with { State = StepStates.Skipped, StateReason = note, StateBasis = StateBasis.Declared, FinishedAt = now, UpdatedAt = now };
            var next = Replace(task, skipped, now) with { History = Trim([.. task.History, new PipelineTransition(now, actor, "step", step.Id, step.State, StepStates.Skipped, note)]) };
            store.Save(next);
            return PipelineGuard.ViewOf(next);
        });
    }

    /// <summary>
    /// Volta um passo a <c>pending</c>, com motivo. O que ele entregou deixa de valer, e os passos que já tinham avançado sobre essa entrega também
    /// voltam (e a branch, a worktree e o pull request ligados por eles se soltam): o que veio depois partiu de algo que mudou.
    /// </summary>
    public PipelineTaskView Reopen(string projectId, string taskId, string stepId, string? reason, string? actorName)
    {
        workspace.RequireRoot(projectId);
        var definition = Definition(stepId);
        var note = PipelineInput.Reason(reason, "reason");
        var actor = PipelineInput.Actor(actorName);

        return store.Locked(projectId, () =>
        {
            var task = Require(projectId, taskId);
            var step = PipelineGuard.Step(task, definition.Id);
            RequireOwner(step, actor);
            if (step.Applicability == Applicability.Dismissed)
                throw new EngineException(PipelineErrors.TransitionInvalid, $"O passo '{step.Name}' está dispensado pela política ({step.ApplicabilityReason}): para aplicá-lo, corrija o tipo ou o risco da tarefa.");
            if (step.State == StepStates.Pending)
                throw new EngineException(PipelineErrors.TransitionInvalid, $"O passo '{step.Name}' já está pendente.");

            var now = clock.UtcNow;
            var affected = new List<PipelineStep> { step };
            affected.AddRange(PipelineGuard.Dependents(task, step));
            var events = new List<PipelineTransition>();
            var next = task;
            foreach (var item in affected)
            {
                var current = PipelineGuard.Step(next, item.Id);
                var reset = current with { State = StepStates.Pending, StateReason = null, StateBasis = null, StartedAt = null, FinishedAt = null, UpdatedAt = now };
                next = Replace(next, reset, now) with
                {
                    Artifacts = [.. next.Artifacts.Select(artifact => artifact.StepId == item.Id && !artifact.Superseded ? artifact with { Superseded = true } : artifact)]
                };
                events.Add(new PipelineTransition(now, actor, "step", item.Id, current.State, StepStates.Pending,
                    item.Id == step.Id ? note : $"Reaberto porque '{step.Name}' foi reaberto: o que este passo fez partiu da entrega anterior."));
            }
            if (affected.Any(item => item.Id == StepIds.Workspace) && (next.Branch is not null || next.WorktreePath is not null))
            {
                next = next with { Branch = null, WorktreePath = null };
                events.Add(new PipelineTransition(now, actor, "binding", StepIds.Workspace, null, null, "Branch e worktree desligadas da tarefa."));
            }
            if (affected.Any(item => item.Id == StepIds.PullRequest) && next.PullRequest is not null)
            {
                next = next with { PullRequest = null };
                events.Add(new PipelineTransition(now, actor, "binding", StepIds.PullRequest, null, null, "Pull request desligado da tarefa."));
            }
            next = next with { History = Trim([.. task.History, .. events]) };
            store.Save(next);
            return PipelineGuard.ViewOf(next);
        });
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Religar o ambiente
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// O ambiente nasce do pedido: mudar o título do pedido muda a branch e cria outro ambiente para a MESMA tarefa. Troca a branch e a worktree ligadas
    /// pelas do ambiente que o pedido atual usa, e só quando ele é da mesma tarefa (a chave dela nomeia a branch), existe de verdade, não pertence a outra
    /// tarefa do projeto e o passo do ambiente ainda não foi concluído nem serviu de entrada a um passo que já andou. Quando alguma dessas condições falha, a
    /// ligação fica como estava e o motivo sobe como erro: um passo concluído só muda reabrindo (a guarda do passo não é contornada aqui). A troca entra na
    /// história da tarefa com as duas branches, e o artefato do ambiente antigo fica como substituído.
    /// </summary>
    public async Task<PipelineOutcome> RebindEnvironmentAsync(string projectId, string taskId, string branch, string actorName, CancellationToken ct)
    {
        workspace.RequireRoot(projectId);
        var actor = PipelineInput.Actor(actorName);
        var wanted = PipelineInput.Branch(branch, "branch");
        var definition = Definition(StepIds.Workspace);
        var task = store.Locked(projectId, () => Require(projectId, taskId));
        RequireReleased(task, "trocar o ambiente");
        if (evidence is null) throw new EngineException(PipelineErrors.SourceUnavailable, "Este motor não tem leitores de evidência ligados ao ciclo.");
        RequireRebindable(task, wanted);

        // Lê fora da trava (toca o disco e o git); a conferência e a troca rodam de novo dentro dela.
        var read = await evidence.ReadAsync(task, ArtifactSources.TaskEnvironment, new EvidenceQuery(null, null, wanted), ct);
        var rebound = store.Locked(projectId, () =>
        {
            var current = Require(projectId, taskId);
            RequireRebindable(current, wanted);
            var now = clock.UtcNow;
            var lead = new PipelineTransition(now, actor, "binding", StepIds.Workspace, current.Branch, wanted,
                $"Ambiente trocado: a tarefa deixa a branch '{current.Branch}' e passa à '{wanted}' (outro pedido da mesma tarefa).");
            var released = current with
            {
                Branch = null,
                WorktreePath = null,
                Artifacts = [.. current.Artifacts.Select(item => item.StepId == StepIds.Workspace && item.Kind == ArtifactKinds.TaskEnvironment && !item.Superseded ? item with { Superseded = true } : item)]
            };
            return Apply(released, definition, read, ArtifactSources.TaskEnvironment, ArtifactBasis.Observed, actor, null, lead);
        });
        return await WithSpecAsync(rebound, StepIds.Workspace, ct);
    }

    private static void RequireRebindable(PipelineTask task, string branch)
    {
        if (task.Branch is null || string.Equals(task.Branch, branch, StringComparison.Ordinal)) return;
        if (!task.Keys.Any(key => TaskDeliveryMatcher.KeyPattern(key).IsMatch(branch)))
            throw new EngineException(PipelineErrors.BindingConflict,
                $"A branch '{branch}' não leva a chave desta tarefa ({task.Key}): o ambiente é de outra tarefa, e o Spock não o adota. A tarefa segue na branch '{task.Branch}'.");

        var step = PipelineGuard.Step(task, StepIds.Workspace);
        if (step.Applicability == Applicability.Dismissed || step.State is StepStates.Done or StepStates.Skipped or StepStates.Failed)
            throw new EngineException(PipelineErrors.BindingConflict,
                $"O passo do ambiente está {(step.Applicability == Applicability.Dismissed ? "dispensado" : step.State)} na branch '{task.Branch}': reabra o passo do ambiente antes de ligar a tarefa à branch '{branch}'.");
        if (PipelineGuard.Dependents(task, step).Count > 0)
            throw new EngineException(PipelineErrors.BindingConflict,
                $"Passos que partiram do ambiente da branch '{task.Branch}' já andaram: reabra o passo do ambiente antes de ligar a tarefa à branch '{branch}'.");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Internos
    // ------------------------------------------------------------------------------------------------------------------------------

    private PipelineTask NewTask(string projectId, string key, IReadOnlyList<string> keys, PipelineClassification classification, PipelinePlanLink? link, string actor, DateTimeOffset now)
    {
        var steps = PipelineCatalog.All.Select(definition =>
        {
            var (level, why) = PipelineCatalog.Resolve(definition, classification.Kind, classification.Risk);
            var dismissed = level == Applicability.Dismissed;
            return new PipelineStep(definition.Id, definition.Order, definition.Name, definition.Owner, definition.Inputs, definition.Output, definition.Criterion,
                level, why, dismissed ? StepStates.Skipped : StepStates.Pending, dismissed ? why : null, dismissed ? StateBasis.Policy : null, null, dismissed ? now : null, now);
        }).ToList();

        var history = new List<PipelineTransition>
        {
            new(now, actor, "create", null, null, null, $"Tarefa criada: {classification.Kind}, risco {classification.Risk} ({classification.Basis}).")
        };
        history.AddRange(steps.Where(step => step.State == StepStates.Skipped)
            .Select(step => new PipelineTransition(now, PipelineActors.Engine, "step", step.Id, StepStates.Pending, StepStates.Skipped, step.StateReason!)));
        if (link is not null) history.Add(new PipelineTransition(now, actor, "binding", null, null, null, $"Ligada ao plano {link.PlanId}, versão {link.Version}."));

        return new PipelineTask(PipelineContract.Version, PipelineContract.CatalogVersion, PipelineIds.New(), projectId, key, keys, classification, link, null, null, null, now, now, steps, [], history);
    }

    // Repetir a criação devolve a mesma tarefa; só o que ela ainda não sabia (um plano, chaves relacionadas) se acrescenta, com registro.
    private PipelineTask Refresh(PipelineTask existing, IReadOnlyList<string> keys, PipelinePlanLink? link, string actor, DateTimeOffset now)
    {
        var merged = existing.Keys.Concat(keys.Where(key => !existing.Keys.Contains(key, StringComparer.OrdinalIgnoreCase))).Take(PipelineLimits.MaxKeys).ToList();
        var linkChanged = link is not null && link != existing.Plan;
        if (merged.Count == existing.Keys.Count && !linkChanged) return existing;

        var events = new List<PipelineTransition>();
        if (merged.Count != existing.Keys.Count) events.Add(new(now, actor, "binding", null, null, null, $"Chaves relacionadas acrescentadas: {string.Join(", ", merged.Skip(existing.Keys.Count))}."));
        if (linkChanged) events.Add(new(now, actor, "binding", null, null, null, $"Ligada ao plano {link!.PlanId}, versão {link.Version}."));
        var next = existing with { Keys = merged, Plan = linkChanged ? link : existing.Plan, UpdatedAt = now, History = Trim([.. existing.History, .. events]) };
        store.Save(next);
        return next;
    }

    private static PipelineClassification Classify(PipelineCreateRequest request)
    {
        if (request.Kind is not null && !TaskKinds.All.Contains(request.Kind, StringComparer.Ordinal)) throw Invalid($"'kind' precisa ser um destes: {string.Join(", ", TaskKinds.All)}.");
        if (request.Risk is not null && !TaskRisks.All.Contains(request.Risk, StringComparer.Ordinal)) throw Invalid($"'risk' precisa ser um destes: {string.Join(", ", TaskRisks.All)}.");
        if (request.Request is { Length: > PipelineLimits.MaxRequestChars }) throw Invalid($"'request' passa de {PipelineLimits.MaxRequestChars} caracteres.");

        // O texto do pedido só serve para a leitura do Boot; nada dele é guardado.
        var read = string.IsNullOrWhiteSpace(request.Request) ? null : TaskSignalReader.Read(request.Request);
        var kind = request.Kind ?? read?.Kind ?? TaskKinds.Other;
        var risk = request.Risk ?? read?.Risk ?? TaskRisks.Medium;
        var basis = request.Kind is not null || request.Risk is not null ? "declared" : read is not null ? "derived" : "default";
        return new PipelineClassification(kind, risk, basis);
    }

    private PipelinePlanLink PlanLink(string projectId, string planId, int? version, IReadOnlyList<string> keys)
    {
        if (plans is null) throw new EngineException(PipelineErrors.SourceUnavailable, "Este motor não tem os planos de várias tarefas ligados ao ciclo.");
        if (!PlanIds.IsValid(planId)) throw Invalid("'planId' fora do formato esperado.");
        if (version is < 1) throw Invalid("'planVersion' precisa ser um inteiro a partir de 1.");
        var versions = plans.Versions(projectId, planId);
        var record = version is { } wanted ? versions.FirstOrDefault(item => item.Version == wanted) : versions.LastOrDefault();
        if (record is null) throw new EngineException(PlanErrors.NotFound, $"O plano {planId} (ou a versão pedida) não existe neste projeto.");
        if (!record.Content.Selection.Any(selected => keys.Contains(selected, StringComparer.OrdinalIgnoreCase)))
            throw new EngineException(PipelineErrors.PlanMismatch, "A chave da tarefa não está na seleção desta versão do plano.");
        // Só a última versão pode estar aprovada: uma anterior que ficou como "approved" no disco vale como substituída (o mesmo critério do PlanningService).
        var status = record.Version == versions[^1].Version ? record.Status : PlanStatuses.Superseded;
        return new PipelinePlanLink(record.PlanId, record.Version, record.ContentHash, status);
    }

    private PipelineEvidence Declared(StepDefinition definition, PipelineRegisterRequest request, string actor)
    {
        if (definition.Owner == StepOwners.Person && actor != PipelineActors.Person)
            throw new EngineException(PipelineErrors.OwnerMismatch, $"O passo '{definition.Name}' é de uma pessoa: o artefato dele só se registra como 'person', ou pelo adaptador que lê a aprovação gravada.");
        var hash = PipelineInput.Hash(request.Hash, "hash");
        var facts = PipelineInput.Facts(request.Facts);
        return definition.Output switch
        {
            ArtifactKinds.TaskEnvironment => EnvironmentEvidence(definition, request, hash, facts),
            ArtifactKinds.PullRequest => PullRequest(definition, request, hash, facts),
            _ => new PipelineEvidence(definition.Id, definition.Output, hash, PipelineInput.Ref(request.Ref, "ref"), facts)
        };
    }

    private static PipelineEvidence EnvironmentEvidence(StepDefinition definition, PipelineRegisterRequest request, string hash, IReadOnlyDictionary<string, string> facts)
    {
        var branch = PipelineInput.Branch(request.Branch, "branch");
        return new PipelineEvidence(definition.Id, definition.Output, hash, branch, facts, branch);
    }

    private static PipelineEvidence PullRequest(StepDefinition definition, PipelineRegisterRequest request, string hash, IReadOnlyDictionary<string, string> facts)
    {
        if (request.PrNumber is not { } number || number < 1) throw Invalid("'prNumber' precisa ser um inteiro a partir de 1.");
        var url = request.PrUrl is null ? null : PipelineInput.PullRequestUrl(request.PrUrl, "prUrl");
        return new PipelineEvidence(definition.Id, definition.Output, hash, url ?? $"#{number}", facts, PullRequestNumber: number, PullRequestUrl: url);
    }

    private PipelineClassification? Reclassification(StepDefinition definition, PipelineRegisterRequest request)
    {
        if (request.Kind is null && request.Risk is null) return null;
        if (definition.Id != StepIds.Risk) throw Invalid("'kind' e 'risk' só se informam ao registrar a avaliação de risco.");
        if (request.Kind is not null && !TaskKinds.All.Contains(request.Kind, StringComparer.Ordinal)) throw Invalid($"'kind' precisa ser um destes: {string.Join(", ", TaskKinds.All)}.");
        if (request.Risk is not null && !TaskRisks.All.Contains(request.Risk, StringComparer.Ordinal)) throw Invalid($"'risk' precisa ser um destes: {string.Join(", ", TaskRisks.All)}.");
        return new PipelineClassification(request.Kind ?? "", request.Risk ?? "", "declared");
    }

    // Só tipo e risco que o pedido trouxe mudam; o resto fica como a tarefa já tinha.
    private static PipelineTask Reclassify(PipelineTask task, PipelineClassification asked, string actor, DateTimeOffset now, List<PipelineTransition> events)
    {
        var next = new PipelineClassification(asked.Kind.Length > 0 ? asked.Kind : task.Classification.Kind, asked.Risk.Length > 0 ? asked.Risk : task.Classification.Risk, "declared");
        if (next.Kind == task.Classification.Kind && next.Risk == task.Classification.Risk) return task;
        events.Add(new(now, actor, "classification", null, $"{task.Classification.Kind}/{task.Classification.Risk}", $"{next.Kind}/{next.Risk}", "A avaliação de risco reclassificou a tarefa."));

        var updated = task with { Classification = next };
        foreach (var step in task.Steps)
        {
            var definition = PipelineCatalog.Find(step.Id)!;
            var (level, why) = PipelineCatalog.Resolve(definition, next.Kind, next.Risk);
            var changed = step with { Applicability = level, ApplicabilityReason = why, UpdatedAt = now };
            var dismissed = level == Applicability.Dismissed;

            if (step.State is StepStates.Pending or StepStates.Running or StepStates.Blocked && dismissed)
            {
                changed = changed with { State = StepStates.Skipped, StateReason = why, StateBasis = StateBasis.Policy, FinishedAt = now };
                events.Add(new(now, PipelineActors.Engine, "step", step.Id, step.State, StepStates.Skipped, why));
            }
            else if (step.State == StepStates.Skipped && (step.StateBasis == StateBasis.Policy ? !dismissed : level == Applicability.Required))
            {
                changed = changed with { State = StepStates.Pending, StateReason = null, StateBasis = null, FinishedAt = null };
                events.Add(new(now, PipelineActors.Engine, "step", step.Id, StepStates.Skipped, StepStates.Pending, $"Volta a se aplicar: {why}"));
            }
            else if (level != step.Applicability)
            {
                events.Add(new(now, PipelineActors.Engine, "step", step.Id, step.Applicability, level, why));
            }
            updated = Replace(updated, changed, now);
        }
        return updated;
    }

    private bool ChangesBinding(PipelineTask task, PipelineEvidence read) =>
        (read.Branch is not null && task.Branch != read.Branch)
        || (read.WorktreePath is not null && !SamePath(task.WorktreePath, read.WorktreePath))
        || (read.PullRequestNumber is not null && task.PullRequest?.Number != read.PullRequestNumber);

    // Liga a branch, a worktree e o pull request lidos à tarefa, recusando o que já é de outra tarefa do projeto ou que a tarefa já liga a outro valor.
    private PipelineTask Bind(PipelineTask task, PipelineEvidence read, string actor, DateTimeOffset now, List<PipelineTransition> events)
    {
        if (read.Branch is null && read.PullRequestNumber is null) return task;
        var others = store.List(task.ProjectId).Where(item => item.TaskId != task.TaskId).ToList();
        var next = task;

        if (read.Branch is { } branch)
        {
            if (task.Branch is not null && task.Branch != branch)
                throw new EngineException(PipelineErrors.BindingConflict, $"A tarefa já está ligada à branch '{task.Branch}': reabra o passo do ambiente antes de ligá-la a outra.");
            if (others.FirstOrDefault(item => item.Branch == branch) is { } owner)
                throw new EngineException(PipelineErrors.BranchDuplicate, $"A branch '{branch}' já pertence à tarefa {owner.TaskId} ({owner.Key}).");
            if (task.Branch is null) events.Add(new(now, actor, "binding", StepIds.Workspace, null, branch, $"Branch '{branch}' ligada à tarefa."));
            next = next with { Branch = branch };
        }

        if (read.WorktreePath is { } raw)
        {
            var path = Path.GetFullPath(raw);
            if (task.WorktreePath is not null && !SamePath(task.WorktreePath, path))
                throw new EngineException(PipelineErrors.BindingConflict, "A tarefa já está ligada a outra worktree: reabra o passo do ambiente antes de ligá-la a outra.");
            if (others.FirstOrDefault(item => SamePath(item.WorktreePath, path)) is { } owner)
                throw new EngineException(PipelineErrors.WorktreeDuplicate, $"Esta worktree já pertence à tarefa {owner.TaskId} ({owner.Key}).");
            if (task.WorktreePath is null) events.Add(new(now, actor, "binding", StepIds.Workspace, null, null, "Worktree ligada à tarefa."));
            next = next with { WorktreePath = path };
        }

        if (read.PullRequestNumber is { } number)
        {
            if (task.PullRequest is not null && task.PullRequest.Number != number)
                throw new EngineException(PipelineErrors.BindingConflict, $"A tarefa já está ligada ao pull request #{task.PullRequest.Number}: reabra o passo do pull request antes de ligá-la a outro.");
            var url = read.PullRequestUrl ?? task.PullRequest?.Url;
            if (others.FirstOrDefault(item => item.PullRequest is { } pr && (pr.Number == number || (url is not null && string.Equals(pr.Url, url, StringComparison.OrdinalIgnoreCase)))) is { } owner)
                throw new EngineException(PipelineErrors.PullRequestDuplicate, $"O pull request #{number} já pertence à tarefa {owner.TaskId} ({owner.Key}).");
            if (task.PullRequest is null) events.Add(new(now, actor, "binding", StepIds.PullRequest, null, $"#{number}", $"Pull request #{number} ligado à tarefa."));
            next = next with { PullRequest = new PipelinePullRequest(number, url) };
        }
        return next;
    }

    private static bool SamePath(string? left, string? right) =>
        left is not null && right is not null && string.Equals(Path.GetFullPath(left).TrimEnd('\\', '/'), Path.GetFullPath(right).TrimEnd('\\', '/'), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static bool ChangesClassification(PipelineTask task, PipelineClassification? asked) =>
        asked is not null && ((asked.Kind.Length > 0 && asked.Kind != task.Classification.Kind) || (asked.Risk.Length > 0 && asked.Risk != task.Classification.Risk));

    private static PipelineTask Replace(PipelineTask task, PipelineStep step, DateTimeOffset now) =>
        task with { Steps = [.. task.Steps.Select(item => item.Id == step.Id ? step : item)], UpdatedAt = now };

    private static IReadOnlyList<PipelineTransition> Trim(IReadOnlyList<PipelineTransition> history) =>
        history.Count <= PipelineLimits.MaxHistory ? history : [history[0], .. history.Skip(history.Count - PipelineLimits.MaxHistory + 1)];

    private static void RequireOwner(PipelineStep step, string actor)
    {
        if (step.Owner == StepOwners.Person && actor != PipelineActors.Person)
            throw new EngineException(PipelineErrors.OwnerMismatch, $"O passo '{step.Name}' é de uma pessoa: só ela o move ('person'); o agente não o conclui no lugar dela.");
    }

    private static EngineException Refusal(PipelineStep step, string to, IReadOnlyList<Gap> gaps)
    {
        var first = gaps[0].Kind;
        var code = first switch
        {
            "order" => PipelineErrors.StepOrder,
            "input" => PipelineErrors.InputMissing,
            "output" => PipelineErrors.OutputMissing,
            _ => PipelineErrors.CriterionNotMet
        };
        var missing = string.Join(" | ", gaps.Select(gap => $"[{gap.Kind}:{gap.Ref}] {gap.Detail}"));
        return new EngineException(code, $"O passo '{step.Name}' não pode ir para {to}. Falta: {missing}");
    }

    private PipelineTask Require(string projectId, string taskId)
    {
        if (!PipelineIds.IsValid(taskId)) throw Invalid("'taskId' fora do formato esperado.");
        return store.Find(projectId, taskId) ?? throw NotFound(taskId);
    }

    private PipelineTask RequireByKey(string projectId, string key) =>
        store.List(projectId).FirstOrDefault(task => string.Equals(task.Key, key, StringComparison.OrdinalIgnoreCase)) ?? throw NotFound(key);

    private static StepDefinition Definition(string? stepId) =>
        PipelineCatalog.Find(stepId) ?? throw Invalid($"'stepId' precisa ser um destes: {string.Join(", ", PipelineCatalog.All.Select(step => step.Id))}.");

    private static PipelineTaskSummary Summary(PipelineTask task)
    {
        var required = task.Steps.Where(step => step.Applicability == Applicability.Required).ToList();
        return new PipelineTaskSummary(task.TaskId, task.Key, task.Classification.Kind, task.Classification.Risk, PipelineGuard.StatusOf(task), PipelineGuard.CurrentStep(task),
            task.Branch, task.PullRequest, required.Count(step => step.State == StepStates.Done), required.Count, task.UpdatedAt);
    }

    private static EngineException NotFound(string what) => new(PipelineErrors.NotFound, $"A tarefa '{what}' não existe neste projeto.");
}
