using System.Text;
using Mariliz.Application.Integrations;

namespace Mariliz.Infrastructure.Integrations;

// Não segue redirecionamento: a credencial só vai ao endereço que o provedor do Spock montou. Só POST, PATCH e PUT, só HTTPS, corpo de até 1 MiB.
public sealed class HttpsProviderWriteTransport : IProviderWriteTransport, IDisposable
{
    public const int MaxRequestBytes = 1024 * 1024;
    public const int MaxResponseBytes = 4 * 1024 * 1024;

    private static readonly HashSet<string> Methods = new(StringComparer.Ordinal) { "POST", "PATCH", "PUT" };

    private readonly HttpClient _http;

    public HttpsProviderWriteTransport(HttpMessageHandler? handler = null)
    {
        _http = handler is null
            ? new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = System.Net.DecompressionMethods.All })
            : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(30);
        _http.MaxResponseContentBufferSize = MaxResponseBytes;
    }

    public async Task<ConnectorResponse> SendAsync(ProviderWriteRequest request, CancellationToken ct)
    {
        if (!Methods.Contains(request.Method)) throw new ConnectorTransportException("Método não permitido.");
        if (!string.Equals(request.Url.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) throw new ConnectorTransportException("Só HTTPS é permitido.");
        if (Encoding.UTF8.GetByteCount(request.Body) > MaxRequestBytes) throw new ConnectorTransportException("Corpo grande demais.");

        using var message = new HttpRequestMessage(new HttpMethod(request.Method), request.Url)
        {
            Content = new StringContent(request.Body, Encoding.UTF8, "application/json")
        };
        foreach (var (name, value) in request.Headers) message.Headers.TryAddWithoutValidation(name, value);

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
            // A mensagem da exceção pode trazer o endereço: só o tipo segue adiante.
            throw new ConnectorTransportException(ex.GetType().Name);
        }
    }

    public void Dispose() => _http.Dispose();
}
