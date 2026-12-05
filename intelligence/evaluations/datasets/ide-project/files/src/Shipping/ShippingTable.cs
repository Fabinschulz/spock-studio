namespace Shop.Shipping;

public sealed record Region(string Name, decimal Base, decimal PerKilo, decimal FreeAbove);

// Tabela de regiões por faixa de CEP. Atualizada pela operação a cada trimestre; o histórico fica no CHANGELOG.
public sealed class ShippingTable
{
    private static readonly (string Prefix, Region Region)[] Regions =
    [
        ("0", new Region("Sudeste", 12m, 2.5m, 250m)),
        ("1", new Region("Sudeste", 12m, 2.5m, 250m)),
        ("2", new Region("Sudeste", 14m, 2.8m, 280m)),
        ("4", new Region("Nordeste", 22m, 4.1m, 350m)),
        ("6", new Region("Norte", 38m, 6.5m, 450m)),
        ("8", new Region("Sul", 18m, 3.2m, 300m)),
    ];

    public Region RegionOf(string postalCode) =>
        Regions.FirstOrDefault(item => postalCode.StartsWith(item.Prefix, StringComparison.Ordinal)).Region
        ?? new Region("Demais", 30m, 5m, 400m);
}
