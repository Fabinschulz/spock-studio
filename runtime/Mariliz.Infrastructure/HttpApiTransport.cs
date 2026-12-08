using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using Mariliz.Application.Ports;

namespace Mariliz.Infrastructure;

/// <summary>
/// A requisição à API da aplicação em teste. A conexão TCP vai ao IP que a guarda de rede conferiu, o TLS continua conferindo o
/// certificado contra o nome da URL, e um cliente por pedido: sem proxy, sem cookie, sem redirecionamento e sem reaproveitar
/// conexão. Só o corpo da resposta, até o limite, sai daqui; os cabeçalhos de resposta além do tipo e do redirecionamento não.
/// </summary>
public sealed class HttpApiTransport : IApiTransport
{
    public async Task<ApiTransportReply> SendAsync(ApiTransportRequest request, CancellationToken ct)
    {
        var address = request.Address.IsIPv4MappedToIPv6 ? request.Address.MapToIPv4() : request.Address;
        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            ConnectTimeout = request.Timeout,
            ConnectCallback = async (context, token) =>
            {
                var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), token);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var message = new HttpRequestMessage(new HttpMethod(request.Method), request.Url);
        message.Headers.TryAddWithoutValidation("User-Agent", "SpockStudio");
        message.Headers.TryAddWithoutValidation("Accept", "application/json, */*;q=0.5");
        if (request.Basic is { } basic)
            message.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{basic.Username}:{basic.Password}")));
        if (request.JsonBody is { } body)
            message.Content = new StringContent(body, Encoding.UTF8, "application/json");

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(request.Timeout);
        try
        {
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            var location = response.Headers.TryGetValues("Location", out var values) ? values.FirstOrDefault() : null;
            var contentType = response.Content.Headers.ContentType?.MediaType;
            await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
            var (bytes, truncated) = await ReadAtMostAsync(stream, request.MaxBodyBytes, deadline.Token);
            return new ApiTransportReply((int)response.StatusCode, location, contentType, bytes, truncated);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ApiTransportException(ApiTransportFailures.Timeout);
        }
        catch (HttpRequestException failure)
        {
            throw new ApiTransportException(failure.InnerException switch
            {
                AuthenticationException => ApiTransportFailures.Tls,
                SocketException { SocketErrorCode: SocketError.TimedOut } => ApiTransportFailures.Timeout,
                SocketException => ApiTransportFailures.Refused,
                _ => ApiTransportFailures.Failed
            });
        }
    }

    private static async Task<(byte[] Bytes, bool Truncated)> ReadAtMostAsync(Stream stream, int limit, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (buffer.Length <= limit)
        {
            var read = await stream.ReadAsync(chunk, ct);
            if (read == 0) return (buffer.ToArray(), false);
            buffer.Write(chunk, 0, read);
        }
        return (buffer.GetBuffer().AsSpan(0, limit).ToArray(), true);
    }
}
