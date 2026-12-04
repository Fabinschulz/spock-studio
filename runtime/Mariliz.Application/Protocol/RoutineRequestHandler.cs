using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Routines;

namespace Mariliz.Application.Protocol;

internal sealed class RoutineRequestHandler(RoutineService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Routine;

    public Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(Handle(method, p));

    public JsonObject Handle(string method, RequestParams p) => method switch
    {
        ProtocolMethods.RoutineList => new JsonObject
        {
            ["routines"] = IntegrationJson.Node(service.List(p.Str("projectId")))
        },
        ProtocolMethods.RoutineGet => new JsonObject
        {
            ["routine"] = IntegrationJson.Node(service.Get(p.Str("projectId"), p.Str("routineId")))
        },
        ProtocolMethods.RoutineSave => new JsonObject
        {
            ["routine"] = IntegrationJson.Node(service.Save(p.Str("projectId"), Draft(p)))
        },
        ProtocolMethods.RoutineDelete => Delete(p.Str("projectId"), p.Str("routineId")),
        ProtocolMethods.RoutineDuplicate => new JsonObject
        {
            ["routine"] = IntegrationJson.Node(service.Duplicate(p.Str("projectId"), p.Str("routineId")))
        },
        ProtocolMethods.RoutineSetEnabled => new JsonObject
        {
            ["routine"] = IntegrationJson.Node(service.SetEnabled(p.Str("projectId"), p.Str("routineId"), p.Flag("enabled")))
        },
        ProtocolMethods.RoutineRun => new JsonObject
        {
            ["runId"] = service.Start(p.Str("projectId"), p.Str("routineId")).RunId
        },
        ProtocolMethods.RoutineTemplates => new JsonObject
        {
            ["templates"] = IntegrationJson.Node(service.Templates())
        },
        ProtocolMethods.RoutineStepCatalog => new JsonObject
        {
            ["steps"] = IntegrationJson.Node(service.StepCatalog())
        },
        ProtocolMethods.RoutineFromTemplate => new JsonObject
        {
            ["routine"] = IntegrationJson.Node(service.CreateFromTemplate(p.Str("projectId"), p.Str("templateId")))
        },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private JsonObject Delete(string projectId, string routineId)
    {
        service.Delete(projectId, routineId);
        return new JsonObject { ["deleted"] = true };
    }

    private static RoutineDraft Draft(RequestParams p)
    {
        var body = p.ObjectOrEmpty("routine");
        var steps = new List<RoutineStepDraft>();
        if (body["steps"] is JsonArray array)
        {
            foreach (var item in array)
            {
                if (item is not JsonObject step) throw new ParamException("'routine.steps' precisa ser uma lista de objetos.");
                int? retryLimit = step["retryLimit"] is JsonValue retry && retry.TryGetValue<int>(out var retries) ? retries : null;
                steps.Add(new RoutineStepDraft(
                    Text(step, "id"),
                    Text(step, "capabilityId"),
                    step["input"] as JsonObject,
                    Text(step, "onFailure"),
                    retryLimit));
            }
        }

        int? intervalHours = body["intervalHours"] is JsonValue interval && interval.TryGetValue<int>(out var hours) ? hours : null;
        return new RoutineDraft(
            Text(body, "id"),
            Text(body, "name"),
            Text(body, "description"),
            body["enabled"] is JsonValue flag && flag.TryGetValue<bool>(out var enabled) ? enabled : null,
            steps,
            Text(body, "trigger"),
            intervalHours,
            Text(body, "eventKind"));
    }

    private static string? Text(JsonObject body, string name) =>
        body[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
