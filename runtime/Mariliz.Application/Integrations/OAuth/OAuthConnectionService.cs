using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Integrations;

/// <param name="LoginId">Identifica este login no evento de término e no cancelamento.</param>
/// <param name="AuthorizationUrl">O endereço que a pessoa abre no navegador do sistema.</param>
/// <param name="ExpiresAt">Depois disto o motor desiste de esperar o retorno do navegador.</param>
public sealed record OAuthLoginStart(string LoginId, string AuthorizationUrl, DateTimeOffset ExpiresAt);

// O login com a conta do provedor, de ponta a ponta: abre a espera pelo navegador, e quando o retorno chega cria a conexão (ou
// refaz a autorização de uma que já existe). O término é um evento, porque a pessoa leva minutos no navegador. Só um login fica
// pendente por vez: começar outro cancela o anterior, e a porta local de retorno nunca fica aberta além do prazo.
public sealed class OAuthConnectionService(
    ConnectionService connections, ConnectorRegistry connectors, OAuthLogin login, OAuthTokenProvider tokens, ISecretVault vault, IClock clock,
    Action<string, int, string, JsonObject, DateTimeOffset>? emit = null, TimeSpan? timeout = null)
{
    public const string CompletedEvent = "connection.oauth.completed";
    public const string Connected = "connected";
    public const string Cancelled = "cancelled";
    public const string Failed = "failed";

    private readonly TimeSpan _timeout = timeout ?? OAuthLogin.DefaultTimeout;
    private readonly object _gate = new();
    private Pending? _current;

    /// <param name="connectionId">Vazio cria uma conexão. Com uma conexão existente, refaz só a autorização: vínculos e histórico ficam.</param>
    public async Task<OAuthLoginStart> BeginAsync(
        string provider, string name, IReadOnlyDictionary<string, string> settings, string? connectionId, CancellationToken ct)
    {
        if (!vault.Available) throw IntegrationErrors.VaultUnavailable();
        if (connectors.Require(provider) is not IOAuthConnector { Descriptor.OAuth: not null } connector) throw IntegrationErrors.OAuthUnsupported();

        var target = Target.For(connections, connector, name, settings, connectionId);
        var pending = await login.BeginAsync(connector.OAuthProfile, ct);

        var entry = new Pending("login-" + Guid.NewGuid().ToString("N")[..12], new CancellationTokenSource());
        Pending? previous;
        lock (_gate)
        {
            previous = _current;
            _current = entry;
        }
        previous?.Cancel();

        _ = Task.Run(() => RunAsync(entry, pending, connector, target));
        return new OAuthLoginStart(entry.Id, pending.AuthorizationUrl.AbsoluteUri, clock.UtcNow + _timeout);
    }

    /// <returns>Se havia um login pendente com este identificador. Um login que já terminou não é erro: o cancelamento chegou tarde.</returns>
    public bool Cancel(string loginId)
    {
        Pending? entry;
        lock (_gate) entry = _current is { } current && current.Id == loginId ? current : null;
        entry?.Cancel();
        return entry is not null;
    }

    private async Task RunAsync(Pending entry, PendingOAuthLogin pending, IOAuthConnector connector, Target target)
    {
        string status;
        string? connectionId = null;
        EngineException? failure = null;
        try
        {
            var session = await pending.CompleteAsync(_timeout, entry.Token);
            connectionId = (await FinishAsync(connector, target, session)).Id;
            status = Connected;
        }
        catch (OperationCanceledException)
        {
            status = Cancelled;
        }
        catch (EngineException ex)
        {
            status = Failed;
            failure = ex;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            status = Failed;
            failure = IntegrationErrors.Unavailable();
        }
        finally
        {
            pending.Dispose();
            lock (_gate)
            {
                if (ReferenceEquals(_current, entry)) _current = null;
            }
            entry.Dispose();
        }
        Publish(entry.Id, status, connectionId, failure);
    }

    // Daqui em diante não se cancela: com a autorização já concedida no provedor, parar no meio deixaria uma sessão sem dono.
    private async Task<IntegrationConnection> FinishAsync(IOAuthConnector connector, Target target, OAuthSession session)
    {
        var profile = connector.OAuthProfile;
        var id = target.Existing?.Id ?? ConnectionService.NewConnectionId();
        // Entrar de novo: a autorização antiga sai do provedor antes de a nova ocupar o lugar dela no cofre.
        if (target.Existing is not null) await tokens.SignOutAsync(profile, id, CancellationToken.None);

        tokens.Begin(id, session);
        try
        {
            var probe = await connector.ProbeAsync(new ConnectorAccess(target.Settings, session.AccessToken), CancellationToken.None);
            return target.Existing is null
                ? connections.AddOAuth(id, connector.Descriptor.Provider, target.Name, target.Settings, probe)
                : connections.ReconnectOAuth(id, probe);
        }
        catch
        {
            // O provedor aceitou o login mas a conferência falhou: a autorização não fica pela metade, no cofre nem no servidor.
            await tokens.SignOutAsync(profile, id, CancellationToken.None);
            throw;
        }
    }

    // Só estado e código: nenhum endereço, código de autorização ou token passa por aqui.
    private void Publish(string loginId, string status, string? connectionId, EngineException? failure)
    {
        if (emit is null) return;
        try
        {
            emit(loginId, 1, CompletedEvent, new JsonObject
            {
                ["loginId"] = loginId,
                ["status"] = status,
                ["connectionId"] = connectionId,
                ["error"] = failure?.Code,
                ["message"] = failure?.Message
            }, clock.UtcNow);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // A conexão já foi gravada; o aviso é só cortesia, e a tela confere a lista ao voltar.
        }
    }

    private sealed record Target(string Name, IReadOnlyDictionary<string, string> Settings, IntegrationConnection? Existing)
    {
        public static Target For(
            ConnectionService connections, IOAuthConnector connector, string name, IReadOnlyDictionary<string, string> settings, string? connectionId)
        {
            if (string.IsNullOrEmpty(connectionId))
            {
                connections.EnsureRoom();
                return new Target(ConnectionService.CleanConnectionName(name), connector.NormalizeOAuthSettings(settings), null);
            }

            var existing = connections.Require(connectionId);
            if (existing.Provider != connector.Descriptor.Provider || existing.CredentialSource != CredentialSources.OAuth)
                throw IntegrationErrors.OAuthUnsupported();
            return new Target(existing.Name, existing.Settings, existing);
        }
    }

    private sealed class Pending(string id, CancellationTokenSource source) : IDisposable
    {
        public string Id { get; } = id;
        public CancellationToken Token => source.Token;

        public void Cancel()
        {
            try { source.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        public void Dispose() => source.Dispose();
    }
}
