using Mariliz.Application.Integrations;

namespace Mariliz.Infrastructure.Integrations;

// Não segue redirecionamento (quem chama decide para onde vale ir) e nunca lê mais que o teto: um anexo grande é recusado pelo
// cabeçalho de tamanho ou, se ele não vier, assim que a leitura passa do limite.
public sealed class HttpsAttachmentTransport : IAttachmentTransport, IDisposable
{
    private readonly HttpClient _http;

    public HttpsAttachmentTransport(HttpMessageHandler? handler = null)
    {
        _http = handler is null
            ? new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = System.Net.DecompressionMethods.All })
            : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(60);
    }

    public async Task<AttachmentResponse> GetAsync(ConnectorRequest request, long maxBytes, CancellationToken ct)
    {
        if (!string.Equals(request.Url.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            throw new ConnectorTransportException("Só HTTPS é permitido.");

        using var message = new HttpRequestMessage(HttpMethod.Get, request.Url);
        foreach (var (name, value) in request.Headers) message.Headers.TryAddWithoutValidation(name, value);

        try
        {
            using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in response.Headers.Concat(response.Content.Headers))
                headers[header.Key.ToLowerInvariant()] = string.Join(", ", header.Value);

            var status = (int)response.StatusCode;
            if (status != 200) return new AttachmentResponse(status, headers, null);
            if (response.Content.Headers.ContentLength is { } declared && declared > maxBytes) return new AttachmentResponse(status, headers, null, TooLarge: true);

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream();
            var chunk = new byte[81_920];
            int read;
            while ((read = await stream.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + read > maxBytes) return new AttachmentResponse(status, headers, null, TooLarge: true);
                buffer.Write(chunk, 0, read);
            }
            return new AttachmentResponse(status, headers, buffer.ToArray());
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            // A mensagem da exceção pode trazer o endereço (e a assinatura dele): só o tipo segue adiante.
            throw new ConnectorTransportException(ex.GetType().Name);
        }
    }

    public void Dispose() => _http.Dispose();
}
