using System.Net.Sockets;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Databases;

public static class DatabaseErrors
{
    public static EngineException Invalid(string message) => new("DATABASE_INVALID", message);

    public static EngineException WithoutStableId() => new("DATABASE_PROJECT_WITHOUT_ID",
        "Este projeto ainda não tem id no spock.yaml. Planeje e aplique o Harness para gravá-lo; só então o banco pode ser configurado.");

    public static EngineException VaultUnavailable() => new("DATABASE_VAULT_UNAVAILABLE",
        "Este sistema não oferece armazenamento protegido de credenciais. A senha não foi guardada e nada foi salvo.");

    public static EngineException NotFound() => new("DATABASE_NOT_FOUND", "Este banco não está configurado neste computador.");
}

/// <param name="Declared">O banco está no spock.yaml (o que a equipe versiona). Falso: foi configurado aqui e falta o plano que o declara.</param>
/// <param name="Local">O que a pessoa informou nesta máquina; a senha nunca está aqui.</param>
/// <param name="PasswordStored">A senha está no cofre do sistema. O valor não sai do motor.</param>
/// <param name="Configured">Tem tudo o que precisa para a IDE conectar nesta máquina. No SQLite: declarado e com o arquivo no lugar.</param>
/// <param name="SavedHere">Há um registro deste banco na pasta de dados desta máquina (o que a tela remove).</param>
/// <param name="FileExists">Só no SQLite: o arquivo do banco existe na pasta do projeto. Nulo nos bancos de rede.</param>
public sealed record DatabaseView(string Id, string Engine, bool Ssl, string? Path, int? MaxRows, bool Declared, DatabaseLocal? Local, bool PasswordStored,
    bool Configured, bool SavedHere = false, bool? FileExists = null);

public sealed record DatabaseLocal(string Host, int? Port, string Database, string User, DateTimeOffset SavedAt);

/// <param name="Node">O Node que o DBHub exige. Só vem na leitura da tela, e só quando há bancos; nulo nas demais respostas.</param>
/// <param name="Ide">O que o plano gravou para a IDE alcançar os bancos declarados. Só vem na leitura da tela, e só com bancos declarados.</param>
public sealed record DatabaseOverview(string ProjectId, string? StableId, bool VaultAvailable, string VaultName, string? VaultHint,
    IReadOnlyList<DatabaseView> Databases, NodeRuntimeStatus? Node = null, DatabaseIdeStatus? Ide = null);

/// <param name="Password">Entra aqui e nunca volta: não vai para o registro, o protocolo, o diário nem a auditoria.</param>
public sealed record DatabaseInput(string Id, string Engine, bool Ssl, string? Path, int? MaxRows, string Host, int? Port, string Database, string User,
    string Password);

/// <param name="DeclarationInSync">O spock.yaml já tem este banco como foi informado; se não, falta o plano que o grava.</param>
/// <param name="Warnings">O que foi salvo mas merece atenção, como o arquivo do SQLite que ainda não existe.</param>
public sealed record DatabaseSaved(DatabaseOverview Overview, bool DeclarationInSync, IReadOnlyList<string>? Warnings = null);

public sealed record DatabaseCheck(string Id, bool Reachable, string Message);

/// <param name="Password">A senha de leitura do cofre; nulo no SQLite. Não sai do motor.</param>
public sealed record DatabaseTarget(DatabaseConnection Connection, string? Password, string Root);

