using System.Net;

namespace Mariliz.Application.Ports;

/// <summary>
/// Uma requisição à API da aplicação em teste. Classe, e não record: um record imprime todos os campos, e o cabeçalho de
/// autenticação e o corpo podem trazer a credencial de teste.
/// </summary>
public sealed class ApiTransportRequest(string method, Uri url, IPAddress address, TimeSpan timeout, int maxBodyBytes)
{
    public string Method { get; } = method;

    public Uri Url { get; } = url;

    // O IP que a guarda de rede conferiu para o nome da URL: a conexão vai a ele e o nome não é resolvido de novo.
    public IPAddress Address { get; } = address;

    public TimeSpan Timeout { get; } = timeout;

    // O corpo da resposta passa daqui, e quem pediu fica sabendo que foi cortado.
    public int MaxBodyBytes { get; } = maxBodyBytes;

    public string? JsonBody { get; init; }

    // Usuário e senha de teste para a autenticação básica. Só o transporte monta o cabeçalho.
    public (string Username, string Password)? Basic { get; init; }

    public override string ToString() => $"[requisição {Method}]";
}

/// <param name="Location">O cabeçalho de redirecionamento, como veio; quem segue ou não é quem chamou.</param>
/// <param name="Body">Até o limite pedido; vazio quando a resposta não tem corpo.</param>
/// <param name="Truncated">O corpo era maior do que o limite.</param>
public sealed record ApiTransportReply(int Status, string? Location, string? ContentType, byte[] Body, bool Truncated);

public static class ApiTransportFailures
{
    public const string Timeout = "timeout";
    public const string Refused = "refused";
    public const string Tls = "tls";
    public const string Failed = "failed";
}

/// <summary>A conexão não se completou. O código não carrega endereço nem conteúdo.</summary>
public sealed class ApiTransportException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

/// <summary>
/// Uma requisição HTTP à aplicação em teste. Conecta no endereço recebido, e não no que o nome resolver na hora; não segue
/// redirecionamento, não usa proxy, não guarda cookie e não reaproveita conexão. O TLS nunca é desligado.
/// </summary>
public interface IApiTransport
{
    Task<ApiTransportReply> SendAsync(ApiTransportRequest request, CancellationToken ct);
}
