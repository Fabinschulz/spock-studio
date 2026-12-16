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
        ProtocolMethods.WorkspaceSessionRead => Wrap(service.Read(p.Str("projectId"), SessionId(p))),
        ProtocolMethods.WorkspaceSessionAppend => Wrap(service.Append(p.Str("projectId"), MessageDrafts(p), CrumbDrafts(p), SessionId(p))),
        ProtocolMethods.WorkspaceSessionList => new JsonObject
        {
            ["sessions"] = IntegrationJson.Node(service.List(p.Str("projectId"), p.OptionalStr("query"), p.Flag("includeArchived")))
        },
        ProtocolMethods.WorkspaceSessionCreate => Wrap(service.Create(p.Str("projectId"), p.OptionalStr("title"))),
        ProtocolMethods.WorkspaceSessionRename => Wrap(service.Rename(p.Str("projectId"), p.Str("sessionId"), p.OptionalStr("title"))),
        ProtocolMethods.WorkspaceSessionArchive => Wrap(service.Archive(p.Str("projectId"), p.Str("sessionId"), p.OptionalFlag("archived") ?? true)),
        ProtocolMethods.WorkspaceSessionDelete => new JsonObject { ["deleted"] = service.Delete(p.Str("projectId"), p.Str("sessionId")) },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static string? SessionId(RequestParams p) => p.OptionalStr("sessionId");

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
                Text(body, "bootId"),
                AttachmentDrafts(body)));
        }
        return drafts;
    }

    private static IReadOnlyList<WorkspaceSessionAttachmentDraft>? AttachmentDrafts(JsonObject body)
    {
        if (body["attachments"] is null) return null;
        if (body["attachments"] is not JsonArray array)
            throw new ParamException("'messages[].attachments' precisa ser uma lista de objetos.");

        var drafts = new List<WorkspaceSessionAttachmentDraft>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonObject attachment)
                throw new ParamException("'messages[].attachments' precisa ser uma lista de objetos.");
            drafts.Add(new WorkspaceSessionAttachmentDraft(
                Text(attachment, "name") ?? throw new ParamException("'messages[].attachments[].name' é obrigatório."),
                Text(attachment, "mediaType"),
                Long(attachment, "byteLength")));
        }
        return drafts;
    }

    private static long? Long(JsonObject body, string name)
    {
        if (body[name] is not JsonValue value) return null;
        if (value.TryGetValue<long>(out var number)) return number;
        if (value.TryGetValue<int>(out var asInt)) return asInt;
        throw new ParamException($"'{name}' precisa ser um número inteiro.");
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
