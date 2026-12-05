using Shop.Infra;
using Shop.Orders;

namespace Shop.Notifications;

// Envia os e-mails transacionais (pedido criado, pagamento aprovado). O endereço do cliente nunca vai para o log: ver LogRedactor.
public sealed class EmailNotifier(ILogger<EmailNotifier> log, LogRedactor redactor)
{
    public void OrderCreated(Order order) =>
        log.LogInformation("E-mail de confirmação do pedido {OrderId} para {Customer}", order.Id, redactor.Mask(order.CustomerId));

    public void PaymentApproved(Order order) =>
        log.LogInformation("E-mail de pagamento aprovado do pedido {OrderId}", order.Id);
}
