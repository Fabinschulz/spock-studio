using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Cloud;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Runtime;

// O mesmo Context Engine para MCP, Boot da IDE e hook de sessão (IntelligenceGatewayComposition): a IDE recebe o mesmo Brain.
// Listar vínculos não lê conta nenhuma.
internal static class ContextComposition
{
    // As intenções além do bootstrap só entram com a composição do motor (MCP, Boot e hook passam via IdeContextStack).
    // O runtime de busca é o do foco (evidência do índice). O cache de pacotes só serve se quem monta guardar um e o passar sempre.
    public static ContextEngine Engine(WorkspaceAuthorizer workspace, string dataRoot, IClock clock, IAuditLog audit, IConnectorTransport transport,
        ITokenizers tokenizers, EngineComposition? composition = null, IKnowledgeSearchRuntime? search = null, ContextPackageCache? cache = null)
    {
        var integrations = LocalIntegrationHub.Create(dataRoot, workspace, clock, transport);
        return new ContextEngine(workspace, new HarnessStatusService(workspace, new LocalProjectFilesFactory(), clock), new FileTechnologyProfileStore(dataRoot),
            tokenizers, clock, integrations, LocalCloudHub.Create(dataRoot, workspace, clock, audit),
            sources: composition?.ContextSources(workspace, integrations, search, new LocalProjectFilesFactory()),
            index: new FileKnowledgeRefreshStore(dataRoot), deliveries: new FileContextDeliveryStore(dataRoot), cache: cache);
    }
}
