using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Pipeline;

/// <summary>Quem alimenta o passo: o Spock lê o registro, o agente declara, a pessoa decide, ou ninguém ainda (o passo só avança quando algum produtor existir). Quando o Spock lê e o agente ainda pode declarar (conhecimento, impacto, mudança e testes), o primeiro é o produtor e o segundo, o reserva para quando o registro não existe: o <c>basis</c> do artefato diz qual dos dois foi.</summary>
public static class StepFeeds
{
    public const string SpockObserves = "spock_observes";
    public const string AgentDeclares = "agent_declares";
    public const string PersonDecides = "person_decides";
    public const string NoProducer = "no_producer";
}

/// <summary>
/// O que o agente pode fazer na tarefa do ciclo: <b>ler</b> o estado e <b>registrar progresso</b> de alguns passos, sempre como declarado por ele. O agente
/// não aprova a avaliação, não valida o plano, não rejeita, não reabre, não dispensa passo, não reclassifica tipo e risco e não promove lição: nada disso está
/// nesta lista, e o registro recusa o que não está. A guarda do passo continua valendo por baixo.
/// </summary>
public static class AgentTaskPolicy
{
    /// <summary>Os passos cujo artefato o agente pode registrar: os dele (viabilidade, plano técnico, mudança, testes, PR) e dois de leitura (conhecimento e impacto) que o Spock produz quando o registro existe e o agente declara quando não.</summary>
    public static readonly IReadOnlyList<string> RegistrableSteps =
        [StepIds.Feasibility, StepIds.Knowledge, StepIds.Impact, StepIds.TechPlan, StepIds.Implementation, StepIds.Tests, StepIds.PullRequest];

    /// <summary>Os fatos curtos que o agente pode afirmar no registro (<c>result=passed</c> nos testes, por exemplo); qualquer outra chave é recusada.</summary>
    public static readonly IReadOnlyList<string> FactKeys = ["result", "feasible", "files", "tests", "commits", "items"];

    public const string NotAllowed = "TASK_AGENT_NOT_ALLOWED";

    public static bool MayRegister(string stepId) => RegistrableSteps.Contains(stepId, StringComparer.Ordinal);

    public static string FeedOf(StepDefinition step) => FeedOfStep(step.Id);

    public static string FeedOfStep(string stepId) => stepId switch
    {
        StepIds.Intake or StepIds.Context or StepIds.Feasibility or StepIds.TechPlan or StepIds.Knowledge or StepIds.Impact or StepIds.Risk or StepIds.Workspace or StepIds.Implementation or StepIds.Tests
            or StepIds.CodeReview or StepIds.Judges or StepIds.Evals or StepIds.Evidence => StepFeeds.SpockObserves,
        StepIds.PlanValidation => StepFeeds.PersonDecides,
        _ => StepFeeds.AgentDeclares
    };
}

public sealed record AgentStepView(
    string Id, string Name, string Owner, string Applicability, string State, string Output, string Criterion, string Feed, bool AgentMayRegister,
    bool CanComplete, IReadOnlyList<Gap> Missing, string? ArtifactBasis, string? ArtifactRegisteredBy);

/// <param name="Next">Os passos que o agente pode registrar agora (aplicáveis, ainda não concluídos, na ordem do ciclo).</param>
public sealed record AgentTaskStatus(
    string TaskId, string ProjectId, string Key, string Kind, string Risk, string Status, string? CurrentStep, string? Branch, int? PullRequest,
    IReadOnlyList<AgentStepView> Steps, IReadOnlyList<string> Next);

public sealed record AgentRegisterOutcome(
    string TaskId, string StepId, bool Changed, string StepState, bool Advanced, IReadOnlyList<Gap> Missing, string TaskStatus, string? CurrentStep);

