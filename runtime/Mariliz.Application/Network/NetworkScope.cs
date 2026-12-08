namespace Mariliz.Application.Network;

public static class NetworkDenials
{
    public const string Scheme = "NETWORK_SCHEME_DENIED";
    public const string UrlCredentials = "NETWORK_URL_CREDENTIALS";
    public const string Origin = "NETWORK_ORIGIN_DENIED";
    public const string OriginReadOnly = "NETWORK_ORIGIN_READ_ONLY";
    public const string Metadata = "NETWORK_METADATA_DENIED";
    public const string Unresolved = "NETWORK_HOST_UNRESOLVED";
    public const string Address = "NETWORK_ADDRESS_DENIED";
    public const string NotLocal = "NETWORK_NOT_LOCAL";
    public const string Loopback = "NETWORK_LOOPBACK_DENIED";
    public const string Private = "NETWORK_PRIVATE_DENIED";
    public const string AddressChanged = "NETWORK_ADDRESS_CHANGED";
}

/// <summary>
/// O que foi conferido para um nome. Depois disso o nome só pode resolver para um dos endereços guardados (os que não são da
/// internet pública) ou, se já era público na conferência, para um endereço público. É o que barra a troca de DNS: um nome
/// local ou interno não vira público, e um público não vira interno.
/// </summary>
public sealed record PinnedHost(string Host, IReadOnlyList<string> Addresses, bool PublicAllowed);

/// <summary>
/// Para onde um fluxo pode ir. Negado por padrão: só as origens listadas, e cada uma só para os endereços que a política aceita.
/// O próprio computador só passa com <c>AllowLoopback</c> e a rede interna só com <c>AllowPrivateNetwork</c>; metadados de nuvem e
/// endereços reservados nunca passam. As origens de <c>ReadOnlyOrigins</c> só aceitam leitura.
/// </summary>
/// <param name="Pinned">Nulo só na primeira conferência, que é quem fixa. Com a lista presente, um nome que não está nela é negado.</param>
public sealed record NetworkScope(
    bool AllowLoopback,
    bool AllowPrivateNetwork,
    IReadOnlyList<string> Origins,
    IReadOnlyList<string> ReadOnlyOrigins,
    IReadOnlyList<PinnedHost>? Pinned)
{
    public IEnumerable<string> AllOrigins => Origins.Concat(ReadOnlyOrigins);

    public PinnedHost? PinnedFor(string host) =>
        Pinned?.FirstOrDefault(pin => string.Equals(pin.Host, host, StringComparison.OrdinalIgnoreCase));
}

public static class NetworkOrigins
{
    // Esquema, nome e porta, sempre do mesmo jeito: é a chave da lista de origens.
    public static string Of(Uri url)
    {
        var host = HostOf(url);
        return $"{url.Scheme}://{(host.Contains(':') ? $"[{host}]" : host)}:{url.Port}";
    }

    // Sem colchetes no IPv6 e sem o ponto final: é o nome que se resolve e que se compara.
    public static string HostOf(Uri url) => url.IdnHost.Trim('[', ']').TrimEnd('.').ToLowerInvariant();

    // O que pode ser gravado e mostrado: sem usuário e senha, sem consulta e sem fragmento, que é onde um token viaja. De um
    // endereço que não é http nem https fica só o esquema.
    public static string Display(Uri url) => url.Scheme is "http" or "https"
        ? url.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped)
        : url.Scheme + ":";
}
