using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Cloud;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Iac;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure.Cloud;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// Só o motor lembra as pastas autorizadas (na CLI a pasta passada já é a autorização) e cada um decide para onde vão os eventos.
public sealed class LocalEngine
{
    private LocalEngine(string dataRoot, Action<string, int, string, JsonObject, DateTimeOffset> emit, bool rememberWorkspaces)
    {
        DataRoot = dataRoot;
        Store = new FileRunStore(dataRoot);
        Workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), rememberWorkspaces ? new FileWorkspaceRegistry(dataRoot) : null);
        Tracker = new RunTracker(emit, Clock);
        Settings = new ModelKeyring(dataRoot, LocalIntegrationHub.SecretVault(dataRoot));
        var connections = new Databases.FileDatabaseConnectionStore(dataRoot);
        var tokenizers = new TiktokenTokenizers();
        _context = new Lazy<ContextEngine>(() => BuildContext(tokenizers));
        var reviews = new CodeReviewService(Workspace, new GitChangeReader(Runner, Files), new FileReviewStore(dataRoot), Clock, Files,
            new FileAuditLog(dataRoot, Clock));
        Configure = new ConfigureProjectService(Workspace, Files, Runner, Store, Clock, Tracker, Settings,
            projectId => Workspace.StableIdOf(projectId) is { } stable ? Application.Databases.DatabaseConnectionService.PendingDeclarations(connections.Read(stable)) : [],
            new ContextProbe(Workspace, () => _context.Value, tokenizers), new ApplyReviewer(reviews));
        Runs = new RunQueries(Tracker, Store, new RunCatalog(Store, Workspace, Tracker), Files, Workspace);
    }

    private readonly Lazy<ContextEngine> _context;

    // O Python do foco do contexto só sobe na primeira busca; quem pede o contexto sem foco nunca o inicia.
    private readonly Lazy<LoopbackAiRuntime> _search = new(() => new LoopbackAiRuntime());

    // O mesmo contexto do hook de sessão e do MCP, só leitura: listar vínculos e conexões não chama conta nenhuma, então o transporte
    // das integrações e a cloud sem provedores nunca são usados.
    public ContextEngine Context => _context.Value;

    // A composição serve só para ler (gestão da IDE, layout e histórico de IaC): nada aqui instala ferramenta, então a política da edição,
    // que decide instalação, não muda o que o pacote diz. Vive até o fim do processo, como o próprio motor.
    private ContextEngine BuildContext(ITokenizers tokenizers)
    {
        var audit = new FileAuditLog(DataRoot, Clock);
        var integrations = LocalIntegrationHub.Create(DataRoot, Workspace, Clock, new HttpsConnectorTransport());
        var composition = new EngineComposition(DataRoot, Clock, audit, Runner, IacDistributionPolicy.Unrestricted);
        return new ContextEngine(Workspace, new HarnessStatusService(Workspace, Files, Clock), new FileTechnologyProfileStore(DataRoot), tokenizers, Clock,
            integrations, new CloudHub(new FileCloudStore(DataRoot), new CloudProviderRegistry([]), Workspace, Clock, audit),
            sources: composition.ContextSources(Workspace, integrations, _search.Value, Files), index: new FileKnowledgeRefreshStore(DataRoot),
            deliveries: new FileContextDeliveryStore(DataRoot));
    }

    /// <summary>Encerra o Python da busca, se o contexto com foco o iniciou. A CLI chama ao fim do comando.</summary>
    public Task ShutdownSearchAsync() => _search.IsValueCreated ? _search.Value.ShutdownAsync() : Task.CompletedTask;

    public string DataRoot { get; }
    public FileRunStore Store { get; }
    public WorkspaceAuthorizer Workspace { get; }
    public RunTracker Tracker { get; }
    public ModelKeyring Settings { get; }
    public ConfigureProjectService Configure { get; }
    public RunQueries Runs { get; }
    public IProcessRunner Runner { get; } = new SystemProcessRunner();
    public IProjectFilesFactory Files { get; } = new LocalProjectFilesFactory();
    public IFileSystem FileSystem { get; } = new LocalFileSystem();
    public IClock Clock { get; } = new SystemClock();

    public static LocalEngine Create(string dataRoot, Action<string, int, string, JsonObject, DateTimeOffset> emit, bool rememberWorkspaces) =>
        new(dataRoot, emit, rememberWorkspaces);

    // Ctrl+C como cancelamento, em vez de encerrar o processo no meio de uma escrita.
    public static CancellationTokenSource ConfigureConsole()
    {
        var utf8 = new UTF8Encoding(false);
        Console.InputEncoding = utf8;
        Console.OutputEncoding = utf8;
        var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        return cts;
    }
}
