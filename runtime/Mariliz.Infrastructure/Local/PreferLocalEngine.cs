using Mariliz.Application.Models.Local;

namespace Mariliz.Infrastructure.Local;

// Prefere o llama.cpp embutido quando o binário existe; senão delega ao Ollama externo.
public sealed class PreferLocalEngine(LlamaCppEngine embedded, OllamaEngine ollama) : ILocalModelEngine, ILocalModelServer, IDisposable
{
    public LocalEngineSpec Spec => LlamaBinary.Available() ? embedded.Spec : ollama.Spec;

    public Task<LocalEngineProbe> ProbeAsync(CancellationToken ct) => Active().ProbeAsync(ct);

    public Task PullAsync(string modelRef, IProgress<LocalPullProgress> progress, CancellationToken ct) =>
        Active().PullAsync(modelRef, progress, ct);

    public Task RemoveAsync(string modelRef, CancellationToken ct) => Active().RemoveAsync(modelRef, ct);

    public Task EnsureLoadedAsync(string modelRef, CancellationToken ct) =>
        ActiveServer()?.EnsureLoadedAsync(modelRef, ct) ?? Task.CompletedTask;

    public Task UnloadAsync(CancellationToken ct) => ActiveServer()?.UnloadAsync(ct) ?? Task.CompletedTask;

    public Task<IAsyncDisposable> LeaseAsync(string modelRef, CancellationToken ct) =>
        ActiveServer()?.LeaseAsync(modelRef, ct) ?? Task.FromResult<IAsyncDisposable>(Empty.Instance);

    private sealed class Empty : IAsyncDisposable
    {
        public static readonly Empty Instance = new();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    public void Dispose()
    {
        embedded.Dispose();
        ollama.Dispose();
    }

    private ILocalModelEngine Active() => LlamaBinary.Available() ? embedded : ollama;

    private ILocalModelServer? ActiveServer() => LlamaBinary.Available() ? embedded : null;
}
