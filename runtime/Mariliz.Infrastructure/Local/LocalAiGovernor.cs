using System.Diagnostics;
using Mariliz.Application.Models.Local;

namespace Mariliz.Infrastructure.Local;

// Lease por chamada de chat: ao soltar o ultimo lease, descarrega apos o idle do perfil (0 = imediato com grace 1,5 s).
// Grava metrica de load/unload sem texto de conversa (RF-009).
public sealed class LocalAiGovernor(
    ILocalModelServer inner,
    ILocalAiPolicyStore policy,
    ILocalAiMetricsStore? metrics = null) : ILocalModelServer
{
    private readonly object _gate = new();
    private int _leases;
    private CancellationTokenSource? _idle;
    private string? _loadedRef;

    public async Task EnsureLoadedAsync(string modelRef, CancellationToken ct)
    {
        CancelIdle_NoLock();
        await inner.EnsureLoadedAsync(modelRef, ct);
        _loadedRef = modelRef;
    }

    public Task UnloadAsync(CancellationToken ct)
    {
        CancelIdle_NoLock();
        _loadedRef = null;
        return inner.UnloadAsync(ct);
    }

    public async Task<IAsyncDisposable> LeaseAsync(string modelRef, CancellationToken ct)
    {
        CancelIdle_NoLock();
        Interlocked.Increment(ref _leases);
        var id = Guid.NewGuid().ToString("N");
        var at = DateTime.UtcNow.ToString("O");
        var profile = LocalAiProfiles.Find(policy.ReadProfile()).Id;
        var warm = string.Equals(_loadedRef, modelRef, StringComparison.Ordinal);
        var loadStarted = Stopwatch.StartNew();
        try
        {
            await inner.EnsureLoadedAsync(modelRef, ct);
            _loadedRef = modelRef;
        }
        catch
        {
            Interlocked.Decrement(ref _leases);
            metrics?.Append(new LocalAiMetricRecord(id, at, modelRef, profile, warm, 0, loadStarted.ElapsedMilliseconds, null, false, "LOCAL_ENGINE_ERROR"));
            throw;
        }

        var loadMs = warm ? 0 : loadStarted.ElapsedMilliseconds;
        return new Lease(this, id, at, modelRef, profile, warm, loadMs);
    }

    private void Release(string id, string at, string modelRef, string profile, bool warm, long loadMs)
    {
        if (Interlocked.Decrement(ref _leases) > 0)
        {
            metrics?.Append(new LocalAiMetricRecord(id, at, modelRef, profile, warm, 0, loadMs, null, true, null));
            return;
        }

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
                    if (token.IsCancellationRequested) return;
                    var unloadStarted = Stopwatch.StartNew();
                    await inner.UnloadAsync(CancellationToken.None);
                    _loadedRef = null;
                    metrics?.Append(new LocalAiMetricRecord(id, at, modelRef, profile, warm, 0, loadMs, unloadStarted.ElapsedMilliseconds, true, null));
                }
                catch (OperationCanceledException)
                {
                    metrics?.Append(new LocalAiMetricRecord(id, at, modelRef, profile, warm, 0, loadMs, null, true, null));
                }
                catch
                {
                    metrics?.Append(new LocalAiMetricRecord(id, at, modelRef, profile, warm, 0, loadMs, null, false, "LOCAL_ENGINE_ERROR"));
                }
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

    private sealed class Lease(
        LocalAiGovernor owner,
        string id,
        string at,
        string modelRef,
        string profile,
        bool warm,
        long loadMs) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            owner.Release(id, at, modelRef, profile, warm, loadMs);
            return ValueTask.CompletedTask;
        }
    }
}
