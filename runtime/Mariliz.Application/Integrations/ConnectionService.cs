using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Audit;

namespace Mariliz.Application.Integrations;

// Uma conexão só é gravada depois que o provedor aceita a credencial, e a credencial só existe no cofre.
public sealed class ConnectionService(
    IIntegrationStore store, ISecretVault vault, ConnectorRegistry connectors, IClock clock, IAuditLog audit,
    ICliCredentialReader? cli = null, OAuthTokenProvider? oauth = null)
{
    public const int MaxConnections = 32;
    public const int MaxNameLength = 60;

    private readonly object _gate = new();

    public IReadOnlyList<IntegrationConnection> List() => store.Connections();

    // Enquanto for maior que zero, a conexão não pode ser removida.
    public int ProjectsUsing(string connectionId) => store.Integrations().Count(i => i.ConnectionId == connectionId);

    public IntegrationConnection Require(string connectionId) =>
        store.Connections().FirstOrDefault(c => c.Id == connectionId) ?? throw IntegrationErrors.ConnectionNotFound();

    public async Task<IntegrationConnection> CreateAsync(
        string provider, string name, IReadOnlyDictionary<string, string> settings, string secret, CancellationToken ct)
    {
        if (!vault.Available) throw IntegrationErrors.VaultUnavailable();
        var connector = connectors.Require(provider);
        var cleanName = CleanName(name);
        var normalized = connector.NormalizeSettings(settings);
        var cleanSecret = CleanSecret(secret);
        if (store.Connections().Count >= MaxConnections)
            throw IntegrationErrors.LimitReached("O limite de conexões foi atingido. Remova uma conexão que não é mais usada.");

        var probe = await connector.ProbeAsync(new ConnectorAccess(normalized, cleanSecret), ct);
        var now = clock.UtcNow;
        var connection = new IntegrationConnection(
            NewConnectionId(), provider, cleanName, probe.Account, ConnectionStatus.Connected, probe.Scopes,
            normalized, now, now, LastSyncAt: null, LastError: null, connector.Descriptor.Version);

        lock (_gate)
        {
            vault.Store(connection.Id, cleanSecret);
            store.SaveConnection(connection);
        }
        Audit(AuditActions.ConnectionCreated, connection);
        return connection;
    }

    // A credencial é o login que a ferramenta de linha de comando já guarda: lida agora para conferir com o provedor e depois a
    // cada uso. Nada vai ao cofre, e por isso o cofre indisponível não impede esta conexão.
    public async Task<IntegrationConnection> CreateFromCliAsync(string provider, string name, CancellationToken ct)
    {
        var connector = connectors.Require(provider);
        if (connector.Descriptor.Cli is null) throw IntegrationErrors.CliUnsupported();
        var cleanName = CleanName(name);
        if (store.Connections().Count >= MaxConnections)
            throw IntegrationErrors.LimitReached("O limite de conexões foi atingido. Remova uma conexão que não é mais usada.");

        var normalized = connector.NormalizeSettings(new Dictionary<string, string>());
        var probe = await connector.ProbeAsync(new ConnectorAccess(normalized, await ReadCliAsync(provider, ct)), ct);
        var now = clock.UtcNow;
        var connection = new IntegrationConnection(
            NewConnectionId(), provider, cleanName, probe.Account, ConnectionStatus.Connected, probe.Scopes,
            normalized, now, now, LastSyncAt: null, LastError: null, connector.Descriptor.Version, CredentialSources.Cli);

        lock (_gate) store.SaveConnection(connection);
        Audit(AuditActions.ConnectionCreated, connection);
        return connection;
    }

    private Task<string> ReadCliAsync(string provider, CancellationToken ct) =>
        cli is { } reader && reader.Supports(provider) ? reader.ReadAsync(provider, ct) : throw IntegrationErrors.CliUnsupported();

    internal void EnsureRoom()
    {
        if (store.Connections().Count >= MaxConnections)
            throw IntegrationErrors.LimitReached("O limite de conexões foi atingido. Remova uma conexão que não é mais usada.");
    }

    internal static string CleanConnectionName(string name) => CleanName(name);

    // A sessão já está no cofre (OAuthTokenProvider.Begin): aqui só nasce o registro, com os escopos que o servidor concedeu.
    internal IntegrationConnection AddOAuth(string id, string provider, string name, IReadOnlyDictionary<string, string> settings, ConnectionProbe probe)
    {
        var now = clock.UtcNow;
        var connection = new IntegrationConnection(
            id, provider, name, probe.Account, ConnectionStatus.Connected, GrantedScopes(id, probe),
            settings, now, now, LastSyncAt: null, LastError: null, connectors.Require(provider).Descriptor.Version, CredentialSources.OAuth);
        lock (_gate) store.SaveConnection(connection);
        Audit(AuditActions.ConnectionCreated, connection);
        return connection;
    }

    // Entrar de novo: o registro, os vínculos dos projetos e o histórico sincronizado ficam; só a autorização é outra.
    internal IntegrationConnection ReconnectOAuth(string id, ConnectionProbe probe)
    {
        var updated = Update(id, c => c with
        {
            Status = ConnectionStatus.Connected, Account = probe.Account, Scopes = GrantedScopes(id, probe), CheckedAt = clock.UtcNow, LastError = null
        });
        Audit(AuditActions.ConnectionCredentialUpdated, updated);
        return updated;
    }

    private IReadOnlyList<string> GrantedScopes(string id, ConnectionProbe probe) => oauth?.GrantedScopes(id) ?? probe.Scopes;

    // Nunca um dos identificadores reservados para segredos do próprio aplicativo.
    internal static string NewConnectionId()
    {
        string id;
        do id = "conn-" + Guid.NewGuid().ToString("N")[..12];
        while (ReservedSecretIds.IsReserved(id));
        return id;
    }

    // Uma recusa não é exceção: fica registrada na conexão, que é o que a pessoa consulta.
    public async Task<IntegrationConnection> TestAsync(string connectionId, CancellationToken ct)
    {
        var connection = Require(connectionId);
        try
        {
            var access = await AccessForAsync(connection, ct);
            var probe = await connectors.Require(connection.Provider).ProbeAsync(access, ct);
            var scopes = connection.CredentialSource == CredentialSources.OAuth ? GrantedScopes(connectionId, probe) : probe.Scopes;
            return Update(connectionId, c => c with
            {
                Status = ConnectionStatus.Connected, Account = probe.Account, Scopes = scopes, CheckedAt = clock.UtcNow, LastError = null
            });
        }
        catch (EngineException ex) when (ex.Code.StartsWith(IntegrationErrors.Prefix, StringComparison.Ordinal))
        {
            return Update(connectionId, c => c with
            {
                Status = ConnectionStatus.Error, CheckedAt = clock.UtcNow, LastError = new IntegrationError(ex.Code, ex.Message, clock.UtcNow)
            });
        }
    }

    // A nova credencial é conferida antes: se o provedor a recusar, a antiga continua valendo. Numa conexão que usa o login de uma
    // ferramenta não há o que trocar: o login é lido de novo, o que também reconecta uma conexão desconectada.
    public async Task<IntegrationConnection> RotateAsync(string connectionId, string secret, CancellationToken ct)
    {
        var connection = Require(connectionId);
        if (connection.CredentialSource == CredentialSources.Cli) return await ReconnectCliAsync(connection, ct);
        if (connection.CredentialSource == CredentialSources.OAuth) throw IntegrationErrors.OAuthNoSecret();

        if (!vault.Available) throw IntegrationErrors.VaultUnavailable();
        var cleanSecret = CleanSecret(secret);
        var probe = await connectors.Require(connection.Provider).ProbeAsync(new ConnectorAccess(connection.Settings, cleanSecret), ct);

        IntegrationConnection updated;
        lock (_gate)
        {
            vault.Store(connectionId, cleanSecret);
            updated = Update(connectionId, c => c with
            {
                Status = ConnectionStatus.Connected, Account = probe.Account, Scopes = probe.Scopes, CheckedAt = clock.UtcNow, LastError = null
            });
        }
        Audit(AuditActions.ConnectionCredentialUpdated, updated);
        return updated;
    }

    private async Task<IntegrationConnection> ReconnectCliAsync(IntegrationConnection connection, CancellationToken ct)
    {
        var probe = await connectors.Require(connection.Provider)
            .ProbeAsync(new ConnectorAccess(connection.Settings, await ReadCliAsync(connection.Provider, ct)), ct);
        var updated = Update(connection.Id, c => c with
        {
            Status = ConnectionStatus.Connected, Account = probe.Account, Scopes = probe.Scopes, CheckedAt = clock.UtcNow, LastError = null
        });
        Audit(AuditActions.ConnectionCredentialUpdated, updated);
        return updated;
    }

    // Mantém o registro: o que já foi sincronizado continua disponível, com a data da leitura. No login com a conta, a autorização
    // também é revogada no provedor (o que o Spock consegue: se ele não responder, a sessão some deste computador do mesmo jeito).
    public async Task<IntegrationConnection> DisconnectAsync(string connectionId, CancellationToken ct)
    {
        var connection = Require(connectionId);
        var revoked = await SignOutAsync(connection, ct);
        IntegrationConnection updated;
        lock (_gate)
        {
            if (connection.CredentialSource == CredentialSources.Token) vault.Remove(connectionId);
            updated = Update(connectionId, c => c with { Status = ConnectionStatus.Disconnected, Scopes = [], LastError = null });
        }
        Audit(AuditActions.ConnectionDisconnected, updated, revoked);
        return updated;
    }

    public async Task RemoveAsync(string connectionId, CancellationToken ct)
    {
        var connection = Require(connectionId);
        if (store.Integrations().Any(i => i.ConnectionId == connectionId)) throw IntegrationErrors.ConnectionInUse();
        await SignOutAsync(connection, ct);
        Remove(connectionId);
    }

    // Só o login com a conta tem o que revogar. Devolve se o provedor confirmou.
    private async Task<bool?> SignOutAsync(IntegrationConnection connection, CancellationToken ct)
    {
        if (connection.CredentialSource != CredentialSources.OAuth || oauth is null) return null;
        if (connectors.Require(connection.Provider) is not IOAuthConnector connector) return null;
        return await oauth.SignOutAsync(connector.OAuthProfile, connection.Id, ct);
    }

    // Remove só o registro e o que há no cofre; a revogação no provedor é de RemoveAsync.
    public void Remove(string connectionId)
    {
        IntegrationConnection connection;
        lock (_gate)
        {
            connection = Require(connectionId);
            if (store.Integrations().Any(i => i.ConnectionId == connectionId)) throw IntegrationErrors.ConnectionInUse();
            if (CredentialSources.UsesVault(connection.CredentialSource)) vault.Remove(connectionId);
            store.RemoveConnection(connectionId);
        }
        Audit(AuditActions.ConnectionRemoved, connection);
    }

    // A credencial sai do cofre, ou do login da ferramenta, só aqui.
    internal async Task<ConnectorAccess> AccessForAsync(IntegrationConnection connection, CancellationToken ct)
    {
        if (connection.Status == ConnectionStatus.Disconnected) throw IntegrationErrors.ConnectionDisconnected();
        if (connection.CredentialSource == CredentialSources.Cli)
            return new ConnectorAccess(connection.Settings, await ReadCliAsync(connection.Provider, ct));
        if (connection.CredentialSource == CredentialSources.OAuth)
        {
            if (oauth is null || connectors.Require(connection.Provider) is not IOAuthConnector connector)
                throw IntegrationErrors.ConnectionDisconnected();
            // O Bearer vai no lugar do segredo: o conector o usa só na chamada.
            return new ConnectorAccess(connection.Settings, await oauth.AccessTokenAsync(connector.OAuthProfile, connection.Id, ct));
        }
        if (!vault.TryRead(connection.Id, out var secret)) throw IntegrationErrors.ConnectionDisconnected();
        return new ConnectorAccess(connection.Settings, secret);
    }

    // Credencial recusada muda o status; outras falhas só ficam anotadas.
    internal void RecordSync(string connectionId, DateTimeOffset at, IntegrationError? error)
    {
        var existing = store.Connections().FirstOrDefault(c => c.Id == connectionId);
        if (existing is null) return;
        var lost = error?.Code == IntegrationErrors.ReauthRequiredCode && existing.Status != ConnectionStatus.Error;
        Update(connectionId, c => error is null
            ? c with { LastSyncAt = at, LastError = null, Status = c.Status == ConnectionStatus.Error ? ConnectionStatus.Connected : c.Status }
            : c with
            {
                LastError = error,
                Status = error.Code is IntegrationErrors.AuthFailedCode or IntegrationErrors.CliNotSignedInCode or IntegrationErrors.ReauthRequiredCode
                    ? ConnectionStatus.Error
                    : c.Status
            });
        if (lost) Audit(AuditActions.ConnectionAuthLost, existing);
    }

    /// <summary>A sessão foi renovada em silêncio (cada oito horas, mais ou menos): fica na trilha, sem o token.</summary>
    public void RecordRenewal(string connectionId)
    {
        var connection = store.Connections().FirstOrDefault(c => c.Id == connectionId);
        if (connection is not null) Audit(AuditActions.ConnectionOAuthRenewed, connection);
    }

    private IntegrationConnection Update(string connectionId, Func<IntegrationConnection, IntegrationConnection> change)
    {
        lock (_gate)
        {
            var updated = change(Require(connectionId));
            store.SaveConnection(updated);
            return updated;
        }
    }

    // `revoked` só existe no login com a conta: se o provedor confirmou a revogação ao desconectar.
    private void Audit(string action, IntegrationConnection connection, bool? revoked = null)
    {
        var entry = new JsonObject
        {
            ["connectionId"] = connection.Id, ["provider"] = connection.Provider, ["name"] = connection.Name,
            ["credentialSource"] = connection.CredentialSource
        };
        if (revoked is { } confirmed) entry["revoked"] = confirmed;
        audit.Record(action, entry);
    }

    private static string CleanName(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length is 0 or > MaxNameLength || trimmed.Any(char.IsControl))
            throw IntegrationErrors.SettingsInvalid($"Dê um nome de até {MaxNameLength} caracteres à conexão.");
        return trimmed;
    }

    private static string CleanSecret(string secret)
    {
        var trimmed = secret.Trim();
        if (trimmed.Length is < 8 or > 512 || trimmed.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw IntegrationErrors.SecretRejected();
        return trimmed;
    }
}
