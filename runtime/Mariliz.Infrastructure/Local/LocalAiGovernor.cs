using Mariliz.Application.Models.Local;

namespace Mariliz.Infrastructure.Local;

// Lease por chamada de chat: ao soltar o último lease, descarrega após o idle do perfil (0 = imediato com grace 1,5 s).
public sealed class LocalAiGovernor(ILocalModelServer inner, ILocalAiPolicyStore policy) : ILocalModelServer
{
    private readonly object _gate = new();
    private int _leases;
    private CancellationTokenSource? _idle;

    public async Task EnsureLoadedAsync(string modelRef, CancellationToken ct)
    {
        CancelIdle_NoLock();
        await inner.EnsureLoadedAsync(modelRef, ct);
    }

    public Task UnloadAsync(CancellationToken ct)
    {
        CancelIdle_NoLock();
        return inner.UnloadAsync(ct);
    }

    public async Task<IAsyncDisposable> LeaseAsync(string modelRef, CancellationToken ct)
    {
        CancelIdle_NoLock();
        Interlocked.Increment(ref _leases);
        try
        {
            await inner.EnsureLoadedAsync(modelRef, ct);
        }
        catch
        {
            Interlocked.Decrement(ref _leases);
            throw;
        }

        return new Lease(this);
    }

    private void Release()
    {
        if (Interlocked.Decrement(ref _leases) > 0) return;
        var idle = LocalAiProfiles.Find(policy.ReadProfile()).IdleSeconds;
        var delay = idle <= 0 ? TimeSpan.FromMilliseconds(1500) : TimeSpan.FromSeconds(idle);
        lock (_gate)
        {
            _idle?.Cancel();
            _idle?.Dispose();
            _idle = new CancellationTokenSource();
            var token = _idle.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(delay, token);
                    if (!token.IsCancellationRequested) await inner.UnloadAsync(CancellationToken.None);
                }
                catch (OperationCanceledException) { /* idle cancelado por novo lease */ }
            }, CancellationToken.None);
        }
    }

    private void CancelIdle_NoLock()
    {
        lock (_gate)
        {
            _idle?.Cancel();
            _idle?.Dispose();
            _idle = null;
        }
    }

    private sealed class Lease(LocalAiGovernor owner) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            owner.Release();
            return ValueTask.CompletedTask;
        }
    }
}
