using Shop.Orders;
using Shop.Shipping;

namespace Shop.Tests.Shipping;

public sealed class ShippingCalculatorTests
{
    [Fact]
    public void Quote_acima_do_minimo_da_regiao_tem_frete_gratis()
    {
        var value = new ShippingCalculator(new ShippingTable()).Quote("01310-100", [new OrderLine("sku-1", 1, 300m)]);

        Assert.Equal(0m, value);
    }

    [Fact]
    public void Quote_para_o_norte_cobra_a_base_mais_o_peso()
    {
        var value = new ShippingCalculator(new ShippingTable()).Quote("69000-000", [new OrderLine("sku-1", 2, 50m)]);

        Assert.Equal(48.4m, value);
    }
}
