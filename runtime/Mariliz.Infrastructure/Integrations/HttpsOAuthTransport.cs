using System.Text;
using Mariliz.Application.Integrations;

namespace Mariliz.Infrastructure.Integrations;

// Como HttpsConnectorTransport (só HTTPS, sem seguir redirecionamento), mas com POST: a quem chama cabe só montar o corpo JSON.
// Quem decide para onde ir é o OAuthClient, com a lista fechada de hosts do perfil.
public sealed class HttpsOAuthTransport : IOAuthTransport, IDisposable
{
    // Como no transporte dos conectores: uma página de issues com histórico passa de 1 MB.
    public const int MaxBodyBytes = 16 * 1024 * 1024;

    private static readonly HashSet<string> AllowedHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization", "MCP-Protocol-Version", "Mcp-Session-Id"
    };

    private readonly HttpClient _http;

    public HttpsOAuthTransport(HttpMessageHandler? handler = null)
    {
        _http = handler is null
            ? new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = System.Net.DecompressionMethods.All })
            : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(30);
        _http.MaxResponseContentBufferSize = MaxBodyBytes;
    }

    public async Task<ConnectorResponse> SendAsync(OAuthRequest request, CancellationToken ct)
    {
        if (!string.Equals(request.Url.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            throw new ConnectorTransportException("Só HTTPS é permitido.");

        var method = request.Method switch
        {
            "GET" => HttpMethod.Get,
            "POST" => HttpMethod.Post,
            _ => throw new ConnectorTransportException("Método não permitido.")
        };
        using var message = new HttpRequestMessage(method, request.Url);
        // O servidor MCP responde em JSON ou em fluxo de eventos de uma resposta só; os dois são lidos pelo cliente.
        message.Headers.TryAddWithoutValidation("Accept", request.Headers is null ? "application/json" : "application/json, text/event-stream");
        foreach (var (name, value) in request.Headers ?? new Dictionary<string, string>())
        {
            if (!AllowedHeaders.Contains(name)) throw new ConnectorTransportException("Cabeçalho não permitido.");
            message.Headers.TryAddWithoutValidation(name, value);
        }
        if (request.JsonBody is not null) message.Content = new StringContent(request.JsonBody, Encoding.UTF8, "application/json");

        try
        {
            using var response = await _http.SendAsync(message, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in response.Headers.Concat(response.Content.Headers))
                headers[header.Key.ToLowerInvariant()] = string.Join(", ", header.Value);
            return new ConnectorResponse((int)response.StatusCode, headers, body);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            // A mensagem da exceção pode trazer o endereço; só o tipo segue adiante.
            throw new ConnectorTransportException(ex.GetType().Name);
        }
    }

    public void Dispose() => _http.Dispose();
}
