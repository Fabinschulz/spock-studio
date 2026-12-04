using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Registry;

namespace Mariliz.Application.Protocol;

internal sealed class KnowledgeRegistryRequestHandler(KnowledgeRegistryService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.KnowledgeRegistry;

    Task<JsonObject> IRequestHandler.HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(Handle(method, p));

    public JsonObject Handle(string method, RequestParams p) => method switch
    {
        ProtocolMethods.KnowledgeRegistryPropose => Entry(service.Propose(
            p.Str("projectId"), p.Str("kind"), p.Str("title"), p.Str("text"), p.StringList("anchors"),
            new KnowledgeOrigin(KnowledgeRegistryService.PersonSource, null, null))),
        ProtocolMethods.KnowledgeRegistryList => new JsonObject
        {
            ["entries"] = new JsonArray(service.List(p.Str("projectId"), p.OptionalStr("state")).Select(View).ToArray())
        },
        ProtocolMethods.KnowledgeRegistryGet => new JsonObject { ["entry"] = View(service.Get(p.Str("projectId"), p.Str("entryId"))) },
        ProtocolMethods.KnowledgeRegistryApprove => Entry(service.Approve(
            p.Str("projectId"), p.Str("entryId"), p.OptionalStr("text"), p.OptionalStr("supersedes"), p.OptionalStr("note"))),
        ProtocolMethods.KnowledgeRegistryReject => Entry(service.Reject(p.Str("projectId"), p.Str("entryId"), p.OptionalStr("note"))),
        ProtocolMethods.KnowledgeRegistryInvalidate => Entry(service.Invalidate(p.Str("projectId"), p.Str("entryId"), p.OptionalStr("note"))),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static JsonObject Entry(KnowledgeEntry entry) => new() { ["entry"] = IntegrationJson.Node(entry) };

    // A atualidade vem ao lado do registro: é calculada contra o projeto de agora e não faz parte do que foi guardado.
    private static JsonNode View(KnowledgeView view)
    {
        var node = IntegrationJson.Node(view.Entry).AsObject();
        node["freshness"] = view.Freshness;
        return node;
    }
}
