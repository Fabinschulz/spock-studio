using Shop.Infra;
using Shop.Payments;

namespace Shop.Tests.Payments;

public sealed class PaymentServiceTests
{
    [Fact]
    public void Charge_com_a_mesma_chave_de_idempotencia_nao_cobra_duas_vezes()
    {
        var service = Service();

        var first = service.Charge("o-1", "chave-1", "tok");
        var second = service.Charge("o-1", "chave-1", "tok");

        Assert.Equal(first.PaymentId, second.PaymentId);
        Assert.Equal(1, Gateway.Calls);
    }

    [Fact]
    public void Charge_sem_chave_de_idempotencia_e_recusada()
    {
        Assert.Throws<DomainException>(() => Service().Charge("o-1", "", "tok"));
    }

    private static PaymentService Service() => new(Fakes.Gateway, new IdempotencyStore(), Fakes.Orders());
}
