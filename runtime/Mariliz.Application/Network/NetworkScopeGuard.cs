using System.Net;
using Mariliz.Application.Ports;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Network;

public sealed record NetworkDecision(bool Allowed, string? Code, string? Message, IReadOnlyList<IPAddress> Addresses)
{
    public static NetworkDecision Allow(IReadOnlyList<IPAddress> addresses) => new(true, null, null, addresses);

    public static NetworkDecision Deny(string code, string message) => new(false, code, message, []);
}

/// <summary>
/// Decide se um endereço cabe num <see cref="NetworkScope"/>. A decisão vale para os IPs devolvidos: quem conecta precisa usar
/// um deles, e não resolver o nome de novo. A regra em si (<see cref="Evaluate"/>) é pura; só a resolução do nome usa a rede.
/// </summary>
public sealed class NetworkScopeGuard(IHostResolver resolver)
{
    public async Task<NetworkDecision> CheckAsync(NetworkScope scope, Uri url, bool write, CancellationToken ct)
    {
        if (Static(scope, url, write) is { } denied) return denied;
        return Evaluate(scope, url, write, await resolver.ResolveAsync(NetworkOrigins.HostOf(url), ct));
    }

    // O que dá para negar sem resolver o nome: nada sai para a rede por causa de uma origem que não está na lista.
    public static NetworkDecision? Static(NetworkScope scope, Uri url, bool write)
    {
        if (!url.IsAbsoluteUri || url.Scheme is not ("http" or "https"))
            return NetworkDecision.Deny(NetworkDenials.Scheme, "Só endereços http e https são aceitos.");
        if (url.UserInfo.Length > 0)
            return NetworkDecision.Deny(NetworkDenials.UrlCredentials, "O endereço não pode trazer usuário nem senha.");
        var host = NetworkOrigins.HostOf(url);
        if (AddressGuard.IsMetadataHost(host))
            return NetworkDecision.Deny(NetworkDenials.Metadata, "O endereço é de um serviço de metadados de nuvem, que nunca é permitido.");
        var origin = NetworkOrigins.Of(url);
        if (scope.Origins.Contains(origin, StringComparer.Ordinal)) return null;
        if (!scope.ReadOnlyOrigins.Contains(origin, StringComparer.Ordinal))
            return NetworkDecision.Deny(NetworkDenials.Origin, $"A origem {origin} não está entre as permitidas.");
        return write ? NetworkDecision.Deny(NetworkDenials.OriginReadOnly, $"A origem {origin} só está liberada para leitura.") : null;
    }

    public static NetworkDecision Evaluate(NetworkScope scope, Uri url, bool write, IReadOnlyList<IPAddress> addresses)
    {
        if (Static(scope, url, write) is { } denied) return denied;
        var host = NetworkOrigins.HostOf(url);
        if (addresses.Count == 0) return NetworkDecision.Deny(NetworkDenials.Unresolved, $"O nome {host} não foi encontrado.");
        var pin = scope.PinnedFor(host);
        // Uma resposta de DNS com vários endereços só passa se todos passarem: basta um ruim para a conexão poder ir a ele.
        foreach (var address in addresses)
        {
            var kind = AddressGuard.Classify(address);
            if (ByClass(scope, host, kind) is { } refused) return refused;
            if (scope.Pinned is not null && !Kept(pin, address, kind))
                return NetworkDecision.Deny(NetworkDenials.AddressChanged, $"O nome {host} passou a apontar para um endereço que não foi conferido. Se a mudança é esperada, crie uma nova avaliação.");
        }
        return NetworkDecision.Allow(addresses);
    }

    // Um nome que nem foi conferido não tem endereço aceito: na dúvida, nega.
    private static bool Kept(PinnedHost? pin, IPAddress address, AddressClass kind) =>
        pin is not null && (kind == AddressClass.Public ? pin.PublicAllowed : pin.Addresses.Contains(AddressGuard.Canonical(address), StringComparer.Ordinal));

    private static NetworkDecision? ByClass(NetworkScope scope, string host, AddressClass kind) => kind switch
    {
        AddressClass.Metadata => NetworkDecision.Deny(NetworkDenials.Metadata, $"O nome {host} aponta para um serviço de metadados de nuvem, que nunca é permitido."),
        AddressClass.LinkLocal or AddressClass.Reserved => NetworkDecision.Deny(NetworkDenials.Address, $"O nome {host} aponta para um endereço reservado, que nunca é permitido."),
        AddressClass.Loopback when !scope.AllowLoopback => NetworkDecision.Deny(NetworkDenials.Loopback, $"O nome {host} aponta para este computador. Para testar uma aplicação local, escolha o ambiente local."),
        AddressClass.Private when !scope.AllowPrivateNetwork => NetworkDecision.Deny(NetworkDenials.Private, $"O nome {host} aponta para a rede interna. Isso só é aceito quando você autoriza a rede interna para este ambiente."),
        _ => null
    };

    // O ambiente local é o próprio computador: quem declara "local" para um endereço de fora escaparia das regras dos outros tipos.
    public static NetworkDecision? RequireLoopback(Uri url, IReadOnlyList<IPAddress> addresses) =>
        addresses.All(address => AddressGuard.Classify(address) == AddressClass.Loopback)
            ? null
            : NetworkDecision.Deny(NetworkDenials.NotLocal, $"O ambiente local só aceita uma aplicação neste computador, e {NetworkOrigins.HostOf(url)} aponta para fora dele.");

    public static PinnedHost Pin(Uri url, IReadOnlyList<IPAddress> addresses) => new(
        NetworkOrigins.HostOf(url),
        [.. addresses.Where(address => AddressGuard.Classify(address) != AddressClass.Public).Select(AddressGuard.Canonical).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
        addresses.Any(address => AddressGuard.Classify(address) == AddressClass.Public));
}
