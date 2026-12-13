using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Registry;
using Mariliz.Application.Repositories;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Runtime;

/// <summary>
/// Fachada v1 do Intelligence Gateway (ADR-0017): uma fábrica do índice e do Context Engine para MCP, Boot da IDE e hook de sessão.
/// UI e adaptadores não montam Brain/índice à parte - amplificam o mesmo núcleo.
/// </summary>
internal static class IntelligenceGatewayComposition
{
    public static Func<string, CancellationToken, Task<KnowledgeRefresh>> IndexRefresh(
        string dataRoot, IClock clock, IConnectorTransport transport, LoopbackAiRuntime runtime, FileKnowledgeRefreshStore refreshStore,
        SharedKnowledgeAccess sharedAccess)
    {
        return (projectId, token) =>
        {
            var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(dataRoot));
            var feed = new KnowledgeFeed(new LocalProjectFilesFactory(), LocalIntegrationHub.Create(dataRoot, workspace, clock, transport).ExternalKnowledge,
                new DecisionMemory(workspace, new FileDecisionStore(dataRoot)), new ApprovedKnowledgeMemory(workspace, new FileKnowledgeStore(dataRoot), new LocalProjectFilesFactory()),
                new SharedKnowledgeMemory(workspace, sharedAccess), new SpockWorkMemory(workspace, new FileRunStore(dataRoot), new FileReviewStore(dataRoot)),
                new ReleaseDocuments(new SystemProcessRunner()));
            return new KnowledgeRefreshService(workspace, feed, runtime, runtime, refreshStore, dataRoot, clock, refreshStore, new GitTrackedReader(new SystemProcessRunner()),
                    new GitHistoryReader(new SystemProcessRunner()))
                .RefreshAsync(projectId, token, KnowledgeRefreshMode.Fast);
        };
    }

    public static ProjectIndexCheck IndexCheck(WorkspaceAuthorizer workspace, string dataRoot, FileKnowledgeRefreshStore refreshStore) =>
        RepositoryServices.CreateIndexCheck(workspace, new SystemProcessRunner(), dataRoot, refreshStore);

    /// <summary>
    /// Stack compartilhado: refresh do índice + ContextEngine com as mesmas fontes do MCP.
    /// O servidor MCP (processo longo) usa o Wait padrão; o hook de sessão não sobe Python neste stack.
    /// </summary>
    public static IdeContextStack CreateIdeContextStack(
        string dataRoot,
        IClock clock,
        IAuditLog audit,
        IConnectorTransport transport,
        LoopbackAiRuntime runtime,
        EngineComposition composition,
        CancellationToken lifetime = default,
        TimeSpan? indexWait = null)
    {
        var refreshStore = new FileKnowledgeRefreshStore(dataRoot);
        var sharedAccess = new SharedKnowledgeAccess(new FileSharedKnowledgeStore(dataRoot), new FileTechnologyProfileStore(dataRoot), audit);
        var refreshIndex = IndexRefresh(dataRoot, clock, transport, runtime, refreshStore, sharedAccess);
        var indexed = new IdeIndexRefresh(runtime, refreshIndex, clock, audit, lifetime)
        {
            Wait = indexWait ?? IdeIndexRefresh.DefaultWait
        };
        return new IdeContextStack(composition, transport, refreshStore, sharedAccess, refreshIndex, indexed, new ContextPackageCache());
    }
}

/// <summary>Peças do gateway IDE reutilizadas por MCP e Boot - um só Brain/índice.</summary>
internal sealed class IdeContextStack(
    EngineComposition composition,
    IConnectorTransport transport,
    FileKnowledgeRefreshStore refreshStore,
    SharedKnowledgeAccess sharedAccess,
    Func<string, CancellationToken, Task<KnowledgeRefresh>> refreshIndex,
    IdeIndexRefresh indexed,
    ContextPackageCache packages)
{
    public EngineComposition Composition => composition;
    public IConnectorTransport Transport => transport;
    public FileKnowledgeRefreshStore RefreshStore => refreshStore;
    public SharedKnowledgeAccess SharedAccess => sharedAccess;
    public Func<string, CancellationToken, Task<KnowledgeRefresh>> RefreshIndex => refreshIndex;
    public IdeIndexRefresh Indexed => indexed;
    public ContextPackageCache Packages => packages;

    public ContextEngine Engine(WorkspaceAuthorizer workspace, IClock clock, IAuditLog audit, ITokenizers tokenizers) =>
        ContextComposition.Engine(workspace, composition.DataRoot, clock, audit, transport, tokenizers, composition, indexed, packages);
}
