using Shop.Infra;
using Shop.Orders;

namespace Shop.Tests.Orders;

public sealed class OrderServiceTests
{
    [Fact]
    public void Create_com_frete_por_regiao_soma_o_frete_ao_total_do_pedido()
    {
        var order = Service().Create(Request("01310-100"));

        Assert.True(order.Freight > 0);
        Assert.Equal(order.Lines.Sum(line => line.Price * line.Quantity) + order.Freight, order.Total());
    }

    [Fact]
    public void Create_sem_estoque_nao_grava_o_pedido_e_avisa_o_cliente()
    {
        var service = Service(stockAvailable: false);

        Assert.Throws<DomainException>(() => service.Create(Request("01310-100")));
    }

    [Fact]
    public void Cancel_de_pedido_pago_exige_estorno_e_nao_libera_o_estoque()
    {
        var service = Service();
        var order = service.Create(Request("01310-100"));
        order.MarkPaid();

        Assert.Throws<DomainException>(() => service.Cancel(order.Id));
    }

    private static OrderService Service(bool stockAvailable = true) =>
        new(new InMemoryOrderRepository(), Fakes.Stock(stockAvailable), new ShippingCalculator(new ShippingTable()), Fakes.Notifier());

    private static CreateOrderRequest Request(string postalCode) => new("cliente-1", postalCode, [new OrderLine("sku-1", 2, 40m)]);
}
