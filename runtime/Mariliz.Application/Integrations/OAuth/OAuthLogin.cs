using System.Security.Cryptography;
using System.Text;

namespace Mariliz.Application.Integrations;

// O login pelo navegador, em dois tempos: Begin devolve o endereço que a pessoa abre; Complete espera o retorno e troca o código.
// Não cria conexão nem grava nada: devolve a sessão a quem chamou.
public sealed class OAuthLogin(OAuthClient client, IOAuthCallbackHost callbackHost)
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    public async Task<PendingOAuthLogin> BeginAsync(OAuthProfile profile, CancellationToken ct)
    {
        var server = await client.DiscoverAsync(profile, ct);
        var listener = callbackHost.Open();
        try
        {
            var clientId = await client.RegisterAsync(profile, server, listener.RedirectUri, ct);
            var authorization = client.BuildAuthorization(profile, server, clientId, listener.RedirectUri);
            return new PendingOAuthLogin(client, profile, server, listener, clientId, authorization);
        }
        catch
        {
            listener.Dispose();
            throw;
        }
    }
}

public sealed class PendingOAuthLogin(
    OAuthClient client, OAuthProfile profile, OAuthServer server, IOAuthCallbackListener listener, string clientId, OAuthAuthorization authorization)
    : IDisposable
{
    public Uri AuthorizationUrl => authorization.Url;

    /// <summary>Libera a porta ao terminar, com sucesso ou não, e também quando a pessoa cancela.</summary>
    public async Task<OAuthSession> CompleteAsync(TimeSpan timeout, CancellationToken ct)
    {
        try
        {
            var query = await listener.WaitAsync(authorization.State, timeout, ct);
            if (query.ContainsKey("error")) throw IntegrationErrors.OAuthDenied();
            if (!query.TryGetValue("state", out var state) || !SameText(state, authorization.State)) throw IntegrationErrors.OAuthDenied();
            if (!query.TryGetValue("code", out var code) || code.Length is 0 or > 2048) throw IntegrationErrors.OAuthDenied();

            return await client.ExchangeAsync(profile, server, clientId, code, authorization.CodeVerifier, listener.RedirectUri, ct);
        }
        finally
        {
            Dispose();
        }
    }

    public void Dispose() => listener.Dispose();

    private static bool SameText(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
}
