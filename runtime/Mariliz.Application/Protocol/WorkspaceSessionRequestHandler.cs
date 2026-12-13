using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.WorkspaceSession;

namespace Mariliz.Application.Protocol;

internal sealed class WorkspaceSessionRequestHandler(WorkspaceSessionService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.WorkspaceSession;

    public Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) =>
        Task.FromResult(Handle(method, p));

    public JsonObject Handle(string method, RequestParams p) => method switch
    {
        ProtocolMethods.WorkspaceSessionRead => Wrap(service.Read(p.Str("projectId"))),
        ProtocolMethods.WorkspaceSessionAppend => Wrap(service.Append(p.Str("projectId"), MessageDrafts(p), CrumbDrafts(p))),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static JsonObject Wrap(WorkspaceSessionDocument session) =>
        new() { ["session"] = IntegrationJson.Node(session) };

    private static IReadOnlyList<WorkspaceSessionAppendDraft> MessageDrafts(RequestParams p)
    {
        if (p.Values?["messages"] is null) return [];
        if (p.Values["messages"] is not JsonArray array)
            throw new ParamException("'messages' precisa ser uma lista de objetos.");

        var drafts = new List<WorkspaceSessionAppendDraft>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonObject body)
                throw new ParamException("'messages' precisa ser uma lista de objetos.");
            drafts.Add(new WorkspaceSessionAppendDraft(
                Text(body, "role") ?? throw new ParamException("'messages[].role' é obrigatório."),
                Text(body, "text"),
                Text(body, "bootId")));
        }
        return drafts;
    }

    private static IReadOnlyList<WorkspaceSessionCrumbDraft> CrumbDrafts(RequestParams p)
    {
        if (p.Values?["crumbs"] is null) return [];
        if (p.Values["crumbs"] is not JsonArray array)
            throw new ParamException("'crumbs' precisa ser uma lista de objetos.");

        var drafts = new List<WorkspaceSessionCrumbDraft>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonObject body)
                throw new ParamException("'crumbs' precisa ser uma lista de objetos.");
            drafts.Add(new WorkspaceSessionCrumbDraft(
                Text(body, "route") ?? throw new ParamException("'crumbs[].route' é obrigatório."),
                Text(body, "label") ?? throw new ParamException("'crumbs[].label' é obrigatório."),
                Text(body, "bootId")));
        }
        return drafts;
    }

    private static string? Text(JsonObject body, string name) =>
        body[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
