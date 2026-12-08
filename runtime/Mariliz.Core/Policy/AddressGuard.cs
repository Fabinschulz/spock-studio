using System.Net;
using System.Net.Sockets;

namespace Mariliz.Core.Policy;

public enum AddressClass
{
    Public,
    Loopback,
    Private,
    LinkLocal,
    Metadata,
    Reserved
}

// Classifica um endereço já resolvido. Quem decide se a classe é aceita é o escopo de rede de quem pergunta; aqui só se diz o que
// o endereço é. A pergunta é sempre feita sobre o IP, nunca sobre o nome: "2130706433" e "0x7f.1" também são 127.0.0.1.
public static class AddressGuard
{
    // Serviços de metadados e de credenciais de nuvem: entregam credenciais da máquina a quem perguntar de dentro dela.
    private static readonly HashSet<uint> MetadataV4 =
    [
        V4Key(169, 254, 169, 254), V4Key(169, 254, 170, 2), V4Key(169, 254, 170, 23),
        V4Key(100, 100, 100, 200), V4Key(192, 0, 0, 192), V4Key(168, 63, 129, 16)
    ];

    private static readonly HashSet<string> MetadataHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "metadata", "metadata.google.internal", "instance-data", "instance-data.ec2.internal"
    };

    public static bool IsMetadataHost(string host) => MetadataHosts.Contains(host.TrimEnd('.'));

    public static AddressClass Classify(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        // Pelos bytes, sem a zona: fd00:ec2::254%1 é o mesmo endereço que fd00:ec2::254.
        var bytes = address.GetAddressBytes();
        return address.AddressFamily == AddressFamily.InterNetwork ? V4(bytes) : V6(bytes);
    }

    // A forma única de escrever o endereço, para guardar e comparar: sem zona, e o IPv4 mapeado como IPv4.
    public static string Canonical(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        return new IPAddress(address.GetAddressBytes()).ToString();
    }

    private static uint V4Key(byte a, byte b, byte c, byte d) => (uint)(a << 24 | b << 16 | c << 8 | d);

    private static AddressClass V4(ReadOnlySpan<byte> b)
    {
        if (MetadataV4.Contains(V4Key(b[0], b[1], b[2], b[3]))) return AddressClass.Metadata;
        return b[0] switch
        {
            127 => AddressClass.Loopback,
            10 => AddressClass.Private,
            172 when b[1] is >= 16 and <= 31 => AddressClass.Private,
            192 when b[1] == 168 => AddressClass.Private,
            // Faixa compartilhada de operadora (100.64.0.0/10): não é da internet pública.
            100 when b[1] is >= 64 and <= 127 => AddressClass.Private,
            169 when b[1] == 254 => AddressClass.LinkLocal,
            0 => AddressClass.Reserved,
            192 when b[1] == 0 && b[2] is 0 or 2 => AddressClass.Reserved,
            198 when b[1] is 18 or 19 => AddressClass.Reserved,
            198 when b[1] == 51 && b[2] == 100 => AddressClass.Reserved,
            203 when b[1] == 0 && b[2] == 113 => AddressClass.Reserved,
            >= 224 => AddressClass.Reserved,
            _ => AddressClass.Public
        };
    }

    private static AddressClass V6(ReadOnlySpan<byte> b)
    {
        static bool Zero(ReadOnlySpan<byte> span) => span.IndexOfAnyExcept((byte)0) < 0;

        if (Zero(b[..15])) return b[15] == 1 ? AddressClass.Loopback : b[15] == 0 ? AddressClass.Reserved : Embedded(b[12..]);
        // Toda a faixa da AWS (fd00:ec2::/32): metadados em ::254 e o agente de credenciais em ::23.
        if (b[0] == 0xfd && b[1] == 0x00 && b[2] == 0x0e && b[3] == 0xc2) return AddressClass.Metadata;

        // Formas de carregar um IPv4 dentro de um IPv6: vale a classe do IPv4 de dentro.
        if (Zero(b[..12])) return Embedded(b[12..]);
        if (Zero(b[..8]) && b[8] == 0xff && b[9] == 0xff && b[10] == 0 && b[11] == 0) return Embedded(b[12..]);
        if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xff && b[3] == 0x9b)
            // 64:ff9b::/96 é a tradução conhecida; 64:ff9b:1::/48 é de uso local e muda de formato conforme a rede.
            return Zero(b[4..12]) ? Embedded(b[12..]) : AddressClass.Reserved;
        if (b[0] == 0x20 && b[1] == 0x02) return Embedded(b[2..6]);
        // Teredo (2001::/32) esconde o IPv4 embaralhado: em vez de decifrar, não passa.
        if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0 && b[3] == 0) return AddressClass.Reserved;

        if ((b[0] & 0xfe) == 0xfc) return AddressClass.Private;
        if (b[0] == 0xfe && (b[1] & 0xc0) == 0xc0) return AddressClass.Private;
        if (b[0] == 0xfe && (b[1] & 0xc0) == 0x80) return AddressClass.LinkLocal;
        if (b[0] == 0xff) return AddressClass.Reserved;
        if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0d && b[3] == 0xb8) return AddressClass.Reserved;
        return AddressClass.Public;
    }

    // Um loopback embutido não é este computador: o pacote sai pela rota de tradução. Não passa como local nem como público.
    private static AddressClass Embedded(ReadOnlySpan<byte> v4) =>
        V4(v4) is var kind && kind == AddressClass.Loopback ? AddressClass.Reserved : kind;
}
