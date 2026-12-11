namespace Mariliz.Application.Engineering;

/// <param name="Run">A execução de onde vieram os resultados: a aplicação ou validação mais recente que rodou evals.</param>
public sealed record HarnessEvalRun(string RunId, string Kind, string State, DateTimeOffset At);

/// <param name="Kind">deterministic ou model.</param>
/// <param name="Status">passed, failed, blocked ou notRun.</param>
public sealed record HarnessEvalItem(string Id, string Name, string Kind, bool Required, string Status);

/// <param name="Run">Nulo quando nenhum run do projeto rodou evals.</param>
public sealed record HarnessEvals(string ProjectId, HarnessEvalRun? Run, IReadOnlyList<HarnessEvalItem> Evals);
