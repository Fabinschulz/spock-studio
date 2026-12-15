using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using Mariliz.Application.Execution;
using Mariliz.Application.Models.Local;

namespace Mariliz.Infrastructure.Local;

// Motor embutido: GGUF em dataRoot/local-models + llama-server em loopback (porta fixa LocalEngines.EmbeddedPort).
// Arranque sobe a ladder GPU → contexto menor → CPU; lembra o passo que funcionou (RF-010).
public sealed class LlamaCppEngine(
    string dataRoot,
    string? binaryRoot = null,
    HttpMessageHandler? handler = null,
    ILocalAiTuningStore? tuning = null,
    LlamaDeviceProbe? devices = null)
    : ILocalModelEngine, ILocalModelServer, IDisposable
{
    private readonly object _gate = new();
    private Process? _process;
    private string? _loaded;
    private readonly StringBuilder _stderr = new();
    private readonly LlamaDeviceProbe _devices = devices ?? new LlamaDeviceProbe(binaryRoot);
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
        tuning?.Clear(modelRef);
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
        }

        var learned = tuning?.ReadStep(modelRef);
        var device = _devices.RecommendedDevice();
        EngineException? last = null;
        foreach (var profile in LlamaStartLadder.Profiles(spec.ContextSize, learned, device: device))
        {
            ct.ThrowIfCancellationRequested();
            lock (_gate)
            {
                StopProcess_NoLock();
                StartProcess_NoLock(server, spec, profile);
            }

            try
            {
                await WaitHealthyAsync(ct);
                if (tuning is not null &&
                    LlamaStartSteps.IsKnown(profile.Label) &&
                    !string.Equals(learned, profile.Label, StringComparison.Ordinal))
                    tuning.WriteStep(modelRef, profile.Label, profile.ContextSize);
                return;
            }
            catch (EngineException ex)
            {
                last = ex;
                string stderr;
                bool processDead;
                lock (_gate)
                {
                    stderr = _stderr.ToString();
                    processDead = _process is null || _process.HasExited;
                }

                // Timeout sem falha de memória: não adianta o próximo perfil.
                if (ex.Message.Contains("pronto a tempo", StringComparison.Ordinal) &&
                    !LlamaStartLadder.IsRetryableFailure(stderr))
                    throw;

                // Só tenta o próximo quando o stderr aponta memória/GPU ou o processo morreu no boot.
                if (!LlamaStartLadder.IsRetryableFailure(stderr) && !processDead)
                    throw;
            }
        }

        throw last ?? new EngineException("LOCAL_ENGINE_ERROR", "O motor local não conseguiu carregar o modelo.");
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

    private void StartProcess_NoLock(string server, LocalModelSpec spec, LlamaStartProfile profile)
    {
        _stderr.Clear();
        var start = new ProcessStartInfo
        {
            FileName = server,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            WorkingDirectory = Path.GetDirectoryName(server) ?? ModelsDir
        };
        ChildEnvironment.Apply(start.Environment, inheritedSecrets: null, explicitValues: null);
        // Host só loopback; porta fixa da allowlist; sem web UI. GPU 0 → --device none.
        foreach (var arg in BuildArgs(spec.Ref, profile))
            start.ArgumentList.Add(arg);

        _process = Process.Start(start) ?? throw new EngineException("LOCAL_ENGINE_ERROR", "Não foi possível iniciar o motor local.");
        _process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (_gate)
            {
                if (_stderr.Length < 8_000) _stderr.AppendLine(e.Data);
            }
        };
        _process.BeginErrorReadLine();
        _process.BeginOutputReadLine();
        _loaded = spec.Ref;
    }

    private IEnumerable<string> BuildArgs(string modelRef, LlamaStartProfile profile)
    {
        yield return "-m";
        yield return ModelPath(modelRef);
        yield return "--host";
        yield return "127.0.0.1";
        yield return "--port";
        yield return LocalEngines.EmbeddedPort.ToString();
        yield return "-c";
        yield return profile.ContextSize.ToString();
        yield return "-ngl";
        yield return profile.GpuLayers;
        if (profile.GpuLayers == "0")
        {
            yield return "--device";
            yield return "none";
        }
        else if (!string.IsNullOrEmpty(profile.Device) && LlamaGpuDevices.IsSafeDeviceList(profile.Device))
        {
            yield return "--device";
            yield return profile.Device;
        }
        yield return "--jinja";
        yield return "--no-webui";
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
