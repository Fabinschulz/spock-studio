using System.Globalization;
using System.Text.RegularExpressions;

namespace Mariliz.Application.Context;

/// <param name="Position">A posição do arquivo esperado na lista de documentos entregues, a partir de 1; 0 quando não apareceu.</param>
public sealed record SearchEvalRank(string Path, int Position);

/// <summary>As métricas de uma pergunta nas K primeiras posições.</summary>
/// <param name="Found">Quantos arquivos esperados estão nas K primeiras posições.</param>
/// <param name="Recall"><paramref name="Found"/> dividido pelo total de esperados da pergunta.</param>
/// <param name="Precision"><paramref name="Found"/> dividido por K, mesmo quando a lista tem menos de K documentos.</param>
/// <param name="Ndcg">Versão binária: o gabarito só diz relevante ou não.</param>
public sealed record SearchEvalAtK(int K, int Found, double Recall, bool Hit, double Precision, double Ndcg);

/// <summary>O que a busca fez de uma pergunta do gabarito. Não guarda o texto da pergunta (ele mora no arquivo do projeto) nem o corpo de trecho.</summary>
/// <param name="Documents">Os documentos distintos entregues, na ordem do primeiro trecho de cada um: é a lista em que as posições são contadas.</param>
/// <param name="FirstPosition">A posição do primeiro esperado na lista inteira; 0 quando nenhum apareceu.</param>
/// <param name="Leaks">Os arquivos de <c>reject</c> que apareceram nas <see cref="SearchEvalMetrics.LeakDepth"/> primeiras posições.</param>
/// <param name="Retrieved">Quantos trechos o índice devolveu, antes da conferência.</param>
/// <param name="Withheld">Trechos que casaram e não foram entregues; não entram na lista.</param>
public sealed record SearchEvalQuestion(
    string Id,
    string Type,
    IReadOnlyList<SearchEvalRank> Expect,
    IReadOnlyList<string> Documents,
    int FirstPosition,
    double ReciprocalRank,
    IReadOnlyList<SearchEvalAtK> At,
    IReadOnlyList<string> Leaks,
    int Retrieved,
    int Withheld);

/// <summary>A média das perguntas nas K primeiras posições, com o que entra em cada conta.</summary>
/// <param name="Recall">A média do Recall@K das perguntas: <paramref name="RecallSum"/> dividido pelas perguntas.</param>
/// <param name="ExpectedFound">Quantos arquivos esperados apareceram até K, somando todas as perguntas. É outra conta, não o numerador da média.</param>
/// <param name="HitRate"><paramref name="Hits"/> dividido pelas perguntas.</param>
/// <param name="Hits">Perguntas com ao menos um esperado até K.</param>
public sealed record SearchEvalSummaryAtK(int K, double Recall, double RecallSum, int ExpectedFound, double HitRate, int Hits, double Precision, double Ndcg);

/// <param name="Expected">Quantos arquivos esperados o gabarito tem, somando todas as perguntas.</param>
/// <param name="Mrr"><paramref name="ReciprocalSum"/> dividido pelas perguntas.</param>
/// <param name="Answered">Perguntas em que algum esperado apareceu na lista.</param>
/// <param name="Leaks">Perguntas com vazamento.</param>
/// <param name="Empty">Perguntas em que nenhum documento foi entregue.</param>
public sealed record SearchEvalSummary(int Questions, int Expected, double Mrr, double ReciprocalSum, int Answered, IReadOnlyList<SearchEvalSummaryAtK> At,
    int Leaks, int Empty);

/// <summary>
/// Uma medição do gabarito do projeto. Fica na pasta de dados, nunca no repositório. Duas medições só se comparam com o mesmo
/// <paramref name="DatasetHash"/>; a geração do índice diz se o índice era o mesmo.
/// </summary>
/// <param name="Limit">O limite de trechos de cada busca.</param>
/// <param name="Stacks">As stacks do perfil usadas no filtro, como em search_project.</param>
public sealed record SearchEvalRun(
    string Id,
    DateTimeOffset MeasuredAt,
    string ProjectId,
    string DatasetPath,
    string DatasetHash,
    string? DatasetName,
    string? IndexGeneration,
    int Limit,
    IReadOnlyList<string> Stacks,
    double DurationMs,
    SearchEvalSummary Summary,
    IReadOnlyList<SearchEvalQuestion> Questions);

public static partial class SearchEvalRunIds
{
    public const string Prefix = "sev-";

    // O instante vem primeiro: a ordem dos nomes é a ordem das medições.
    public static string New(DateTimeOffset at) =>
        $"{Prefix}{at.UtcDateTime.ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture)}-{Guid.NewGuid().ToString("N")[..8]}";

