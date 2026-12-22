using Mariliz.Application.Cloud;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Engineering;
using Mariliz.Application.Iac;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;
using Mariliz.Application.Registry;
using Mariliz.Application.Timeline;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Iac;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// O sidecar e o servidor MCP montam a IaC e a gestão por aqui. Montadas em dois lugares, divergiram: o MCP rodava sem a
// política da edição e sem o histórico de riscos. O que muda de um para o outro (pasta autorizada, cloud, diário) entra
// como argumento, à vista de quem chama.
public sealed class EngineComposition : IDisposable
{
    private readonly IClock _clock;
    private readonly IAuditLog _audit;
    private readonly IProcessRunner _runner;
    // OpenTofu (padrão, gratuito) e Terraform ficam numa pasta própria dos dados do Spock; nada é instalado sem um pedido da
    // pessoa pela interface.
    private readonly OpenTofuToolchain _openTofu;
    private readonly HashiCorpTerraformToolchain _terraform;
    // O state de cada raiz é lido como texto; o registro garante que dois projetos do Spock não dividam o mesmo state.
    private readonly IacStateReader _states = new();
    private readonly FileIacStateRegistry _registry;

    public EngineComposition(string dataRoot, IClock clock, IAuditLog audit, IProcessRunner runner, IacDistributionPolicy iacPolicy)
    {
        DataRoot = dataRoot;
        IacPolicy = iacPolicy;
        _clock = clock;
        _audit = audit;
        _runner = runner;
        _openTofu = new OpenTofuToolchain(dataRoot, ExecutableLocator.FromEnvironment());
        _terraform = new HashiCorpTerraformToolchain(dataRoot, ExecutableLocator.FromEnvironment());
        _registry = new FileIacStateRegistry(dataRoot);
    }

    public string DataRoot { get; }

    public IacDistributionPolicy IacPolicy { get; }

    public IacRuntimeService IacRuntimes(WorkspaceAuthorizer workspace) =>
        new([_openTofu, _terraform], new FileIacSettingsStore(DataRoot), new IacConfigReader(), _runner, workspace, _clock, _audit, IacPolicy);

    public IacOperationService IacOperations(IacRuntimeService runtimes, WorkspaceAuthorizer workspace, CloudHub? cloud) =>
        new(runtimes, new CliIacRuntimeFactory(_runner, DataRoot), new IacConfigReader(), new FileIacWorkArea(DataRoot), workspace, cloud,
            _clock, _audit, _states, _registry);

    public IacStateService IacState(WorkspaceAuthorizer workspace, CloudHub? cloud, IProjectFilesFactory files, IRunStore store, RunTracker tracker) =>
        new(workspace, new IacConfigReader(), _states, _registry, cloud, files, store, _runner, _clock, tracker, _audit);

    /// <param name="forIde">Para o que sai do Spock rumo a uma IDE: fonte com <see cref="IdeLevel.None"/> não entra nos números, e a chave
    /// e o título de item só saem nos níveis <see cref="IdeLevel.Items"/> e <see cref="IdeLevel.Full"/>.</param>
    public ManagementService Management(WorkspaceAuthorizer workspace, IntegrationHub hub, bool forIde = false) =>
        new(workspace, hub, _clock, new FileRiskHistoryStore(DataRoot), forIde ? integration => integration.Policy.Ide != IdeLevel.None : null,
            new FileReviewStore(DataRoot), forIde ? integration => integration.Policy.Ide >= IdeLevel.Items : null);

    /// <summary>
    /// De onde as intenções development, management, infrastructure, delivery e investigation do Context Engine leem. Tudo sob demanda: o bootstrap, que o
    /// hook de sessão chama a cada abertura, não monta nada disto. A gestão é a da IDE (fonte fechada nem entra nos números), e a IaC
    /// não recebe a cloud, como no servidor MCP: layout e histórico não leem conta nenhuma.
    /// </summary>
    /// <param name="search">O runtime do índice, para a evidência do foco e para o mapa da intenção architecture. Sem ele (ou sem <paramref name="files"/>), o foco diz que não há busca; sem ele, a arquitetura diz que não há mapa.</param>
    /// <param name="files">Para o foco conferir o caminho e para a linha do tempo ler as revisões do Harness.</param>
    /// <summary>
    /// Quem grava cada busca por texto no registro do projeto. Todo ponto que monta um <see cref="ProjectIndexSearch"/> usa o mesmo, para a busca
    /// da IDE, a do aplicativo e a evidência por foco caírem no mesmo histórico.
    /// </summary>
    public SearchExecutionRecorder SearchExecutions() =>
        new(new FileSearchExecutionStore(DataRoot), _clock, new FileKnowledgeRefreshStore(DataRoot));

    public ContextSources ContextSources(WorkspaceAuthorizer workspace, IntegrationHub hub, IKnowledgeSearchRuntime? search = null, IProjectFilesFactory? files = null)
    {
        var operations = new Lazy<IacOperationService>(() => IacOperations(IacRuntimes(workspace), workspace, cloud: null));
        var decisions = new FileDecisionStore(DataRoot);
        var runs = new FileRunStore(DataRoot);
        var knowledge = new FileKnowledgeStore(DataRoot);
        return new ContextSources(
            consumer => Management(workspace, hub, forIde: consumer == ContextConsumer.Ide),
            decisions,
            new FileReviewStore(DataRoot),
            projectId => operations.Value.Layout(projectId),
            projectId => operations.Value.History(projectId),
            search is null || files is null ? null : new ProjectIndexSearch(files, decisions, search, DataRoot, knowledge,
                new SharedKnowledgeAccess(new FileSharedKnowledgeStore(DataRoot), new FileTechnologyProfileStore(DataRoot), _audit), SearchExecutions()),
            files,
            // Só revisões do Harness e execuções: integrações e riscos têm política própria por vínculo, que a linha do tempo não aplica.
            projectId => new ProjectTimelineService(workspace, _clock, runs, files is null ? null : new HarnessRevisionService(workspace, files, runs))
                .Read(projectId, [TimelineKinds.Harness, TimelineKinds.Run], ContextEngine.InvestigationChanges, null),
            knowledge,
            // O mesmo cliente do impacto e da análise de arquitetura, sobre o mesmo runtime e a mesma pasta de dados do índice: um caminho só até o motor.
            search is null ? null : new ProjectStructureMap(search, DataRoot));
    }

    public void Dispose()
    {
        _openTofu.Dispose();
        _terraform.Dispose();
    }
}
