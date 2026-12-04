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

// O mesmo Context Engine para o MCP (spock_context_bootstrap) e para o hook de sessão (context session): a IDE recebe o
// mesmo pacote, com a mesma versão, pelos dois caminhos. Listar vínculos não lê conta nenhuma.
internal static class ContextComposition
{
    // As intenções além do bootstrap e da arquitetura só existem quando quem monta passa a composição do motor (o servidor MCP passa); o
    // hook de sessão só pede o bootstrap e não passa, então não paga por elas. O runtime de busca é o do foco (evidência do índice).
    public static ContextEngine Engine(WorkspaceAuthorizer workspace, string dataRoot, IClock clock, IAuditLog audit, IConnectorTransport transport,
        ITokenizers tokenizers, EngineComposition? composition = null, IKnowledgeSearchRuntime? search = null)
    {
        var integrations = LocalIntegrationHub.Create(dataRoot, workspace, clock, transport);
        return new ContextEngine(workspace, new HarnessStatusService(workspace, new LocalProjectFilesFactory(), clock), new FileTechnologyProfileStore(dataRoot),
            tokenizers, clock, integrations, LocalCloudHub.Create(dataRoot, workspace, clock, audit),
            sources: composition?.ContextSources(workspace, integrations, search, new LocalProjectFilesFactory()),
            index: new FileKnowledgeRefreshStore(dataRoot));
    }
}
