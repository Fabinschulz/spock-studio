using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using Mariliz.Application.Ports;

namespace Mariliz.Infrastructure;

/// <summary>
/// A leitura de cabeçalhos da aplicação em teste. A conexão TCP vai ao IP recebido (o nome não é resolvido de novo), e o TLS
/// continua conferindo o certificado contra o nome da URL. Um cliente por pedido: sem reaproveitar conexão, cookie nem sessão.
/// </summary>
public sealed class HttpEnvironmentProbe : IEnvironmentProbe
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public async Task<ProbeReply> GetAsync(Uri url, IPAddress address, CancellationToken ct)
    {
        // O IPv4 mapeado em IPv6 conecta como o IPv4 que ele é.
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = Timeout,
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
        using var client = new HttpClient(handler) { Timeout = Timeout };
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", "SpockStudio");
        request.Headers.TryAddWithoutValidation("Accept", "text/html,*/*;q=0.8");
        try
        {
            // Só os cabeçalhos: o corpo não é lido nem guardado.
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            // O texto do cabeçalho como veio: um Location que o .NET não entende precisa aparecer como inválido, não sumir.
            var location = response.Headers.TryGetValues("Location", out var values) ? values.FirstOrDefault() : null;
            return new ProbeReply((int)response.StatusCode, location, response.Headers.Contains("WWW-Authenticate"));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new EnvironmentProbeException(ProbeFailures.Timeout);
        }
        catch (HttpRequestException failure)
        {
            throw new EnvironmentProbeException(failure.InnerException switch
            {
                AuthenticationException => ProbeFailures.Tls,
                SocketException { SocketErrorCode: SocketError.TimedOut } => ProbeFailures.Timeout,
                SocketException => ProbeFailures.Refused,
                _ => ProbeFailures.Failed
            });
        }
    }
}
