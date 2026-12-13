using System.Net.Http.Headers;
using System.Text;
using Mariliz.Application.Integrations;

namespace Mariliz.Infrastructure.Integrations;

// A escrita no provedor. Só HTTPS, não segue redirecionamento (a credencial só vai ao endereço que o conector montou) e não repete:
// uma escrita cortada pela rede pode ter sido gravada.
public sealed class HttpsConnectorWriteTransport : IConnectorWriteTransport, IDisposable
{
    public const int MaxBodyBytes = 1024 * 1024;

    private readonly HttpClient _http;

    public HttpsConnectorWriteTransport(HttpMessageHandler? handler = null)
    {
        _http = handler is null
            ? new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = System.Net.DecompressionMethods.All })
            : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(60);
        _http.MaxResponseContentBufferSize = MaxBodyBytes;
    }

    public async Task<ConnectorResponse> SendAsync(ConnectorWriteRequest request, CancellationToken ct)
    {
        if (!string.Equals(request.Url.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            throw new ConnectorTransportException("Só HTTPS é permitido.");
        if (!string.Equals(request.Method, "POST", StringComparison.Ordinal))
            throw new ConnectorTransportException("Método de escrita não permitido.");

        using var message = new HttpRequestMessage(HttpMethod.Post, request.Url);
        foreach (var (name, value) in request.Headers)
        {
            // O tipo do conteúdo é do corpo, não do cabeçalho do pedido.
            if (string.Equals(name, "Content-Type", StringComparison.OrdinalIgnoreCase)) continue;
            message.Headers.TryAddWithoutValidation(name, value);
        }

        if (request.Upload is { } upload)
        {
            var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(upload.Content);
            file.Headers.ContentType = MediaTypeHeaderValue.Parse(upload.ContentType);
            form.Add(file, "file", upload.FileName);
            message.Content = form;
        }
        else
        {
            message.Content = new StringContent(request.JsonBody ?? "", Encoding.UTF8, "application/json");
        }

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
