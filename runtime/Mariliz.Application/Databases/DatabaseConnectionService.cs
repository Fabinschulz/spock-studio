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
/// <param name="Configured">Tem tudo o que precisa para a IDE conectar nesta máquina.</param>
public sealed record DatabaseView(string Id, string Engine, bool Ssl, string? Path, int? MaxRows, bool Declared, DatabaseLocal? Local, bool PasswordStored,
    bool Configured);

public sealed record DatabaseLocal(string Host, int? Port, string Database, string User, DateTimeOffset SavedAt);

public sealed record DatabaseOverview(string ProjectId, string? StableId, bool VaultAvailable, string VaultName, string? VaultHint,
    IReadOnlyList<DatabaseView> Databases);

/// <param name="Password">Entra aqui e nunca volta: não vai para o registro, o protocolo, o diário nem a auditoria.</param>
public sealed record DatabaseInput(string Id, string Engine, bool Ssl, string? Path, int? MaxRows, string Host, int? Port, string Database, string User,
    string Password);

/// <param name="DeclarationInSync">O spock.yaml já tem este banco como foi informado; se não, falta o plano que o grava.</param>
public sealed record DatabaseSaved(DatabaseOverview Overview, bool DeclarationInSync);

public sealed record DatabaseCheck(string Id, bool Reachable, string Message);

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
    Func<string, int, CancellationToken, Task<bool>>? reachable = null)
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

    /// <summary>O que o spock.yaml deve declarar dos bancos configurados na tela: só o que é do projeto, sem endereço, usuário nem senha.</summary>
    public static IReadOnlyList<DatabaseDeclaration> PendingDeclarations(IReadOnlyList<DatabaseConnection> connections) =>
        [.. connections.Where(item => DatabaseEngines.IsNetwork(item.Engine))
            .Select(item => new DatabaseDeclaration { Id = item.Id, Engine = item.Engine, Ssl = item.Ssl, MaxRows = item.MaxRows })];

    public DatabaseOverview Overview(string projectId)
    {
        var root = RequireRoot(projectId);
        var stable = workspace.StableIdOf(projectId);
        var declared = Declared(root);
        var locals = stable is null ? [] : store.Read(stable);
        var views = new List<DatabaseView>();

        foreach (var database in declared)
        {
            var local = locals.FirstOrDefault(item => item.Id == database.Id);
            views.Add(View(stable, database.Id, database.Engine, database.Ssl, database.Path, database.MaxRows, declared: true, local));
        }
        foreach (var local in locals.Where(item => declared.All(database => database.Id != item.Id)))
            views.Add(View(stable, local.Id, local.Engine, local.Ssl, null, local.MaxRows, declared: false, local));

        return new DatabaseOverview(projectId, stable, vault.Available, vault.Name, vault.UnavailableHint,
            [.. views.OrderBy(view => view.Id, StringComparer.Ordinal)]);
    }

    public DatabaseSaved Save(string projectId, DatabaseInput input)
    {
        var root = RequireRoot(projectId);
        var declaration = new DatabaseDeclaration { Id = input.Id, Engine = input.Engine, Ssl = input.Ssl, Path = input.Path, MaxRows = input.MaxRows };
        // A mesma regra do spock.yaml: id, engine, caminho do SQLite e teto de linhas.
        if (DatabaseDeclaration.Validate([declaration], "O banco") is { } shape) throw DatabaseErrors.Invalid(shape);

        if (DatabaseEngines.IsNetwork(input.Engine))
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
            && database.Path == input.Path && database.MaxRows == input.MaxRows);
        return new DatabaseSaved(overview, inSync);
    }

    /// <summary>Tira só o que há nesta máquina (endereço, usuário e senha). A declaração no spock.yaml sai pelo plano.</summary>
    public DatabaseOverview Remove(string projectId, string id)
    {
        RequireRoot(projectId);
        var stable = workspace.StableIdOf(projectId) ?? throw DatabaseErrors.WithoutStableId();
        if (store.Read(stable).All(item => item.Id != id)) throw DatabaseErrors.NotFound();
        store.Remove(stable, id);
        vault.Remove(DatabaseSecrets.KeyOf(stable, id));
        return Overview(projectId);
    }

    /// <summary>Só confere se o endereço responde. Não abre sessão no banco, então não diz se a senha está certa.</summary>
    public async Task<DatabaseCheck> CheckAsync(string projectId, string id, CancellationToken ct)
    {
        RequireRoot(projectId);
        var stable = workspace.StableIdOf(projectId) ?? throw DatabaseErrors.WithoutStableId();
        var local = store.Read(stable).FirstOrDefault(item => item.Id == id) ?? throw DatabaseErrors.NotFound();
        var port = local.Port ?? DatabaseEngines.DefaultPort(local.Engine);
        var ok = await (reachable ?? TcpReachable)(local.Host, port, ct);
        return new DatabaseCheck(id, ok, ok
            ? $"O endereço {local.Host}:{port} respondeu. O Spock não abriu sessão no banco: a senha só é conferida quando a IDE conecta."
            : $"Nada respondeu em {local.Host}:{port}. Confira o endereço e a porta e se o banco está de pé.");
    }

    private DatabaseView View(string? stable, string id, string engine, bool ssl, string? path, int? maxRows, bool declared, DatabaseConnection? local)
    {
        var stored = DatabaseEngines.IsNetwork(engine) && stable is not null && vault.Available && vault.TryRead(DatabaseSecrets.KeyOf(stable, id), out _);
        var configured = DatabaseEngines.IsNetwork(engine) ? local is not null && stored : declared;
        return new DatabaseView(id, engine, ssl, path, maxRows, declared,
            local is null ? null : new DatabaseLocal(local.Host, local.Port, local.Database, local.User, local.SavedAt), stored, configured);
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
