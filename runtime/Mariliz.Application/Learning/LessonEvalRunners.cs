using System.Globalization;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Core.Text;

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

/// <summary>
/// Os evals de conformidade do Harness (configuração, lock, agentes, skills, hooks, regras, segredos, idempotência…), como a última validação ou aplicação
/// os deixou no diário. Não roda a validação: quem roda é o fluxo Validar da tela, e o motor lê o resultado dela. Duas leituras só diferem se houve
/// outra validação entre elas.
/// </summary>
public sealed class HarnessValidationEvalRunner(HarnessEvalService harness) : ILessonEvalRunner
{
    public string Id => EvalRunnerIds.Harness;

    public Task<EvalReading> ReadAsync(string projectId, DateTimeOffset now, CancellationToken ct)
    {
        var read = harness.Read(projectId);
        if (read.Run is null)
            throw new EngineException("LESSON_EVAL_NOT_RUN", "Nenhuma validação do Harness foi executada neste projeto: rode Validar na tela antes de avaliar a lição.");

        var items = read.Evals.Where(eval => eval.Status is "passed" or "failed" or "blocked")
            .OrderBy(eval => eval.Id, StringComparer.Ordinal).Select(eval => new EvalItem(eval.Id, eval.Name, "pass_fail", eval.Status == "passed", null, true)).ToList();
        var inputs = Hashing.Sha256(read.Run.RunId + "\n" + string.Join('\n', items.Select(item => $"{item.Id}={item.Passed}")));
        return Task.FromResult(new EvalReading(Id, read.Run.RunId, read.Run.At, "harness-evals/1", inputs, "evals de conformidade do Harness (diário da última validação ou aplicação)", items));
    }
}

/// <summary>
/// Os evals de busca no projeto: roda de verdade as perguntas do gabarito do time contra o índice do projeto (o mesmo caminho de <c>search_project</c>) e lê
/// recall, taxa de acerto, MRR e vazamentos. Duas leituras só se comparam se o gabarito e o limite forem os mesmos; o índice igual vira "inalterado".
/// </summary>
public sealed class SearchLessonEvalRunner(SearchEvalService search) : ILessonEvalRunner
{
    public string Id => EvalRunnerIds.Search;

    public async Task<EvalReading> ReadAsync(string projectId, DateTimeOffset now, CancellationToken ct)
    {
        var run = await search.RunAsync(projectId, ct);
        var items = new List<EvalItem>();
        foreach (var at in run.Summary.At.OrderBy(item => item.K))
        {
            items.Add(Metric($"recall@{at.K}", $"Recall@{at.K}", at.Recall, true));
            items.Add(Metric($"hit-rate@{at.K}", $"Taxa de acerto@{at.K}", at.HitRate, true));
            items.Add(Metric($"ndcg@{at.K}", $"NDCG@{at.K}", at.Ndcg, true));
        }
        items.Add(Metric("mrr", "MRR", run.Summary.Mrr, true));
        items.Add(Metric("leaks", "Perguntas com vazamento", run.Summary.Leaks, false));
        items.Add(Metric("empty", "Perguntas sem documento", run.Summary.Empty, false));

        var key = Hashing.Sha256($"{run.DatasetHash}|{run.Limit}|{string.Join(',', run.Stacks.Order(StringComparer.Ordinal))}");
        return new EvalReading(Id, run.Id, run.MeasuredAt, "search-evals/" + key[..16], run.IndexGeneration ?? run.Id, "evals de busca no projeto (gabarito do time contra o índice)", items);
    }

    private static EvalItem Metric(string id, string name, double value, bool higherIsBetter) =>
        new(id, name, "metric", null, Math.Round(value, 6), higherIsBetter);
}
