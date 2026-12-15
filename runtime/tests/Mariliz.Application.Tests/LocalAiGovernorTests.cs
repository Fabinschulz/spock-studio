using Mariliz.Application.Models.Local;
using Mariliz.Infrastructure.Local;

namespace Mariliz.Application.Tests;

public class LocalAiGovernorTests
{
    [Fact]
    public void Perfis_tem_idle_crescente_e_automatico_e_padrao()
    {
        Assert.Equal("automatico", LocalAiProfiles.Default.Id);
        Assert.Equal(0, LocalAiProfiles.Find("economico").IdleSeconds);
        Assert.True(LocalAiProfiles.Find("desempenho").IdleSeconds > LocalAiProfiles.Find("equilibrado").IdleSeconds);
    }

    [Fact]
    public async Task Lease_descarrega_apos_idle_zero()
    {
        var inner = new FakeServer();
        var policy = new MemoryPolicy("economico");
        var governor = new LocalAiGovernor(inner, policy);

        await using (await governor.LeaseAsync("llama3.2:3b", CancellationToken.None))
            Assert.Equal(1, inner.Loads);

        await Task.Delay(2200);
        Assert.Equal(1, inner.Unloads);
    }

    private sealed class MemoryPolicy(string profile) : ILocalAiPolicyStore
    {
        public string ReadProfile() => profile;
        public void WriteProfile(string next) => profile = next;
    }

    private sealed class FakeServer : ILocalModelServer
    {
        public int Loads { get; private set; }
        public int Unloads { get; private set; }

        public Task EnsureLoadedAsync(string modelRef, CancellationToken ct)
        {
            Loads++;
            return Task.CompletedTask;
        }

        public Task UnloadAsync(CancellationToken ct)
        {
            Unloads++;
            return Task.CompletedTask;
        }

        public async Task<IAsyncDisposable> LeaseAsync(string modelRef, CancellationToken ct)
        {
            await EnsureLoadedAsync(modelRef, ct);
            return new Noop();
        }

        private sealed class Noop : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
