using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Repositories;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Runtime;

// Fachada v0 do Intelligence Gateway (ADR-0017): uma só fábrica da atualização do índice e do frescor git para a IDE.
// UI e MCP compartilham KnowledgeRefreshService / ProjectIndexCheck; não há segundo índice nem segundo Brain.
internal static class IntelligenceGatewayComposition
{
    public static Func<string, CancellationToken, Task<KnowledgeRefresh>> IndexRefresh(
        string dataRoot, IClock clock, IConnectorTransport transport, IAiRuntime runtime, FileKnowledgeRefreshStore refreshStore,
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
}
