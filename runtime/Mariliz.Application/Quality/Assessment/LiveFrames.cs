using System.Collections.Concurrent;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality.Assessment;

/// <param name="Jpeg">A imagem como saiu do navegador, com os campos de texto já cobertos. Vive só na memória do motor.</param>
/// <param name="Url">O endereço da página, sem consulta nem fragmento.</param>
public sealed record LiveFrame(long Seq, string ScenarioId, int ScenarioIndex, int StepIndex, string StepKind, DateTimeOffset At, byte[] Jpeg, string? Url = null);

/// <summary>Quem recebe os quadros que o executor tira da página enquanto o plano roda.</summary>
public interface ILiveFrameSink
{
    void Publish(string scenarioId, int scenarioIndex, int stepIndex, string stepKind, byte[] jpeg, string? url = null);
}

/// <summary>
/// Os últimos quadros de cada avaliação, só na memória. Nada daqui vai para o disco, para o diário da execução, para o relatório ou para a
/// evidência: a imagem não passa pelo redator, então a garantia é a de que ela nunca é gravada e de que os campos de texto saem cobertos.
/// Os quadros saem quando a avaliação é apagada ou quando uma nova execução começa; o motor fechar também os leva. Guardar alguns, e não
/// só o último, deixa a tela voltar a um passo anterior e não perder um quadro quando dois passos terminam entre duas leituras.
/// </summary>
public sealed class LiveFrameStore(IClock clock)
{
    private readonly IClock _clock = clock;
    // Uma imagem maior que isto não é uma captura de página comum: perde o quadro, não o passo.
    public const int MaxFrameBytes = 1_500_000;
    // Quantos quadros ficam por avaliação: o teto de memória é este número vezes o de um quadro.
    public const int KeptFrames = 12;

    private readonly ConcurrentDictionary<string, Recent> _recent = new(StringComparer.Ordinal);
    private long _seq;

    /// <summary>Zera os quadros anteriores e devolve o receptor desta execução.</summary>
    public ILiveFrameSink Begin(string assessmentId)
    {
        _recent.TryRemove(assessmentId, out _);
        return new Sink(this, assessmentId);
    }

    public void Clear(string assessmentId) => _recent.TryRemove(assessmentId, out _);

    /// <param name="afterSeq">O último quadro que quem pergunta já tem: o mesmo quadro não volta duas vezes.</param>
    public LiveFrame? Latest(string assessmentId, long? afterSeq = null) =>
        _recent.TryGetValue(assessmentId, out var recent) && recent.Latest() is { } frame && (afterSeq is null || frame.Seq > afterSeq) ? frame : null;

    /// <summary>
    /// Sem <paramref name="afterSeq"/>, o quadro mais novo. Com ele, o mais antigo que veio depois: quem lê em sequência recebe todos, na
    /// ordem, sem pular um. Se os quadros que faltam já saíram do que se guarda, volta o mais antigo que ainda está aqui.
    /// </summary>
    public LiveFrame? Next(string assessmentId, long? afterSeq) =>
        afterSeq is null ? Latest(assessmentId) : _recent.TryGetValue(assessmentId, out var recent) ? recent.OldestAfter(afterSeq.Value) : null;

    private sealed class Recent
    {
        private readonly object _lock = new();
        private readonly List<LiveFrame> _frames = [];

        public void Add(LiveFrame frame)
        {
            lock (_lock)
            {
                _frames.Add(frame);
                if (_frames.Count > KeptFrames) _frames.RemoveAt(0);
            }
        }

        public LiveFrame? Latest()
        {
            lock (_lock) return _frames.Count == 0 ? null : _frames[^1];
        }

        public LiveFrame? OldestAfter(long seq)
        {
            lock (_lock) return _frames.FirstOrDefault(frame => frame.Seq > seq);
        }
    }

    private sealed class Sink(LiveFrameStore store, string assessmentId) : ILiveFrameSink
    {
        public void Publish(string scenarioId, int scenarioIndex, int stepIndex, string stepKind, byte[] jpeg, string? url = null)
        {
            if (jpeg.Length == 0 || jpeg.Length > MaxFrameBytes) return;
            var frame = new LiveFrame(Interlocked.Increment(ref store._seq), scenarioId, scenarioIndex, stepIndex, stepKind, store._clock.UtcNow, jpeg, url);
            store._recent.GetOrAdd(assessmentId, _ => new Recent()).Add(frame);
        }
    }
}
