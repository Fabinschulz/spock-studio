using Mariliz.Application.Protocol;

namespace Mariliz.Application.Tests;

public class CancellableRequestsTests
{
    [Fact]
    public async Task So_o_canal_que_pediu_para_o_pedido()
    {
        var requests = new CancellableRequests();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = requests.RunAsync(ChannelIdentity.Ui, "p-1", CancellationToken.None, async token =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return 0;
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(requests.Cancel(ChannelIdentity.InProcess, "p-1"));
        Assert.False(requests.Cancel(ChannelIdentity.Ui, "p-2"));
        Assert.True(requests.Cancel(ChannelIdentity.Ui, "p-1"));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(10)));
        // Terminado, o id sai do registro: parar de novo não acha nada.
        Assert.False(requests.Cancel(ChannelIdentity.Ui, "p-1"));
    }

    [Theory]
    [InlineData("turn-1", true)]
    [InlineData("home_abc-2", true)]
    [InlineData("", false)]
    [InlineData("../x", false)]
    [InlineData(null, false)]
    public void Id_valido_e_o_mesmo_do_canal_de_andamento(string? id, bool valid) => Assert.Equal(valid, CancellableRequests.IsValidId(id));
}