/// <summary>
/// A porta do agente para a tarefa do ciclo (ferramentas <c>spock_task_status</c> e <c>spock_task_register</c>). Reaproveita o <see cref="PipelineService"/>: não
/// tem regra própria de transição. O ator é sempre <c>agent</c> e o artefato sempre <c>declared</c>; o que o Spock observa por conta própria
/// (<see cref="PipelineCycle"/>) fica com <c>basis=observed</c>, então a tela distingue um do outro.
/// </summary>
public sealed class PipelineAgentPort(PipelineService pipeline, PipelineTrail trail)
{
    public AgentTaskStatus Status(string projectId, string? taskId, string? key)
    {
        var view = pipeline.Get(projectId, taskId, key);
        var task = view.Task;
        var steps = task.Steps.OrderBy(step => step.Order).Select(step =>
        {
            var definition = PipelineCatalog.Find(step.Id)!;
            var readiness = view.Readiness.First(item => item.StepId == step.Id);
            var artifact = PipelineGuard.LatestOf(task, step.Output) is { } latest && latest.StepId == step.Id ? latest : null;
            return new AgentStepView(step.Id, step.Name, step.Owner, step.Applicability, step.State, step.Output, step.Criterion, AgentTaskPolicy.FeedOf(definition),
                AgentTaskPolicy.MayRegister(step.Id), readiness.CanComplete, readiness.Missing, artifact?.Basis, artifact?.RegisteredBy);
        }).ToList();
        var next = steps.Where(step => step.AgentMayRegister && step.Applicability != Applicability.Dismissed && step.State is not (StepStates.Done or StepStates.Skipped)).Select(step => step.Id).ToList();
        return new AgentTaskStatus(task.TaskId, task.ProjectId, task.Key, task.Classification.Kind, task.Classification.Risk, view.Status, view.CurrentStep, task.Branch,
            task.PullRequest?.Number, steps, next);
    }

    public async Task<AgentRegisterOutcome> RegisterAsync(
        string projectId, string? taskId, string? key, string stepId, string? hash, string? reference, IReadOnlyDictionary<string, string> facts,
        int? prNumber, string? prUrl, string? branch, CancellationToken ct)
    {
        var task = pipeline.Get(projectId, taskId, key).Task;
        var definition = PipelineCatalog.Find(stepId)
            ?? throw new EngineException(ProtocolErrorCodes.InvalidParams, $"'step' precisa ser um destes: {string.Join(", ", AgentTaskPolicy.RegistrableSteps)}.");
        if (!AgentTaskPolicy.MayRegister(stepId))
            throw new EngineException(AgentTaskPolicy.NotAllowed, $"O agente não registra o passo '{stepId}' ({AgentTaskPolicy.FeedOf(definition)}). Passos que ele registra: {string.Join(", ", AgentTaskPolicy.RegistrableSteps)}.");
        if (facts.Keys.FirstOrDefault(name => !AgentTaskPolicy.FactKeys.Contains(name, StringComparer.Ordinal)) is { } other)
            throw new EngineException(ProtocolErrorCodes.InvalidParams, $"O fato '{other}' não é aceito do agente. Aceitos: {string.Join(", ", AgentTaskPolicy.FactKeys)}.");

        var outcome = await pipeline.RegisterAsync(
            new PipelineRegisterRequest(projectId, task.TaskId, stepId, ArtifactSources.Declared, PipelineActors.Agent, hash, reference, facts, prNumber, prUrl, branch, null, null, null, null), ct);
        if (outcome.Created) trail.Progress(projectId, task.TaskId, "registered", stepId, definition.Output, ArtifactBasis.Declared, PipelineActors.Agent, ArtifactSources.Declared);

        var view = outcome.View;
        var advanced = false;
        var readiness = view.Readiness.First(item => item.StepId == stepId);
        var step = PipelineGuard.Step(view.Task, stepId);
        if (readiness.CanComplete && step.State is StepStates.Pending or StepStates.Running)
        {
            view = pipeline.Advance(projectId, task.TaskId, stepId, StepStates.Done, null, PipelineActors.Agent);
            trail.Progress(projectId, task.TaskId, "advanced", stepId, definition.Output, null, PipelineActors.Agent);
            advanced = true;
            readiness = view.Readiness.First(item => item.StepId == stepId);
        }
        return new AgentRegisterOutcome(task.TaskId, stepId, outcome.Created, PipelineGuard.Step(view.Task, stepId).State, advanced, advanced ? [] : readiness.Missing, view.Status, view.CurrentStep);
    }
}
