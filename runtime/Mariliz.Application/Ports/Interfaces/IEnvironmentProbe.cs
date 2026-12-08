using System.Net;

namespace Mariliz.Application.Ports;

/// <param name="Location">O cabeçalho de redirecionamento, como veio; quem segue ou não é quem chamou.</param>
/// <param name="AuthChallenge">A resposta pede autenticação (cabeçalho WWW-Authenticate).</param>
public sealed record ProbeReply(int Status, string? Location, bool AuthChallenge);

public static class ProbeFailures
{
    public const string Timeout = "timeout";
    public const string Refused = "refused";
    public const string Tls = "tls";
    public const string Failed = "failed";
}

/// <summary>A conexão não se completou. O código não carrega endereço nem conteúdo.</summary>
public sealed class EnvironmentProbeException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

/// <summary>
/// Uma leitura só de cabeçalhos numa aplicação em teste. Conecta no endereço recebido, e não no que o nome resolver na hora: a
/// regra de rede foi conferida para aquele IP. Não segue redirecionamento, não usa proxy, não guarda cookie e não lê o corpo.
/// </summary>
public interface IEnvironmentProbe
{
    Task<ProbeReply> GetAsync(Uri url, IPAddress address, CancellationToken ct);
}
