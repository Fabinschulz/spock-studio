using Shop.Infra;

namespace Shop.Orders;

public sealed class Order
{
    public string Id { get; private set; } = Guid.NewGuid().ToString("n");
    public string CustomerId { get; private set; } = "";
    public IReadOnlyList<OrderLine> Lines { get; private set; } = [];
    public decimal Freight { get; private set; }
    public OrderStatus Status { get; private set; } = OrderStatus.Open;
    public DateTime CreatedAtUtc { get; private set; } = DateTime.UtcNow;

    public static Order Open(string customerId, IReadOnlyList<OrderLine> lines, decimal freight) =>
        new() { CustomerId = customerId, Lines = lines, Freight = freight };

    public decimal Total() => Lines.Sum(line => line.Price * line.Quantity) + Freight;

    public void Cancel()
    {
        if (Status == OrderStatus.Paid) throw new DomainException("Pedido pago não se cancela: peça o estorno.");
        Status = OrderStatus.Cancelled;
    }
}

public enum OrderStatus { Open, Paid, Cancelled }

public sealed record OrderLine(string Sku, int Quantity, decimal Price);
