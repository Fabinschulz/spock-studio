using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Cloud;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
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
        Configure = new ConfigureProjectService(Workspace, Files, Runner, Store, Clock, Tracker, Settings,
            projectId => Workspace.StableIdOf(projectId) is { } stable ? Application.Databases.DatabaseConnectionService.PendingDeclarations(connections.Read(stable)) : [],
            new ContextProbe(Workspace, () => _context.Value, tokenizers));
        Runs = new RunQueries(Tracker, Store, new RunCatalog(Store, Workspace, Tracker));
    }

    private readonly Lazy<ContextEngine> _context;

    // O mesmo contexto do hook de sessão e do MCP, só leitura: listar vínculos e conexões não chama conta nenhuma, então o transporte
    // das integrações e a cloud sem provedores nunca são usados.
    public ContextEngine Context => _context.Value;

    private ContextEngine BuildContext(ITokenizers tokenizers) =>
        new(Workspace, new HarnessStatusService(Workspace, Files, Clock), new FileTechnologyProfileStore(DataRoot), tokenizers, Clock,
            LocalIntegrationHub.Create(DataRoot, Workspace, Clock, new HttpsConnectorTransport()),
            new CloudHub(new FileCloudStore(DataRoot), new CloudProviderRegistry([]), Workspace, Clock, new FileAuditLog(DataRoot, Clock)));

    public string DataRoot { get; }
    public FileRunStore Store { get; }
    public WorkspaceAuthorizer Workspace { get; }
    public RunTracker Tracker { get; }
    public ModelKeyring Settings { get; }
    public ConfigureProjectService Configure { get; }
    public RunQueries Runs { get; }
    public IProcessRunner Runner { get; } = new SystemProcessRunner();
    public IProjectFilesFactory Files { get; } = new LocalProjectFilesFactory();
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
