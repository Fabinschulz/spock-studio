namespace Shop.Orders;

public interface IOrderRepository
{
    Order? Get(string id);
    void Save(Order order);
    IReadOnlyList<Order> OpenForCustomer(string customerId);
}

// Guarda em memória para o ambiente de desenvolvimento; a produção usa a implementação em banco relacional.
public sealed class InMemoryOrderRepository : IOrderRepository
{
    private readonly Dictionary<string, Order> _orders = [];

    public Order? Get(string id) => _orders.GetValueOrDefault(id);

    public void Save(Order order) => _orders[order.Id] = order;

    public IReadOnlyList<Order> OpenForCustomer(string customerId) =>
        [.. _orders.Values.Where(order => order.CustomerId == customerId && order.Status == OrderStatus.Open)];
}
