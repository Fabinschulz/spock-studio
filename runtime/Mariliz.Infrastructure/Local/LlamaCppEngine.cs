using System.Diagnostics;
using System.Net.Sockets;
using Mariliz.Application.Execution;
using Mariliz.Application.Models.Local;

namespace Mariliz.Infrastructure.Local;

// Motor embutido: GGUF em dataRoot/local-models + llama-server em loopback (porta fixa LocalEngines.EmbeddedPort).
public sealed class LlamaCppEngine(string dataRoot, string? binaryRoot = null, HttpMessageHandler? handler = null)
    : ILocalModelEngine, ILocalModelServer, IDisposable
{
    private readonly object _gate = new();
    private Process? _process;
    private string? _loaded;
    private readonly HttpClient _http = handler is null ? new HttpClient { Timeout = TimeSpan.FromSeconds(2) }
        : new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(2) };

    public LocalEngineSpec Spec => LocalEngines.Embedded;

    private string ModelsDir => Path.Combine(dataRoot, "local-models");

    public Task<LocalEngineProbe> ProbeAsync(CancellationToken ct)
    {
        if (!LlamaBinary.Available(binaryRoot)) return Task.FromResult(new LocalEngineProbe(false, []));
        Directory.CreateDirectory(ModelsDir);
        var installed = LocalModelCatalog.All
            .Where(spec => File.Exists(ModelPath(spec.Ref)))
            .Select(spec => spec.Ref)
            .ToList();
        return Task.FromResult(new LocalEngineProbe(true, installed));
    }

    public async Task PullAsync(string modelRef, IProgress<LocalPullProgress> progress, CancellationToken ct)
    {
        var spec = LocalModelCatalog.Find(modelRef)
            ?? throw new EngineException("LOCAL_MODEL_UNKNOWN", "Modelo local fora do catálogo.");
        if (!LlamaBinary.Available(binaryRoot))
            throw new EngineException("LOCAL_ENGINE_UNAVAILABLE", "O motor local do Spock não está instalado neste computador.");

        await VerifiedGgufDownload.DownloadAsync(spec, ModelPath(spec.Ref), progress, handler, ct);
    }

    public Task RemoveAsync(string modelRef, CancellationToken ct)
    {
        RequireCatalog(modelRef);
        lock (_gate)
        {
            if (string.Equals(_loaded, modelRef, StringComparison.Ordinal)) StopProcess_NoLock();
        }

        var path = ModelPath(modelRef);
        if (File.Exists(path)) File.Delete(path);
        var partial = path + ".partial";
        if (File.Exists(partial)) File.Delete(partial);
        return Task.CompletedTask;
    }

    public async Task EnsureLoadedAsync(string modelRef, CancellationToken ct)
    {
        var spec = RequireCatalog(modelRef);
        if (!File.Exists(ModelPath(spec.Ref)))
            throw new EngineException("LOCAL_MODEL_NOT_INSTALLED", $"{spec.Name} ainda não está instalado.");
        var server = LlamaBinary.FindServer(binaryRoot)
            ?? throw new EngineException("LOCAL_ENGINE_UNAVAILABLE", "O motor local do Spock não está instalado neste computador.");

        lock (_gate)
        {
            if (string.Equals(_loaded, modelRef, StringComparison.Ordinal) && _process is { HasExited: false })
                return;
            StopProcess_NoLock();
            StartProcess_NoLock(server, spec);
        }

        await WaitHealthyAsync(ct);
    }

    public Task UnloadAsync(CancellationToken ct)
    {
        lock (_gate) StopProcess_NoLock();
        return Task.CompletedTask;
    }

    public async Task<IAsyncDisposable> LeaseAsync(string modelRef, CancellationToken ct)
    {
        await EnsureLoadedAsync(modelRef, ct);
        return EmptyLease.Instance;
    }

    private sealed class EmptyLease : IAsyncDisposable
    {
        public static readonly EmptyLease Instance = new();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    public void Dispose()
    {
        lock (_gate) StopProcess_NoLock();
        _http.Dispose();
    }

    private string ModelPath(string modelRef) => Path.Combine(ModelsDir, LocalModelCatalog.FileName(modelRef));

    private static LocalModelSpec RequireCatalog(string modelRef) =>
        LocalModelCatalog.Find(modelRef) ?? throw new EngineException("LOCAL_MODEL_UNKNOWN", "Modelo local fora do catálogo.");

    private void StartProcess_NoLock(string server, LocalModelSpec spec)
    {
        var start = new ProcessStartInfo
        {
            FileName = server,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            WorkingDirectory = Path.GetDirectoryName(server) ?? ModelsDir
        };
        // Host só loopback; porta fixa da allowlist; ngl auto (fit); sem web UI.
        foreach (var arg in new[]
                 {
                     "-m", ModelPath(spec.Ref),
                     "--host", "127.0.0.1",
                     "--port", LocalEngines.EmbeddedPort.ToString(),
                     "-c", spec.ContextSize.ToString(),
                     "-ngl", "auto",
                     "--jinja",
                     "--no-webui"
                 })
            start.ArgumentList.Add(arg);

        _process = Process.Start(start) ?? throw new EngineException("LOCAL_ENGINE_ERROR", "Não foi possível iniciar o motor local.");
        _loaded = spec.Ref;
    }

    private void StopProcess_NoLock()
    {
        if (_process is null) return;
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit(5000);
            }
        }
        catch (InvalidOperationException) { /* already gone */ }
        finally
        {
            _process.Dispose();
            _process = null;
            _loaded = null;
        }
    }

    private async Task WaitHealthyAsync(CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(180);
        var health = new Uri(LocalEngines.Embedded.Endpoint, "/health");
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var response = await _http.GetAsync(health, ct);
                if (response.IsSuccessStatusCode) return;
            }
            catch (Exception ex) when (ex is HttpRequestException or SocketException or TaskCanceledException)
            {
                if (ct.IsCancellationRequested) throw;
            }

            lock (_gate)
            {
                if (_process is { HasExited: true })
                    throw new EngineException("LOCAL_ENGINE_ERROR", "O motor local encerrou ao carregar o modelo.");
            }

            await Task.Delay(500, ct);
        }

        throw new EngineException("LOCAL_ENGINE_ERROR", "O motor local não ficou pronto a tempo.");
    }
}
