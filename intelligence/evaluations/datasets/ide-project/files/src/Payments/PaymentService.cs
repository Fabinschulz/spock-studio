using Shop.Infra;
using Shop.Orders;

namespace Shop.Payments;

// Cobra um pedido. Toda cobrança exige a chave de idempotência (ADR-0002): repetir a mesma chave devolve o resultado
// da primeira tentativa em vez de cobrar duas vezes.
public sealed class PaymentService(PaymentGatewayClient gateway, IdempotencyStore keys, IOrderRepository orders)
{
    public PaymentResult Charge(string orderId, string idempotencyKey, string cardToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey)) throw new DomainException("Idempotency-Key é obrigatória.");
        if (keys.TryGet(idempotencyKey, out var previous)) return previous;

        var order = orders.Get(orderId) ?? throw new DomainException("Pedido não encontrado.");
        var result = gateway.Charge(order.Total(), cardToken);
        keys.Remember(idempotencyKey, result);
        return result;
    }
}

public sealed record PaymentResult(string PaymentId, bool Approved, string? DeclineReason);
