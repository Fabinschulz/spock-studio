namespace Shop.Orders;

// Eventos de domínio publicados depois de gravar o pedido. Consumidos pelo painel de vendas e pelo envio de e-mail.
public sealed record OrderCreated(string OrderId, string CustomerId, decimal Total, DateTime AtUtc);

public sealed record OrderPaid(string OrderId, string PaymentId, DateTime AtUtc);

public sealed record OrderCancelled(string OrderId, string Reason, DateTime AtUtc);
