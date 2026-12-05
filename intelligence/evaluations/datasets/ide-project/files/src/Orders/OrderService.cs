using Shop.Infra;
using Shop.Inventory;
using Shop.Notifications;
using Shop.Shipping;

namespace Shop.Orders;

// Cria o pedido: confere o estoque, soma o frete e só então grava. Nada aqui fala com o gateway de pagamento;
// o pagamento é cobrado pelo PaymentService depois que o pedido existe.
public sealed class OrderService(IOrderRepository orders, StockReservation stock, ShippingCalculator shipping, EmailNotifier notifier)
{
    public Order Create(CreateOrderRequest request)
    {
        if (request.Lines.Count == 0) throw new DomainException("Pedido sem itens.");
        stock.Reserve(request.Lines);
        var freight = shipping.Quote(request.PostalCode, request.Lines);
        var order = Order.Open(request.CustomerId, request.Lines, freight);
        orders.Save(order);
        notifier.OrderCreated(order);
        return order;
    }

    public void Cancel(string orderId)
    {
        var order = orders.Get(orderId) ?? throw new DomainException("Pedido não encontrado.");
        order.Cancel();
        stock.Release(order.Lines);
        orders.Save(order);
    }
}
