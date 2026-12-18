using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Repositories;

namespace Mariliz.Application.Protocol;

internal sealed class RepositoryRequestHandler(RepositoryServices services) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Repository;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.RepositoryResolve => await ResolveAsync(p, ct),
        ProtocolMethods.RepositoryPrepare => new JsonObject { ["outcome"] = IntegrationJson.Node(await services.Preparation.PrepareAsync(
            new PrepareRequest(Target(p), p.Str("branch"), p.Str("brief"), p.OptionalStr("baseBranch"), BaseSource(p), p.Has("fetch") ? p.Flag("fetch") : true,
                p.Has("submodules") && p.Flag("submodules"), p.Has("lfs") && p.Flag("lfs"), !p.Has("persistIntelligence") || p.Flag("persistIntelligence")), ct)) },
        ProtocolMethods.RepositoryCatalog => new JsonObject { ["catalog"] = IntegrationJson.Node(await services.Catalog.ListAsync(p.OptionalStr("query"), ct)) },
        ProtocolMethods.RepositoryWorkspaces => new JsonObject { ["workspaces"] = IntegrationJson.Node(await services.Lifecycle.ListAsync(p.OptionalStr("projectId"), ct)) },
        ProtocolMethods.RepositoryDiscard => new JsonObject { ["result"] = IntegrationJson.Node(await services.Lifecycle.DiscardAsync(p.Str("projectId"), p.Str("branch"), ct)) },
        ProtocolMethods.RepositoryCleanup => await CleanupAsync(p, ct),
        ProtocolMethods.RepositoryAutoCleanup => await AutoCleanupAsync(p, ct),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    // As bases só vêm quando o projeto local está pronto: sem a pasta não há branches para listar. Ler não usa a rede nem escreve.
    private async Task<JsonObject> ResolveAsync(RequestParams p, CancellationToken ct)
    {
        var resolution = await services.Discovery.ResolveAsync(Target(p), ct);
        var result = new JsonObject { ["resolution"] = IntegrationJson.Node(resolution) };
        if (resolution is { State: ResolutionStates.Ready, ProjectId: { } projectId })
            result["bases"] = IntegrationJson.Node(await services.Preparation.BasesAsync(projectId, ct));
        return result;
    }

    // Sem `apply` é só o plano (nada muda). Com `apply`, só o que a pessoa listou e que ainda é abandonado e seguro.
    private async Task<JsonObject> CleanupAsync(RequestParams p, CancellationToken ct)
    {
        var minIdleDays = p.OptionalInt("minIdleDays");
        if (p.Has("apply") && p.Flag("apply"))
            return new JsonObject { ["outcome"] = IntegrationJson.Node(await services.Retention.ApplyAsync(p.StringList("workspaces"), p.StringList("clones"), minIdleDays, ct)) };
        return new JsonObject { ["plan"] = IntegrationJson.Node(await services.Retention.PlanAsync(p.OptionalStr("projectId"), minIdleDays, ct)) };
    }

    // Ajusta o que veio (`enabled`, `minIdleDays`) e, com `run`, roda a limpeza se estiver ligada e vencida. Sempre devolve o estado.
    private async Task<JsonObject> AutoCleanupAsync(RequestParams p, CancellationToken ct)
    {
        var auto = services.AutoCleanup;
        if (p.Has("enabled") || p.Has("minIdleDays")) auto.Configure(p.Has("enabled") ? p.Flag("enabled") : null, p.OptionalInt("minIdleDays"));
        var state = p.Has("run") && p.Flag("run") ? await auto.RunIfDueAsync(ct) : auto.Get();
        return new JsonObject { ["autoCleanup"] = IntegrationJson.Node(state) };
    }

    private static RepositoryRequest Target(RequestParams p) => new(p.OptionalStr("projectId"), p.OptionalStr("url"), p.OptionalStr("hint"));

    private static string? BaseSource(RequestParams p)
    {
        var source = p.OptionalStr("baseSource");
        return source is null or BaseSourceChoices.Remote or BaseSourceChoices.Local ? source : throw new ParamException("'baseSource' precisa ser 'remote' ou 'local'.");
    }
}
