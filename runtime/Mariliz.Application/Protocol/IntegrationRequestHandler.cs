using Mariliz.Application.Preflight;
using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Protocol;

// A credencial entra em connection.create e connection.rotate e nunca volta: nenhuma resposta daqui a contém. No login com a conta
// não há credencial no pedido: o que volta de connection.oauth.begin é o endereço de autorização, que não leva segredo.
internal sealed class IntegrationRequestHandler(IntegrationHub hub) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Integrations;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.IntegrationCatalog => Catalog(),
        ProtocolMethods.ConnectionList => new JsonObject { ["connections"] = Array(hub.Connections.List().Select(ConnectionJson)) },
        ProtocolMethods.ConnectionCreate => Connection(await CreateAsync(p, ct)),
        ProtocolMethods.ConnectionTest => Connection(await hub.Connections.TestAsync(p.Str("connectionId"), ct)),
        // Numa conexão que usa o login de uma ferramenta não há credencial a enviar: `secret` pode faltar.
        ProtocolMethods.ConnectionRotate => Connection(await hub.Connections.RotateAsync(p.Str("connectionId"), p.OptionalStr("secret") ?? "", ct)),
        ProtocolMethods.ConnectionDisconnect => Connection(await hub.Connections.DisconnectAsync(p.Str("connectionId"), ct)),
        ProtocolMethods.ConnectionRemove => await RemovedAsync(hub.Connections.RemoveAsync(p.Str("connectionId"), ct)),
        ProtocolMethods.ConnectionOAuthBegin => await BeginOAuthAsync(p, ct),
        ProtocolMethods.ConnectionOAuthCancel => new JsonObject { ["cancelled"] = OAuth().Cancel(p.Str("loginId")) },
        ProtocolMethods.ConnectionReach => new JsonObject { ["connections"] = Array(hub.Reach.List().Select(reach => IntegrationJson.Node(reach))) },
        ProtocolMethods.IntegrationList => new JsonObject
        {
            ["integrations"] = Array(hub.Projects.List(p.Str("projectId")).Select(IntegrationJsonOf))
        },
        ProtocolMethods.IntegrationLink => Integration(await hub.Projects.LinkAsync(
            p.Str("projectId"), p.Str("connectionId"), p.Str("resource"), p.StringList("dataKinds"), ct)),
        ProtocolMethods.IntegrationConfigure => Integration(hub.Projects.Configure(
            p.Str("projectId"), p.Str("integrationId"), OptionalKinds(p), p.OptionalFlag("feedsKnowledge"), p.OptionalEnum<IdeLevel>("ide"), p.OptionalFlag("trackProgress"))),
        ProtocolMethods.IntegrationUnlink => Removed(() => hub.Projects.Unlink(p.Str("projectId"), p.Str("integrationId"))),
        ProtocolMethods.IntegrationSync => new JsonObject
        {
            ["sync"] = IntegrationJson.Node(hub.Sync.Start(p.Str("projectId"), p.Str("integrationId")))
        },
        ProtocolMethods.IntegrationHistory => new JsonObject
        {
            ["syncs"] = Array(hub.Sync.History(p.Str("projectId"), p.Str("integrationId")).Select(e => IntegrationJson.Node(e)))
        },
        ProtocolMethods.IntegrationWorkItemPrepare => new JsonObject
        {
            ["ticket"] = IntegrationJson.Node(await hub.Tickets.PrepareAsync(
                p.Str("projectId"), p.Str("integrationId"), p.Str("key"), p.OptionalFlag("downloadAttachments") ?? true, ct))
        },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    public Task ShutdownAsync() => hub.Sync.ShutdownAsync();

    private JsonObject Catalog() => new()
    {
        ["vaultAvailable"] = hub.VaultAvailable,
        ["vaultName"] = hub.VaultName,
        ["vaultHint"] = hub.VaultHint,
        ["connectors"] = Array(hub.Connectors.Catalog().Select(d => IntegrationJson.Node(d)))
    };

    // `credentialSource` ausente vale `token`, como antes.
    private Task<IntegrationConnection> CreateAsync(RequestParams p, CancellationToken ct)
    {
        var source = p.OptionalStr("credentialSource") ?? CredentialSources.Token;
        if (!CredentialSources.IsKnown(source)) throw new ParamException("'credentialSource' deve ser 'token' ou 'cli'.");
        return source == CredentialSources.Cli
            ? hub.Connections.CreateFromCliAsync(p.Str("provider"), p.Str("name"), ct)
            : hub.Connections.CreateAsync(p.Str("provider"), p.Str("name"), p.StringMap("settings"), p.Str("secret"), ct);
    }

    // O motor só abre a espera: o navegador é aberto pelo host, e o término chega como o evento connection.oauth.completed.
    // `connectionId` refaz a autorização de uma conexão que já existe; sem ele nasce uma conexão nova.
    private async Task<JsonObject> BeginOAuthAsync(RequestParams p, CancellationToken ct)
    {
        var start = await OAuth().BeginAsync(
            p.Str("provider"), p.OptionalStr("name") ?? "", p.Has("settings") ? p.StringMap("settings") : new Dictionary<string, string>(),
            p.OptionalStr("connectionId"), ct);
        return new JsonObject
        {
            ["login"] = new JsonObject
            {
                ["loginId"] = start.LoginId, ["authorizationUrl"] = start.AuthorizationUrl, ["expiresAt"] = IntegrationJson.Node(start.ExpiresAt)
            }
        };
    }

    private OAuthConnectionService OAuth() => hub.OAuth ?? throw IntegrationErrors.OAuthUnsupported();

    private JsonObject Connection(IntegrationConnection connection) => new() { ["connection"] = ConnectionJson(connection) };

    private JsonNode? ConnectionJson(IntegrationConnection connection)
    {
        var json = IntegrationJson.Node(connection)!.AsObject();
        json["projects"] = hub.Connections.ProjectsUsing(connection.Id);
        json["health"] = IntegrationJson.Node(ConnectionHealth.Of(connection));
        return json;
    }

    private JsonObject Integration(ProjectIntegration integration) => new() { ["integration"] = IntegrationJsonOf(integration) };

    private JsonNode? IntegrationJsonOf(ProjectIntegration integration)
    {
        var connection = hub.Connections.List().FirstOrDefault(c => c.Id == integration.ConnectionId);
        var synced = hub.Projects.Data(integration);
        var items = synced.Items.Values;

        var json = IntegrationJson.Node(integration)!.AsObject();
        json["connectionName"] = connection?.Name ?? "";
        json["connectionStatus"] = IntegrationJson.Node(connection?.Status ?? ConnectionStatus.Disconnected);
        json["checkpoint"] = IntegrationJson.Node(synced.Checkpoint);
        json["syncing"] = hub.Activity.IsRunning(integration.Id);
        json["lastSync"] = IntegrationJson.Node(synced.History.FirstOrDefault());
        json["items"] = new JsonObject
        {
            ["total"] = items.Count,
            ["byKind"] = Counts(items.GroupBy(i => i.Item.Kind)),
            ["byStatusCategory"] = Counts(items.GroupBy(i => i.Item.StatusCategory)),
            ["lastSyncedAt"] = IntegrationJson.Node(synced.AsOf)
        };
        return json;
    }

    private static JsonObject Counts(IEnumerable<IGrouping<string, StoredWorkItem>> groups)
    {
        var counts = new JsonObject();
        foreach (var group in groups.OrderBy(g => g.Key, StringComparer.Ordinal)) counts[group.Key] = group.Count();
        return counts;
    }

    private static IReadOnlyList<string>? OptionalKinds(RequestParams p) => p.Has("dataKinds") ? p.StringList("dataKinds") : null;

    private static JsonObject Removed(Action remove)
    {
        remove();
        return new JsonObject { ["removed"] = true };
    }

    private static async Task<JsonObject> RemovedAsync(Task remove)
    {
        await remove;
        return new JsonObject { ["removed"] = true };
    }

    private static JsonArray Array(IEnumerable<JsonNode?> nodes) => new(nodes.ToArray());
}
