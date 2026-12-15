using System.Net;

namespace Mariliz.Infrastructure;

internal static class HttpClients
{
    /// <summary>
    /// O cliente HTTP dos transportes. Sem redirecionamento automático: um 3xx para outro host não é seguido, porque credencial em cabeçalho próprio
    /// (x-api-key, Authorization) iria junto. Um handler injetado (testes) vale como veio e não é descartado com o cliente.
    /// </summary>
    public static HttpClient NoRedirect(HttpMessageHandler? injected, bool decompress = false) =>
        injected is not null
            ? new HttpClient(injected, disposeHandler: false)
            : new HttpClient(new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = decompress ? DecompressionMethods.All : DecompressionMethods.None
            });
}
