using System.Collections.Concurrent;

namespace Mariliz.Application.Quality.Assessment;

/// <summary>O que o executor consulta antes de cada passo: se a pessoa pediu uma pausa, ele espera aqui.</summary>
public interface IExecutionPause
{
    bool IsPaused { get; }

    /// <summary>Volta quando a pausa acaba. Só o cancelamento da execução interrompe a espera: parar uma execução pausada tem de funcionar.</summary>
    Task WaitUntilResumedAsync(CancellationToken ct);
}

/// <summary>
/// A pausa de cada execução em andamento, só na memória. Não guarda nada que sobreviva ao motor: uma execução interrompida por queda
/// já é tratada pela recuperação, e uma pausa que ninguém retomou não pode segurar o motor depois de reiniciado.
/// </summary>
public sealed class ExecutionPauseStore
{
    private readonly ConcurrentDictionary<string, Gate> _gates = new(StringComparer.Ordinal);

    /// <summary>Cria o controle desta execução. O de uma execução anterior da mesma avaliação sai, solto.</summary>
    public IExecutionPause Begin(string assessmentId)
    {
        var gate = new Gate();
        if (_gates.TryGetValue(assessmentId, out var previous)) previous.Release();
        _gates[assessmentId] = gate;
        return gate;
    }

    /// <summary>Tira o controle (a execução terminou) e solta quem ainda esperasse nele.</summary>
    public void Clear(string assessmentId)
    {
        if (_gates.TryRemove(assessmentId, out var gate)) gate.Release();
    }

    public bool IsPaused(string assessmentId) => _gates.TryGetValue(assessmentId, out var gate) && gate.IsPaused;

    /// <returns>Falso quando não há execução em andamento para pausar.</returns>
    public bool Set(string assessmentId, bool paused)
    {
        if (!_gates.TryGetValue(assessmentId, out var gate)) return false;
        gate.Set(paused);
        return true;
    }

    private sealed class Gate : IExecutionPause
    {
        private readonly object _lock = new();
        private TaskCompletionSource _resumed = Completed();
        private bool _paused;

        public bool IsPaused
        {
            get
            {
                lock (_lock) return _paused;
            }
        }

        public void Set(bool paused)
        {
            lock (_lock)
            {
                if (paused == _paused) return;
                _paused = paused;
                if (paused) _resumed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                else _resumed.TrySetResult();
            }
        }

        public void Release() => Set(false);

        public async Task WaitUntilResumedAsync(CancellationToken ct)
        {
            Task waiting;
            lock (_lock) waiting = _resumed.Task;
            await waiting.WaitAsync(ct);
        }

        private static TaskCompletionSource Completed()
        {
            var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            source.SetResult();
            return source;
        }
    }
}
