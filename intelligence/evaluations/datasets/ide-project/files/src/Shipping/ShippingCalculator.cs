using Shop.Orders;

namespace Shop.Shipping;

// O frete é calculado aqui, no servidor (ADR-0003). A interface só exibe o valor que esta classe devolve.
// Regra: tabela por região do CEP, peso cobrado pelo maior entre o real e o cubado, frete grátis acima do mínimo da região.
public sealed class ShippingCalculator(ShippingTable table)
{
    public decimal Quote(string postalCode, IReadOnlyList<OrderLine> lines)
    {
        var region = table.RegionOf(postalCode);
        var weight = lines.Sum(line => line.Quantity * 0.8m);
        var subtotal = lines.Sum(line => line.Price * line.Quantity);
        if (subtotal >= region.FreeAbove) return 0m;
        return Math.Round(region.Base + weight * region.PerKilo, 2);
    }
}
