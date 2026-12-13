using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Planning;

namespace Mariliz.Application.Protocol;

internal sealed class PipelineRequestHandler(PipelineService service, PipelineCycle? cycle = null) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Pipeline;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.PipelineTaskCreate => Outcome(service.Create(Create(p))),
        ProtocolMethods.PipelineTaskGet => View(service.Get(p.Str("projectId"), p.OptionalStr("taskId"), p.OptionalStr("key"))),
        ProtocolMethods.PipelineTaskList => new JsonObject { ["tasks"] = IntegrationJson.Node(service.List(p.Str("projectId"), p.OptionalStr("status"))) },
        ProtocolMethods.PipelineTaskAdvance => View(service.Advance(p.Str("projectId"), p.Str("taskId"), p.Str("stepId"), p.Str("to"), p.OptionalStr("reason"), p.OptionalStr("actor"))),
        ProtocolMethods.PipelineTaskRegister => Outcome(await service.RegisterAsync(Register(p), ct)),
        ProtocolMethods.PipelineTaskSkip => View(service.Skip(p.Str("projectId"), p.Str("taskId"), p.Str("stepId"), p.OptionalStr("reason"), p.OptionalStr("actor"))),
        ProtocolMethods.PipelineTaskReopen => View(service.Reopen(p.Str("projectId"), p.Str("taskId"), p.Str("stepId"), p.OptionalStr("reason"), p.OptionalStr("actor"))),
        ProtocolMethods.PipelineTaskOpen => Opening(Cycle().Open(p.Str("projectId"), PlanInputParser.Key(p.Str("key"), "key"), p.OptionalStr("request"), p.OptionalStr("runId"))),
        ProtocolMethods.PipelineTaskSync => await SyncAsync(p, ct),
        ProtocolMethods.PipelineTaskHandoff => Handoff(Cycle().RecordHandoff(p.Str("projectId"), p.OptionalStr("taskId"), p.OptionalStr("key"), p.OptionalStr("agent"))),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private PipelineCycle Cycle() => cycle ?? throw new InvalidOperationException("O ciclo da tarefa não está ligado neste motor.");

    private async Task<JsonObject> SyncAsync(RequestParams p, CancellationToken ct)
    {
        var sources = p.StringList("sources");
        var outcome = await Cycle().SyncAsync(p.Str("projectId"), p.OptionalStr("taskId"), p.OptionalStr("key"), sources.Count == 0 ? null : sources, p.OptionalStr("branch"), ct);
        var node = View(outcome.View);
        node["items"] = IntegrationJson.Node(outcome.Items);
        return node;
    }

    private static JsonObject Opening(CycleOpening opening) => (JsonObject)IntegrationJson.Node(opening)!;

    private static JsonObject Handoff(AttachOutcome outcome) => (JsonObject)IntegrationJson.Node(outcome)!;

    private static PipelineCreateRequest Create(RequestParams p) => new(
        p.Str("projectId"), p.Str("key"), p.StringList("keys"), p.OptionalStr("kind"), p.OptionalStr("risk"), p.OptionalStr("request"),
        p.OptionalStr("planId"), Positive(p, "planVersion"), p.OptionalStr("actor") ?? PipelineActors.Person);

    private static PipelineRegisterRequest Register(RequestParams p) => new(
        p.Str("projectId"), p.Str("taskId"), p.Str("stepId"), p.OptionalStr("source") ?? ArtifactSources.Declared, p.OptionalStr("actor") ?? PipelineActors.Person,
        p.OptionalStr("hash"), p.OptionalStr("ref"), p.StringMap("facts"), Positive(p, "prNumber"), p.OptionalStr("prUrl"), p.OptionalStr("branch"),
        p.OptionalStr("sourceId"), Positive(p, "sourceVersion"), p.OptionalStr("kind"), p.OptionalStr("risk"));

    private static int? Positive(RequestParams p, string name) =>
        p.OptionalInt(name) is { } number ? (number >= 1 ? number : throw new ParamException($"'{name}' precisa ser um inteiro a partir de 1.")) : null;

    private static JsonObject Outcome(PipelineOutcome outcome) => new() { ["task"] = TaskNode(outcome.View), ["readiness"] = IntegrationJson.Node(outcome.View.Readiness), ["created"] = outcome.Created };

    private static JsonObject View(PipelineTaskView view) => new() { ["task"] = TaskNode(view), ["readiness"] = IntegrationJson.Node(view.Readiness) };

    // O registro mais o que se calcula dele (estado da tarefa e passo atual), no mesmo objeto: quem lê não recalcula.
    private static JsonNode TaskNode(PipelineTaskView view)
    {
        var node = IntegrationJson.Node(view.Task)!.AsObject();
        node["status"] = view.Status;
        node["currentStep"] = view.CurrentStep;
        return node;
    }
}
