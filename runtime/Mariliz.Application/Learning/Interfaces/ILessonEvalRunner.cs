using Mariliz.Application.Execution;

namespace Mariliz.Application.Learning;

/// <summary>
/// Um eval que já existe no Spock, lido como evidência de regressão. Cada runner cobre uma camada de lição e devolve uma leitura que o
/// <see cref="LessonEvaluator"/> sabe comparar. Um runner que não puder rodar (sem gabarito, sem validação feita) lança <see cref="EngineException"/>
/// com o motivo, e a lição fica com <c>no_eval_available</c>.
/// </summary>
public interface ILessonEvalRunner
{
    string Id { get; }

    Task<EvalReading> ReadAsync(string projectId, DateTimeOffset now, CancellationToken ct);
}
