using System.Collections.Concurrent;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Models.Local;

// Instalar, apagar e escolher o modelo local. O progresso vive aqui, e não na tela: fechar e reabrir a tela durante um download de
// vários GB continua mostrando o andamento, e cancelar interrompe o download de verdade.
public sealed class LocalModelService(
    ILocalModelEngine engine,
    ILocalHardwareProbe hardware,
    ILocalModelSelection selection,
    ILocalModelServer? server = null,
    ILocalAiPolicyStore? aiPolicy = null,
    ILocalAiMetricsStore? aiMetrics = null)
{
    private sealed class Pull(CancellationTokenSource cancellation)
    {
        public CancellationTokenSource Cancellation { get; } = cancellation;
        public LocalPullProgress Progress { get; set; } = new("starting", 0, 0);
    }

    private readonly ConcurrentDictionary<string, Pull> _pulls = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _errors = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _shutdown = new();

    public async Task<LocalModelsStatus> StatusAsync(CancellationToken ct)
    {
        var probe = await engine.ProbeAsync(ct);
        var machine = hardware.Read();
        var recommended = LocalFitPolicy.Recommended(LocalModelCatalog.All, machine.TotalMemoryBytes);
        var chosen = selection.Read();
        var installed = probe.Installed.ToHashSet(StringComparer.Ordinal);

        var models = LocalModelCatalog.All
            .Select(spec => View(spec, machine, recommended.Contains(spec.Ref), installed.Contains(spec.Ref), chosen))
            .ToList();
        var active = models.FirstOrDefault(model => model.State == LocalModelStates.Active)?.Ref;
        return new LocalModelsStatus(machine.TotalMemoryBytes, machine.FreeDiskBytes,
            new LocalEngineState(engine.Spec.Id, engine.Spec.Name, probe.Reachable, engine.Spec.DownloadUrl), models, active,
            AiState());
    }

    public async Task<LocalModelsStatus> SetAiProfileAsync(string profile, CancellationToken ct)
    {
        if (aiPolicy is null || !string.Equals(engine.Spec.Id, LocalEngines.EmbeddedId, StringComparison.Ordinal))
            throw new EngineException("LOCAL_AI_UNAVAILABLE", "O hub local só vale com o motor embutido do Spock.");
        aiPolicy.WriteProfile(profile);
        return await StatusAsync(ct);
    }

    private LocalAiState? AiState()
    {
        if (aiPolicy is null || !string.Equals(engine.Spec.Id, LocalEngines.EmbeddedId, StringComparison.Ordinal))
            return null;
        var current = LocalAiProfiles.Find(aiPolicy.ReadProfile());
        var recent = aiMetrics?.Recent(20) ?? [];
        return new LocalAiState(current.Id, current.Label, current.IdleSeconds,
            LocalAiProfiles.All.Select(profile => new LocalAiProfileOption(profile.Id, profile.Label, profile.IdleSeconds)).ToList(),
            recent);
    }

    // Volta na hora: o download roda em segundo plano e a tela acompanha pelo estado.
    public async Task<LocalModelsStatus> StartPullAsync(string modelRef, CancellationToken ct)
    {
        var spec = Require(modelRef);
        if (!_pulls.ContainsKey(spec.Ref))
        {
            var probe = await engine.ProbeAsync(ct);
            if (!probe.Reachable) throw EngineUnavailable();
            if (probe.Installed.Contains(spec.Ref, StringComparer.Ordinal)) return await StatusAsync(ct);
            if (!LocalFitPolicy.HasRoomFor(spec, hardware.Read().FreeDiskBytes))
                throw new EngineException("LOCAL_MODEL_NO_DISK", $"Falta espaço em disco para {spec.Name}: ele ocupa cerca de {FormatSize(spec.SizeBytes)}.");

            Begin(spec);
        }

        return await StatusAsync(ct);
    }

    // Parar um download que não existe não é erro: a tela pode ter ficado um passo atrás.
    public async Task<LocalModelsStatus> CancelPullAsync(string modelRef, CancellationToken ct)
    {
        Require(modelRef);
        if (_pulls.TryGetValue(modelRef, out var pull)) await pull.Cancellation.CancelAsync();
        return await StatusAsync(ct);
    }

    public async Task<LocalModelsStatus> RemoveAsync(string modelRef, CancellationToken ct)
    {
        var spec = Require(modelRef);
        if (_pulls.TryGetValue(spec.Ref, out var pull)) await pull.Cancellation.CancelAsync();
        else await engine.RemoveAsync(spec.Ref, ct);

        // Sem o arquivo, a escolha não vale mais.
        if (string.Equals(selection.Read(), spec.Ref, StringComparison.Ordinal)) selection.Clear();
        _errors.TryRemove(spec.Ref, out _);
        return await StatusAsync(ct);
    }

    // Só um modelo que o motor tem de fato pode ser o escolhido; nulo desfaz a escolha.
    public async Task<LocalModelsStatus> ActivateAsync(string? modelRef, CancellationToken ct)
    {
        if (modelRef is null)
        {
            selection.Clear();
            if (server is not null) await server.UnloadAsync(ct);
            return await StatusAsync(ct);
        }

        var spec = Require(modelRef);
        var probe = await engine.ProbeAsync(ct);
        if (!probe.Reachable) throw EngineUnavailable();
        if (!probe.Installed.Contains(spec.Ref, StringComparer.Ordinal))
            throw new EngineException("LOCAL_MODEL_NOT_INSTALLED", $"{spec.Name} ainda não está instalado.");

        selection.Write(spec.Ref);
        if (server is not null) await server.EnsureLoadedAsync(spec.Ref, ct);
        return await StatusAsync(ct);
    }

    public async Task ShutdownAsync()
    {
        await _shutdown.CancelAsync();
        // Um download cancelado se desfaz sozinho; só espera o tempo de ele soltar a conexão.
        await Task.Delay(TimeSpan.FromMilliseconds(100));
    }

    private void Begin(LocalModelSpec spec)
    {
        var pull = new Pull(CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token));
        if (!_pulls.TryAdd(spec.Ref, pull)) return;
        _errors.TryRemove(spec.Ref, out _);

        _ = Task.Run(async () =>
        {
            try
            {
                await engine.PullAsync(spec.Ref, new Progress<LocalPullProgress>(progress => pull.Progress = progress), pull.Cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                // A pessoa (ou o desligamento) cancelou: o motor guarda o que já baixou e retoma na próxima vez.
            }
            catch (EngineException ex)
            {
                _errors[spec.Ref] = ex.Message;
            }
            finally
            {
                _pulls.TryRemove(spec.Ref, out _);
                pull.Cancellation.Dispose();
            }
        });
    }

    private LocalModelState View(LocalModelSpec spec, LocalHardware machine, bool recommended, bool installed, string? chosen)
    {
        var pulling = _pulls.TryGetValue(spec.Ref, out var pull);
        var state = pulling ? LocalModelStates.Downloading
            : !installed ? LocalModelStates.Available
            : string.Equals(chosen, spec.Ref, StringComparison.Ordinal) ? LocalModelStates.Active
            : LocalModelStates.Installed;
        return new LocalModelState(spec.Ref, spec.Name, spec.Category, spec.Description, spec.SizeBytes, spec.RamGb,
            LocalFitPolicy.Classify(spec, machine.TotalMemoryBytes), recommended, state,
            pulling ? new LocalPullState(pull!.Progress.Completed, pull.Progress.Total > 0 ? pull.Progress.Total : spec.SizeBytes, pull.Progress.Status) : null,
            _errors.TryGetValue(spec.Ref, out var error) ? error : null);
    }

    private static LocalModelSpec Require(string modelRef) =>
        LocalModelCatalog.Find(modelRef) ?? throw new EngineException("LOCAL_MODEL_UNKNOWN", "Esse modelo não está no catálogo do Spock.");

    private EngineException EngineUnavailable()
    {
        if (string.Equals(engine.Spec.Id, LocalEngines.EmbeddedId, StringComparison.Ordinal))
            return new("LOCAL_ENGINE_UNAVAILABLE",
                "O motor local do Spock não está disponível neste computador. Instale o pacote llama-server (native/llama-win-x64) e tente de novo.");
        return new("LOCAL_ENGINE_UNAVAILABLE", $"O {engine.Spec.Name} não está respondendo. Abra o {engine.Spec.Name} e tente de novo.");
    }

    private static string FormatSize(long bytes) => $"{bytes / 1_000_000_000.0:0.#} GB";
}
