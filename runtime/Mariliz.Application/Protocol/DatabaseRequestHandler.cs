using System.Text.Json.Nodes;
using Mariliz.Application.Databases;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Protocol;

// A senha entra em database.save e nunca volta: nenhuma resposta daqui a contém.
internal sealed class DatabaseRequestHandler(DatabaseConnectionService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Database;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.DatabaseList => Overview(await service.ReadAsync(p.Str("projectId"), ct)),
        ProtocolMethods.DatabaseSave => Saved(service.Save(p.Str("projectId"), Input(p))),
        ProtocolMethods.DatabaseRemove => Overview(service.Remove(p.Str("projectId"), p.Str("id"))),
        ProtocolMethods.DatabaseCheck => new JsonObject
        {
            ["check"] = IntegrationJson.Node(await service.CheckAsync(p.Str("projectId"), p.Str("id"), ct))
        },
        ProtocolMethods.DatabaseQuery => new JsonObject
        {
            ["query"] = IntegrationJson.Node(await service.QueryAsync(p.Str("projectId"), p.Str("id"), p.Str("sql"), ct))
        },
        ProtocolMethods.DatabaseExplain => new JsonObject
        {
            ["query"] = IntegrationJson.Node(await service.ExplainAsync(p.Str("projectId"), p.Str("id"), p.Str("sql"), ct))
        },
        ProtocolMethods.DatabaseSchema => new JsonObject
        {
            ["schema"] = IntegrationJson.Node(await service.SchemaAsync(p.Str("projectId"), p.Str("id"), ct))
        },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static DatabaseInput Input(RequestParams p) => new(
        p.Str("id"), p.Str("engine"), p.Flag("ssl"), p.OptionalStr("path"), p.OptionalInt("maxRows"),
        p.OptionalStr("host") ?? "", p.OptionalInt("port"), p.OptionalStr("database") ?? "", p.OptionalStr("user") ?? "", p.OptionalStr("password") ?? "");

    private static JsonObject Overview(DatabaseOverview overview) => new() { ["overview"] = IntegrationJson.Node(overview) };

    private static JsonObject Saved(DatabaseSaved saved) => new()
    {
        ["overview"] = IntegrationJson.Node(saved.Overview),
        ["declarationInSync"] = saved.DeclarationInSync,
        ["warnings"] = IntegrationJson.Node(saved.Warnings ?? [])
    };
}