    // O id vira nome de arquivo: só o formato exato passa.
    public static bool IsValid(string? value) => value is not null && IdPattern().IsMatch(value);

    [GeneratedRegex(@"^sev-\d{8}T\d{9}Z-[0-9a-f]{8}$")]
    private static partial Regex IdPattern();
}

public interface ISearchEvalStore
{
    void Append(SearchEvalRun run);

    // Da mais nova para a mais antiga.
    IReadOnlyList<SearchEvalRun> List(string projectId);

    SearchEvalRun? Find(string projectId, string runId);

    // Da mais nova para a mais antiga, sem abrir arquivo.
    IReadOnlyList<string> ListIds(string projectId);

    // Falso quando não havia o que apagar.
    bool Delete(string projectId, string runId);
}

/// <summary>
/// As contas da medição, definidas em docs/search-intelligence/METRICAS.md §2.5. Posição é a do documento na lista de documentos distintos
/// entregues; relevante é o que está em <c>expect</c>. As médias são das perguntas (macro), como nos Evals do repositório.
/// </summary>
public static class SearchEvalMetrics
{
    // O teto de trechos da busca: a medição pede tudo o que a busca pode entregar.
    public const int Limit = 10;

    // Com 10 trechos e no máximo 2 por arquivo, a lista tem de 5 a 10 documentos: a posição 5 existe sempre que a busca achou o bastante, a 10 não.
    public static readonly IReadOnlyList<int> Ks = [1, 3, 5];
    public const int LeakDepth = 5;
    public const int Keep = 20;

    public static SearchEvalQuestion Measure(SearchEvalCase item, IReadOnlyList<string> documents, int retrieved, int withheld)
    {
        var ranks = item.Expect.Select(path => new SearchEvalRank(path, IndexOf(documents, path) + 1)).ToList();
        var first = ranks.Where(rank => rank.Position > 0).Select(rank => rank.Position).DefaultIfEmpty(0).Min();
        var expected = item.Expect.ToHashSet(StringComparer.Ordinal);
        var at = Ks.Select(k =>
        {
            var found = ranks.Count(rank => rank.Position > 0 && rank.Position <= k);
            return new SearchEvalAtK(k, found, Round((double)found / expected.Count), found > 0, Round((double)found / k), Round(Ndcg(documents, expected, k)));
        }).ToList();
        var top = documents.Take(LeakDepth).ToHashSet(StringComparer.Ordinal);
        return new SearchEvalQuestion(item.Id, item.Type, ranks, documents, first, first == 0 ? 0 : Round(1.0 / first), at,
            [.. item.Reject.Where(top.Contains)], retrieved, withheld);
    }

    public static SearchEvalSummary Summarize(IReadOnlyList<SearchEvalQuestion> rows)
    {
        var count = Math.Max(rows.Count, 1);
        var reciprocal = rows.Sum(row => row.FirstPosition == 0 ? 0 : 1.0 / row.FirstPosition);
        var at = Ks.Select((k, index) =>
        {
            // A soma é das frações exatas, não das arredondadas de cada pergunta.
            var recall = rows.Sum(row => (double)row.At[index].Found / row.Expect.Count);
            var hits = rows.Count(row => row.At[index].Hit);
            return new SearchEvalSummaryAtK(k, Round(recall / count), Round(recall), rows.Sum(row => row.At[index].Found), Round((double)hits / count), hits,
                Round(rows.Sum(row => (double)row.At[index].Found / k) / count),
                Round(rows.Sum(row => Ndcg(row.Documents, row.Expect.Select(rank => rank.Path).ToHashSet(StringComparer.Ordinal), k)) / count));
        }).ToList();
        return new SearchEvalSummary(rows.Count, rows.Sum(row => row.Expect.Count), Round(reciprocal / count), Round(reciprocal),
            rows.Count(row => row.FirstPosition > 0), at, rows.Count(row => row.Leaks.Count > 0), rows.Count(row => row.Documents.Count == 0));
    }

    // DCG@K dividido pelo DCG@K da lista ideal, que põe min(esperados, K) relevantes no topo.
    private static double Ndcg(IReadOnlyList<string> documents, HashSet<string> expected, int k)
    {
        var dcg = documents.Take(k).Select((path, index) => expected.Contains(path) ? Gain(index + 1) : 0).Sum();
        return dcg / Enumerable.Range(1, Math.Min(expected.Count, k)).Sum(Gain);
    }

    private static double Gain(int position) => 1 / Math.Log2(position + 1);

    private static int IndexOf(IReadOnlyList<string> documents, string path)
    {
        for (var at = 0; at < documents.Count; at++)
            if (string.Equals(documents[at], path, StringComparison.Ordinal)) return at;
        return -1;
    }

    private static double Round(double value) => Math.Round(value, 4);
}
