using System.Collections.Concurrent;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality.Assessment;

/// <param name="Jpeg">A imagem como saiu do navegador, com os campos de texto já cobertos. Vive só na memória do motor.</param>
public sealed record LiveFrame(long Seq, string ScenarioId, int ScenarioIndex, int StepIndex, string StepKind, DateTimeOffset At, byte[] Jpeg);

/// <summary>Quem recebe os quadros que o executor tira da página enquanto o plano roda.</summary>
public interface ILiveFrameSink
{
    void Publish(string scenarioId, int scenarioIndex, int stepIndex, string stepKind, byte[] jpeg);
}

/// <summary>
/// O último quadro de cada avaliação, só na memória. Nada daqui vai para o disco, para o diário da execução, para o relatório ou para a
/// evidência: a imagem não passa pelo redator, então a garantia é a de que ela nunca é gravada e de que os campos de texto saem cobertos.
/// O quadro sai quando a avaliação é apagada ou quando uma nova execução começa; o motor fechar também o leva.
/// </summary>
public sealed class LiveFrameStore(IClock clock)
{
    private readonly IClock _clock = clock;
    // Uma imagem maior que isto não é uma captura de página comum: perde o quadro, não o passo.
    public const int MaxFrameBytes = 1_500_000;

    private readonly ConcurrentDictionary<string, LiveFrame> _latest = new(StringComparer.Ordinal);
    private long _seq;

    /// <summary>Zera o quadro anterior e devolve o receptor desta execução.</summary>
    public ILiveFrameSink Begin(string assessmentId)
    {
        _latest.TryRemove(assessmentId, out _);
        return new Sink(this, assessmentId);
    }

    public void Clear(string assessmentId) => _latest.TryRemove(assessmentId, out _);

    /// <param name="afterSeq">O último quadro que quem pergunta já tem: o mesmo quadro não volta duas vezes.</param>
    public LiveFrame? Latest(string assessmentId, long? afterSeq = null) =>
        _latest.TryGetValue(assessmentId, out var frame) && (afterSeq is null || frame.Seq > afterSeq) ? frame : null;

    private sealed class Sink(LiveFrameStore store, string assessmentId) : ILiveFrameSink
    {
        public void Publish(string scenarioId, int scenarioIndex, int stepIndex, string stepKind, byte[] jpeg)
        {
            if (jpeg.Length == 0 || jpeg.Length > MaxFrameBytes) return;
            store._latest[assessmentId] = new LiveFrame(Interlocked.Increment(ref store._seq), scenarioId, scenarioIndex, stepIndex, stepKind, store._clock.UtcNow, jpeg);
        }
    }
}
