using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Repositories;

namespace Mariliz.Application.Protocol;

internal sealed class RepositoryRequestHandler(RepositoryServices services) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Repository;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.RepositoryResolve => new JsonObject { ["resolution"] = IntegrationJson.Node(await services.Discovery.ResolveAsync(Target(p), ct)) },
        ProtocolMethods.RepositoryPrepare => new JsonObject { ["outcome"] = IntegrationJson.Node(await services.Preparation.PrepareAsync(
            new PrepareRequest(Target(p), p.Str("branch"), p.Str("brief"), p.OptionalStr("baseBranch"), BaseSource(p), p.Has("fetch") ? p.Flag("fetch") : true), ct)) },
        ProtocolMethods.RepositoryCatalog => new JsonObject { ["catalog"] = IntegrationJson.Node(await services.Catalog.ListAsync(p.OptionalStr("query"), ct)) },
        ProtocolMethods.RepositoryWorkspaces => new JsonObject { ["workspaces"] = IntegrationJson.Node(await services.Lifecycle.ListAsync(p.OptionalStr("projectId"), ct)) },
        ProtocolMethods.RepositoryDiscard => new JsonObject { ["result"] = IntegrationJson.Node(await services.Lifecycle.DiscardAsync(p.Str("projectId"), p.Str("branch"), ct)) },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static RepositoryRequest Target(RequestParams p) => new(p.OptionalStr("projectId"), p.OptionalStr("url"), p.OptionalStr("hint"));

    private static string? BaseSource(RequestParams p)
    {
        var source = p.OptionalStr("baseSource");
        return source is null or BaseSourceChoices.Remote or BaseSourceChoices.Local ? source : throw new ParamException("'baseSource' precisa ser 'remote' ou 'local'.");
    }
}