/// <summary>
/// O banco que a pessoa liga pela tela. O endereço, o banco e o usuário ficam na pasta de dados do Spock; a senha, no cofre do
/// sistema. Nada disso vai para o projeto, o Git ou um arquivo: o comando <c>spock db</c> os lê quando a IDE inicia o servidor.
/// A declaração do banco no spock.yaml (sem credencial) é do plano, que a pessoa aprova.
/// </summary>
public sealed class DatabaseConnectionService(
    WorkspaceAuthorizer workspace,
    IProjectFilesFactory files,
    IDatabaseConnectionStore store,
    ISecretVault vault,
    IClock clock,
    Func<string, int, CancellationToken, Task<bool>>? reachable = null,
    IProcessRunner? runner = null,
    IDatabaseSqlReader? sqlReader = null)
{
    private const int QueryTimeoutSeconds = 30;
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

    /// <summary>O que o spock.yaml deve declarar dos bancos configurados na tela: só o que é do projeto, sem endereço, usuário nem senha.</summary>
    public static IReadOnlyList<DatabaseDeclaration> PendingDeclarations(IReadOnlyList<DatabaseConnection> connections) =>
        [.. connections.Select(item => new DatabaseDeclaration { Id = item.Id, Engine = item.Engine, Ssl = item.Ssl, MaxRows = item.MaxRows, Path = item.Path })];

    public DatabaseOverview Overview(string projectId)
    {
        var root = RequireRoot(projectId);
        var stable = workspace.StableIdOf(projectId);
        var declared = Declared(root);
        var locals = stable is null ? [] : store.Read(stable);
        var projectFiles = files.Open(root);
        var views = new List<DatabaseView>();

        foreach (var database in declared)
        {
            var local = locals.FirstOrDefault(item => item.Id == database.Id);
            views.Add(View(projectFiles, stable, database.Id, database.Engine, database.Ssl, database.Path, database.MaxRows, declared: true, local));
        }
        foreach (var local in locals.Where(item => declared.All(database => database.Id != item.Id)))
            views.Add(View(projectFiles, stable, local.Id, local.Engine, local.Ssl, local.Path, local.MaxRows, declared: false, local));

        return new DatabaseOverview(projectId, stable, vault.Available, vault.Name, vault.UnavailableHint,
            [.. views.OrderBy(view => view.Id, StringComparer.Ordinal)]);
    }

    /// <summary>
    /// A leitura da tela: o mesmo resumo, mais o estado do Node quando há bancos declarados ou salvos (sem banco, o Node não faz falta e
    /// nenhum processo é iniciado) e o que o plano gravou para a IDE. Roda uma vez por leitura, nunca em laço.
    /// </summary>
    public async Task<DatabaseOverview> ReadAsync(string projectId, CancellationToken ct)
    {
        var overview = Overview(projectId);
        if (overview.Databases.Count == 0) return overview;
        var root = workspace.RequireRoot(projectId);
        var projectFiles = files.Open(root);
        return overview with
        {
            Node = runner is null ? null : await NodeRuntime.CheckAsync(runner, root, ct),
            Ide = DatabaseIdeStatusReader.Read(projectFiles, DeclaredConfig.TryRead(projectFiles).Config)
        };
    }

    public DatabaseSaved Save(string projectId, DatabaseInput input)
    {
        var root = RequireRoot(projectId);
        var network = DatabaseEngines.IsNetwork(input.Engine);
        var path = input.Path;
        if (!network && DatabaseEngines.IsKnown(input.Engine))
        {
            var (relative, pathProblem) = DatabaseConnectionRules.SqlitePath(input.Path ?? "", root);
            path = relative ?? throw DatabaseErrors.Invalid(pathProblem!);
        }

        var declaration = new DatabaseDeclaration { Id = input.Id, Engine = input.Engine, Ssl = input.Ssl, Path = path, MaxRows = input.MaxRows };
        // A mesma regra do spock.yaml: id, engine, caminho do SQLite e teto de linhas.
        if (DatabaseDeclaration.Validate([declaration], "O banco") is { } shape) throw DatabaseErrors.Invalid(shape);

        var warnings = new List<string>();
        if (!network)
        {
            var stable = workspace.StableIdOf(projectId) ?? throw DatabaseErrors.WithoutStableId();
            if (DatabaseConnectionRules.ValidateSqlite(input) is { } sqliteProblem) throw DatabaseErrors.Invalid(sqliteProblem);

            // Um banco que era de rede e virou arquivo: a senha antiga não tem mais para que ficar no cofre.
            if (store.Read(stable).Any(item => item.Id == input.Id && DatabaseEngines.IsNetwork(item.Engine)) && vault.Available)
                vault.Remove(DatabaseSecrets.KeyOf(stable, input.Id));
            store.Save(stable, new DatabaseConnection(input.Id, input.Engine, "", null, "", "", false, input.MaxRows, clock.UtcNow, path));
            if (!files.Open(root).FileExists(path!))
                warnings.Add($"O arquivo {path} ainda não existe na pasta do projeto. O banco foi salvo, mas o Spock o deixa de fora da IDE até o arquivo existir: o DBHub não inicia com um SQLite somente leitura que falta.");
        }
        else
        {
            var stable = workspace.StableIdOf(projectId) ?? throw DatabaseErrors.WithoutStableId();
            if (!vault.Available) throw DatabaseErrors.VaultUnavailable();
            if (DatabaseConnectionRules.Validate(declaration, input.Host, input.Port, input.Database, input.User, input.Password) is { } problem)
                throw DatabaseErrors.Invalid(problem);

            // A senha primeiro: se o cofre recusar, nada do resto fica salvo.
            vault.Store(DatabaseSecrets.KeyOf(stable, input.Id), input.Password);
            store.Save(stable, new DatabaseConnection(input.Id, input.Engine, input.Host.Trim(), input.Port, input.Database.Trim(), input.User.Trim(),
                input.Ssl, input.MaxRows, clock.UtcNow));
        }

        var overview = Overview(projectId);
        var inSync = Declared(root).Any(database => database.Id == input.Id && database.Engine == input.Engine && database.Ssl == input.Ssl
            && database.Path == path && database.MaxRows == input.MaxRows);
        return new DatabaseSaved(overview, inSync, warnings);
    }

    /// <summary>Tira só o que há nesta máquina (endereço, usuário e senha). A declaração no spock.yaml sai pelo plano.</summary>
    public DatabaseOverview Remove(string projectId, string id)
    {
        RequireRoot(projectId);
        var stable = workspace.StableIdOf(projectId) ?? throw DatabaseErrors.WithoutStableId();
        var local = store.Read(stable).FirstOrDefault(item => item.Id == id) ?? throw DatabaseErrors.NotFound();
        store.Remove(stable, id);
        if (DatabaseEngines.IsNetwork(local.Engine)) vault.Remove(DatabaseSecrets.KeyOf(stable, id));
        return Overview(projectId);
    }

    public Task<DatabaseQueryResult> QueryAsync(string projectId, string id, string sql, CancellationToken ct) =>
        RunAsync(projectId, id, _ => DatabaseSqlGuard.RequireReadOnly(sql), ct);

    /// <summary>O plano que o banco faria para a consulta, sem executá-la: passa pela mesma guarda de leitura.</summary>
    public Task<DatabaseQueryResult> ExplainAsync(string projectId, string id, string sql, CancellationToken ct) =>
        RunAsync(projectId, id, engine => DatabaseExplain.Wrap(engine, DatabaseSqlGuard.RequireReadOnly(sql)), ct);

    private async Task<DatabaseQueryResult> RunAsync(string projectId, string id, Func<string, string> prepare, CancellationToken ct)
    {
        if (sqlReader is null) throw DatabaseErrors.Invalid("Consultas pela tela não estão disponíveis nesta versão do motor.");
        var (connection, password, maxRows, root) = ResolveSqlTarget(projectId, id);
        var limit = Math.Clamp(maxRows ?? DatabaseDeclaration.DefaultMaxRows, 1, DatabaseDeclaration.MaxRowsCeiling);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(QueryTimeoutSeconds));
        try
        {
            return await sqlReader.QueryAsync(connection, password, root, prepare(connection.Engine), limit, timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw DatabaseErrors.Invalid("A consulta demorou demais. Reduza o escopo ou o teto de linhas.");
        }
    }

    public async Task<DatabaseSchemaResult> SchemaAsync(string projectId, string id, CancellationToken ct)
    {
        if (sqlReader is null) throw DatabaseErrors.Invalid("O diagrama do banco não está disponível nesta versão do motor.");
        var (connection, password, _, root) = ResolveSqlTarget(projectId, id);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(QueryTimeoutSeconds));
        try
        {
            return await sqlReader.SchemaAsync(connection, password, root, timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw DatabaseErrors.Invalid("A leitura do esquema demorou demais.");
        }
    }

    public async Task<DatabaseCheck> CheckAsync(string projectId, string id, CancellationToken ct)
    {
        var root = RequireRoot(projectId);
        var stable = workspace.StableIdOf(projectId) ?? throw DatabaseErrors.WithoutStableId();
        var local = store.Read(stable).FirstOrDefault(item => item.Id == id);
        var declared = Declared(root).FirstOrDefault(item => item.Id == id);
        if ((declared?.Engine ?? local?.Engine) == DatabaseEngines.Sqlite)
        {
            var path = declared?.Path ?? local?.Path ?? throw DatabaseErrors.NotFound();
            var exists = files.Open(root).FileExists(path);
            return new DatabaseCheck(id, exists, exists
                ? $"O arquivo {path} existe. O Spock não abriu o banco: só conferiu o arquivo."
                : $"O arquivo {path} não existe na pasta do projeto. Crie o banco ou corrija o caminho.");
        }
        if (local is null) throw DatabaseErrors.NotFound();
        var port = local.Port ?? DatabaseEngines.DefaultPort(local.Engine);
        var ok = await (reachable ?? TcpReachable)(local.Host, port, ct);
        return new DatabaseCheck(id, ok, ok
            ? $"O endereço {local.Host}:{port} respondeu. O Spock não abriu sessão no banco: a senha só é conferida quando a IDE conecta."
            : $"Nada respondeu em {local.Host}:{port}. Confira o endereço e a porta e se o banco está de pé.");
    }

    /// <summary>
    /// O que a avaliação do sistema precisa para ler o schema de um banco do projeto: a conexão, a senha de leitura do cofre e a
    /// pasta. A escrita de dados de teste não usa essa senha: tem credencial própria, só na memória.
    /// </summary>
    public DatabaseTarget ResolveTarget(string projectId, string id)
    {
        var (connection, password, _, root) = ResolveSqlTarget(projectId, id);
        return new DatabaseTarget(connection, password, root);
    }

    private (DatabaseConnection Connection, string? Password, int? MaxRows, string Root) ResolveSqlTarget(string projectId, string id)
    {
        var root = RequireRoot(projectId);
        var stable = workspace.StableIdOf(projectId) ?? throw DatabaseErrors.WithoutStableId();
        var declared = Declared(root).FirstOrDefault(item => item.Id == id);
        var local = store.Read(stable).FirstOrDefault(item => item.Id == id);
        if (declared is null && local is null) throw DatabaseErrors.NotFound();

        var engine = declared?.Engine ?? local!.Engine;
        var ssl = declared?.Ssl ?? local?.Ssl ?? false;
        var maxRows = declared?.MaxRows ?? local?.MaxRows;
        if (!DatabaseEngines.IsNetwork(engine))
        {
            var path = declared?.Path ?? local?.Path ?? throw DatabaseErrors.NotFound();
            if (!files.Open(root).FileExists(path)) throw DatabaseErrors.Invalid($"O arquivo {path} não existe na pasta do projeto.");
            var connection = local ?? new DatabaseConnection(id, engine, "", null, "", "", false, maxRows, clock.UtcNow, path);
            return (connection with { Ssl = ssl, MaxRows = maxRows, Path = path }, null, maxRows, root);
        }

        if (local is null) throw DatabaseErrors.Invalid("Configure o endereço e a senha deste banco antes de consultar.");
        if (!vault.TryRead(DatabaseSecrets.KeyOf(stable, id), out var password) || password.Length == 0)
            throw DatabaseErrors.Invalid("A senha deste banco não está no cofre. Salve a conexão de novo com a senha.");
        return (local with { Ssl = ssl, MaxRows = maxRows }, password, maxRows, root);
    }

    private DatabaseView View(IProjectFiles projectFiles, string? stable, string id, string engine, bool ssl, string? path, int? maxRows, bool declared,
        DatabaseConnection? local)
    {
        var network = DatabaseEngines.IsNetwork(engine);
        var stored = network && stable is not null && vault.Available && vault.TryRead(DatabaseSecrets.KeyOf(stable, id), out _);
        bool? fileExists = network || path is null ? null : projectFiles.FileExists(path);
        var configured = network ? local is not null && stored : declared && fileExists == true;
        // O SQLite não tem endereço nem usuário: o que ele guarda aqui é só o caminho, que já vai em Path.
        var shown = network && local is not null ? new DatabaseLocal(local.Host, local.Port, local.Database, local.User, local.SavedAt) : null;
        return new DatabaseView(id, engine, ssl, path, maxRows, declared, shown, stored, configured, local is not null, fileExists);
    }

    private IReadOnlyList<DatabaseDeclaration> Declared(string root) =>
        DeclaredConfig.TryRead(files.Open(root)).Config?.Databases ?? [];

    private string RequireRoot(string projectId) =>
        workspace.IsAuthorized(projectId) ? workspace.RequireRoot(projectId) : throw EngineErrors.ProjectNotAuthorized();

    private static async Task<bool> TcpReachable(string host, int port, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ProbeTimeout);
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, timeout.Token);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or IOException)
        {
            ct.ThrowIfCancellationRequested();
            return false;
        }
    }
}
