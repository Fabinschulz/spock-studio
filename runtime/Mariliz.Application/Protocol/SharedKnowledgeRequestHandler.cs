using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Registry;

namespace Mariliz.Application.Protocol;

internal sealed class SharedKnowledgeRequestHandler(SharedKnowledgeService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.KnowledgeShared;

    Task<JsonObject> IRequestHandler.HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(Handle(method, p));

    public JsonObject Handle(string method, RequestParams p) => method switch
    {
        ProtocolMethods.KnowledgeSharedCheck => new JsonObject
        {
            ["findings"] = new JsonArray(service.Check(p.Str("projectId"), p.Str("entryId"), Draft(p)).Select(item => IntegrationJson.Node(item)).ToArray())
        },
        ProtocolMethods.KnowledgeSharedPromote => new JsonObject { ["entry"] = IntegrationJson.Node(service.Promote(p.Str("projectId"), p.Str("entryId"), Draft(p))) },
        ProtocolMethods.KnowledgeSharedDemote => new JsonObject { ["entry"] = IntegrationJson.Node(service.Demote(p.Str("entryId"), p.OptionalStr("note"))) },
        ProtocolMethods.KnowledgeSharedList => new JsonObject { ["entries"] = new JsonArray(service.List(p.OptionalStr("state")).Select(item => View(item)).ToArray()) },
        ProtocolMethods.KnowledgeSharedGet => new JsonObject { ["entry"] = View(service.Get(p.Str("entryId"))) },
        ProtocolMethods.KnowledgeSharedConsumption => new JsonObject { ["consumption"] = IntegrationJson.Node(service.Consumption(p.Str("projectId"))) },
        ProtocolMethods.KnowledgeSharedConsume => new JsonObject { ["consumption"] = IntegrationJson.Node(service.SetConsumption(p.Str("projectId"), p.Flag("enabled"))) },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    // Campo em branco não é erro de protocolo: a conferência o aponta como achado, e a tela mostra todos de uma vez.
    private static SharedDraft Draft(RequestParams p) =>
        new(p.OptionalStr("title") ?? "", p.OptionalStr("whatIs") ?? "", p.OptionalStr("problem") ?? "", p.OptionalStr("whenToUse") ?? "",
            p.OptionalStr("whenToAvoid") ?? "", p.StringList("technologies"));

    // O nome do projeto de origem e o estado do registro dele vão ao lado do conhecimento: só a tela da pessoa lê este método.
    private static JsonNode View(SharedView view)
    {
        var node = IntegrationJson.Node(view.Entry)!.AsObject();
        node["sourceProject"] = view.SourceProject;
        node["sourceState"] = view.SourceState;
        return node;
    }
}
