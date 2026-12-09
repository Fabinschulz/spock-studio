using System.Collections.Concurrent;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Integrations;

// O único que lê e grava a sessão de uma conexão por login. O token de renovação rotaciona, então duas renovações ao mesmo tempo
// invalidariam uma à outra: a renovação passa por uma trava por conexão, e quem espera reaproveita o resultado de quem renovou.
public sealed class OAuthTokenProvider(OAuthClient client, ISecretVault vault, IClock clock, Action<string>? onRenewed = null)
{
    /// <summary>Renova um pouco antes de vencer, para que uma chamada longa não comece com um acesso a segundos de acabar.</summary>
    public static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);

    // A sessão mais nova que este processo conhece. Se o cofre recusar a gravação depois de o servidor já ter trocado o token de
    // renovação, é daqui que a próxima chamada o lê, em vez de usar o antigo, que o servidor já descartou.
    private readonly ConcurrentDictionary<string, OAuthSession> _latest = new(StringComparer.Ordinal);

    public async Task<string> AccessTokenAsync(OAuthProfile profile, string connectionId, CancellationToken ct)
    {
        var session = Current(connectionId);
        if (IsFresh(session)) return session.AccessToken;

        var gate = _gates.GetOrAdd(connectionId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            session = Latest(connectionId);
            if (IsFresh(session)) return session.AccessToken;
            if (!session.CanRefresh) throw IntegrationErrors.ReauthRequired();

            // Sem o token de cancelamento do chamador: se o servidor já trocou o token de renovação, a resposta precisa ser gravada
            // mesmo que a sincronização que a pediu tenha sido interrompida. O transporte tem prazo próprio.
            var server = await client.DiscoverAsync(profile, CancellationToken.None);
            OAuthSession renewed;
            try
            {
                renewed = await client.RefreshAsync(profile, server, session, CancellationToken.None);
            }
            catch (EngineException ex) when (ex.Code == IntegrationErrors.ReauthRequiredCode)
            {
                // Sessão morta: guardada sem o token de renovação, as próximas chamadas falham na hora, sem bater no servidor. Se o
                // cofre recusar, a cópia em memória já vale até o processo acabar.
                try { Save(connectionId, session with { RefreshToken = "" }); }
                catch (Exception saveError) when (saveError is not OperationCanceledException) { }
                throw;
            }

            Save(connectionId, renewed);
            Notify(connectionId);
            return renewed.AccessToken;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Guarda a sessão de uma conexão nova (a que acabou de entrar).</summary>
    public void Begin(string connectionId, OAuthSession session) => Save(connectionId, session);

    /// <summary>Os escopos que o servidor concedeu, para mostrar no cartão da conexão.</summary>
    public IReadOnlyList<string> GrantedScopes(string connectionId) => Current(connectionId).Scopes;

    /// <summary>
    /// Sai da conta: revoga no servidor e apaga do cofre. A revogação é um esforço: se o servidor não responder, a sessão some do
    /// computador do mesmo jeito (e o servidor a deixa vencer por inatividade).
    /// </summary>
    /// <returns>Se o servidor confirmou a revogação.</returns>
    public async Task<bool> SignOutAsync(OAuthProfile profile, string connectionId, CancellationToken ct)
    {
        var revoked = false;
        var gate = _gates.GetOrAdd(connectionId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            if (TryCurrent(connectionId, out var session))
            {
                try
                {
                    revoked = await client.RevokeAsync(profile, await client.DiscoverAsync(profile, ct), session, ct);
                }
                catch (EngineException)
                {
                }
            }
            vault.Remove(connectionId);
            _latest.TryRemove(connectionId, out _);
        }
        finally
        {
            gate.Release();
        }
        return revoked;
    }

    // A trilha é cortesia: uma falha ao gravá-la não pode perder a sessão renovada.
    private void Notify(string connectionId)
    {
        try { onRenewed?.Invoke(connectionId); }
        catch (Exception ex) when (ex is not OperationCanceledException) { }
    }

    private bool IsFresh(OAuthSession session) => session.ExpiresAt - clock.UtcNow > RefreshMargin;

    // O motor e o servidor MCP de uma IDE são processos diferentes e dividem o mesmo cofre: se o outro renovou (e rotacionou o token de
    // renovação), a cópia em memória daqui é velha, e usá-la faria o servidor recusar o token antigo. Conferido só antes de renovar.
    private OAuthSession Latest(string connectionId)
    {
        var cached = Current(connectionId);
        if (vault.TryRead(connectionId, out var text) && OAuthSession.TryParse(text, out var stored) && stored.ExpiresAt > cached.ExpiresAt)
        {
            _latest[connectionId] = stored;
            return stored;
        }
        return cached;
    }

    private OAuthSession Current(string connectionId) =>
        TryCurrent(connectionId, out var session) ? session : throw IntegrationErrors.ConnectionDisconnected();

    private bool TryCurrent(string connectionId, out OAuthSession session)
    {
        if (_latest.TryGetValue(connectionId, out session!)) return true;
        if (vault.TryRead(connectionId, out var text) && OAuthSession.TryParse(text, out var parsed))
        {
            session = _latest.GetOrAdd(connectionId, parsed);
            return true;
        }
        session = null!;
        return false;
    }

    private void Save(string connectionId, OAuthSession session)
    {
        _latest[connectionId] = session;
        vault.Store(connectionId, session.Serialize());
    }
}
