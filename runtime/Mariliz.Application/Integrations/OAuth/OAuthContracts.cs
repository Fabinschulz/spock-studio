namespace Mariliz.Application.Integrations;

/// <param name="Method">GET ou POST.</param>
/// <param name="JsonBody">Corpo JSON; nulo em GET.</param>
/// <param name="Headers">Só os cabeçalhos que o transporte aceita (a credencial do servidor MCP e os do protocolo); outro nome é recusado.</param>
public sealed record OAuthRequest(string Method, Uri Url, string? JsonBody = null, IReadOnlyDictionary<string, string>? Headers = null);

// Separada de IConnectorTransport de propósito: aquela só lê dados dos provedores (um teste garante que só tem GET); esta fala com o
// servidor de autorização e precisa de POST.
public interface IOAuthTransport
{
    Task<ConnectorResponse> SendAsync(OAuthRequest request, CancellationToken ct);
}

/// <param name="RevocationEndpoint">Nulo quando o servidor não oferece revogação.</param>
public sealed record OAuthServer(Uri AuthorizationEndpoint, Uri TokenEndpoint, Uri RegistrationEndpoint, Uri? RevocationEndpoint);

/// <param name="Url">O endereço que a pessoa abre no navegador.</param>
/// <param name="CodeVerifier">Fica no motor até a troca do código.</param>
public sealed record OAuthAuthorization(Uri Url, string State, string CodeVerifier);

// O retorno do navegador chega a uma porta só deste computador.
public interface IOAuthCallbackListener : IDisposable
{
    /// <summary>O endereço de retorno registrado no servidor de autorização.</summary>
    Uri RedirectUri { get; }

    /// <summary>
    /// Espera o retorno com o <paramref name="expectedState"/>. Pedidos com outro state, outro caminho ou outro método são
    /// recusados e a espera continua: outro programa do computador não consegue cancelar o login só batendo na porta.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> WaitAsync(string expectedState, TimeSpan timeout, CancellationToken ct);
}

public interface IOAuthCallbackHost
{
    IOAuthCallbackListener Open();
}
