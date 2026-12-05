using Shop.Infra;

namespace Shop.Coupons;

// Aplica cupom de desconto. Cupons não acumulam: vale o de maior desconto. Cupom de frete grátis zera o valor que o
// ShippingCalculator devolveu, mas não mexe na tabela de frete.
public sealed class CouponService(ICouponStore coupons)
{
    public decimal Discount(string? code, decimal subtotal, decimal freight)
    {
        if (string.IsNullOrWhiteSpace(code)) return 0m;
        var coupon = coupons.Find(code) ?? throw new DomainException("Cupom inválido.");
        return coupon.FreeShipping ? freight : Math.Round(subtotal * coupon.Percent / 100m, 2);
    }
}

public sealed record Coupon(string Code, decimal Percent, bool FreeShipping);
