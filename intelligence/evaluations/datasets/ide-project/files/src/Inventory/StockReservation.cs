using Shop.Infra;
using Shop.Orders;

namespace Shop.Inventory;

// Reserva o estoque de cada linha do pedido antes de gravá-lo. A reserva expira em 15 minutos se o pedido não for pago.
public sealed class StockReservation(InventoryGateway inventory)
{
    public void Reserve(IReadOnlyList<OrderLine> lines)
    {
        foreach (var line in lines)
        {
            if (!inventory.TryHold(line.Sku, line.Quantity, TimeSpan.FromMinutes(15)))
                throw new DomainException($"Sem estoque para {line.Sku}.");
        }
    }

    public void Release(IReadOnlyList<OrderLine> lines)
    {
        foreach (var line in lines) inventory.Release(line.Sku, line.Quantity);
    }
}
