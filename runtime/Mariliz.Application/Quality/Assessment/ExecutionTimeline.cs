using System.Text.Json.Serialization;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality.Assessment;

public static class TimelineKinds
{
    public const string RunStarted = "run_started";
    public const string ScenarioStarted = "scenario_started";
    public const string StepFinished = "step_finished";
    public const string ScenarioFinished = "scenario_finished";
    // A pessoa pediu a pausa, e quando pediu a retomada: o horário é o do pedido, não o do passo que parou.
    public const string Paused = "paused";
    public const string Resumed = "resumed";
    public const string RunFinished = "run_finished";
}

/// <param name="Kind">Um de <see cref="TimelineKinds"/>.</param>
/// <param name="State">O estado do passo ou do cenário, nos eventos que terminam um deles; o do fim da execução no último.</param>
/// <param name="Code">O código de motivo, quando há.</param>
public sealed record TimelineEvent(
    DateTimeOffset At,
    string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ScenarioId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? StepIndex = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? State = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Code = null);

/// <summary>
/// O que aconteceu numa execução, na ordem em que aconteceu, com o horário de cada coisa. Só registra fatos que o motor viu: nada é
/// reconstruído depois. O executor e o pedido de pausa da pessoa escrevem aqui, por isso é seguro para várias threads.
/// </summary>
public sealed class ExecutionTimeline(IClock clock)
{
    // Um plano aceita 30 cenários de 60 passos; passar do limite descarta o que vier depois, menos o fim da execução.
    public const int MaxEvents = 2000;

    private readonly object _lock = new();
    private readonly List<TimelineEvent> _events = [];
    private bool _finished;

    public void Add(string kind, string? scenarioId = null, int? stepIndex = null, string? state = null, string? code = null)
    {
        lock (_lock)
        {
            if (_finished || _events.Count >= MaxEvents) return;
            _events.Add(new TimelineEvent(clock.UtcNow, kind, scenarioId, stepIndex, state, code));
        }
    }

    /// <summary>O último evento da execução. Só o primeiro vale: quem chega depois (o motor, depois do executor) não o repete.</summary>
    public void Finish(string state, string? code)
    {
        lock (_lock)
        {
            if (_finished) return;
            _finished = true;
            _events.Add(new TimelineEvent(clock.UtcNow, TimelineKinds.RunFinished, null, null, state, code));
        }
    }

    public IReadOnlyList<TimelineEvent> Snapshot()
    {
        lock (_lock) return [.. _events];
    }
}
