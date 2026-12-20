using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Quality;

namespace Mariliz.Application.Context;

/// <summary>
/// A comparação do efeito da entrega de contexto aberta por dois eixos que a comparação simples mistura: a qualidade do contexto entregue e o tamanho
/// do impacto da tarefa. Só conta o que o registro de entregas e o diário já guardam; nenhuma taxa, nota ou ordem sai daqui, e o resultado lido é o
/// veredito por execução (<see cref="RunVerdict"/>), que cada fonte mede com a sua régua e nunca se soma com a outra.
/// </summary>
internal static class ContextDeliveryBreakdown
{
    /// <summary>
    /// A partir de quantos arquivos citados pelo impacto a execução conta como "muitos arquivos". O mapa lê no máximo 5 arquivos sem modelo e 8 com
    /// modelo, então o corte tem de ficar abaixo de 5 para valer igual nos dois casos.
    /// </summary>
    public const int ManyFilesFrom = 4;

    public const string Complete = "complete";
    public const string Degraded = "degraded";
    public const string Few = "few";
    public const string Many = "many";

    /// <summary>Sem sinal para classificar: serve aos dois eixos e a tela escreve "Sem dado".</summary>
    public const string Unknown = "unknown";

    private static readonly string[] VerdictOrder =
    [
        ReviewVerdicts.Approved, ReviewVerdicts.ApprovedWithWarnings, ReviewVerdicts.Rejected, ReviewVerdicts.Inconclusive, ReviewVerdicts.NotRun,
        RunVerdict.Passed, RunVerdict.BelowMinimum, RunVerdict.None
    ];

    public static JsonObject Build(IReadOnlyList<ContextDeliveryRecord> records, IReadOnlyList<RunJournal> received, IReadOnlyList<RunJournal> without,
        IEnumerable<string> kinds)
    {
        var qualityByRun = records
            .Where(record => record.RunId is not null)
            .GroupBy(record => record.RunId!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => QualityOfRun(group), StringComparer.Ordinal);

        return new JsonObject
        {
            ["deliveriesRead"] = records.Count,
            ["retentionLimit"] = ContextDeliveryRetention.Keep,
            ["impactManyFilesFrom"] = ManyFilesFrom,
            ["kinds"] = new JsonArray(kinds.Order(StringComparer.Ordinal)
                .Select(kind => (JsonNode)OfKind(kind, received.Where(journal => journal.Kind == kind).ToList(),
                    without.Where(journal => journal.Kind == kind).ToList(), qualityByRun))
                .ToArray())
        };
    }

    private static JsonObject OfKind(string kind, List<RunJournal> received, List<RunJournal> without, Dictionary<string, string> qualityByRun)
    {
        string QualityOf(RunJournal journal) => qualityByRun.GetValueOrDefault(journal.RunId, Unknown);

        var byQuality = new JsonArray();
        foreach (var quality in new[] { Complete, Degraded, Unknown })
            byQuality.Add(new JsonObject { ["quality"] = quality, ["cell"] = Cell(received.Where(journal => QualityOf(journal) == quality)) });

        var bySize = new JsonArray();
        foreach (var size in new[] { Few, Many, Unknown })
        {
            bySize.Add(new JsonObject
            {
                ["size"] = size,
                ["withContext"] = Cell(received.Where(journal => SizeOf(journal) == size)),
                ["withoutContext"] = Cell(without.Where(journal => SizeOf(journal) == size))
            });
        }

        // Só os dois grupos de qualidade com sinal e as duas faixas de tamanho: quem ficou sem dado em um dos eixos já aparece nas tabelas de um eixo só.
        var byQualityAndSize = new JsonArray();
        foreach (var quality in new[] { Complete, Degraded })
        {
            foreach (var size in new[] { Few, Many })
            {
                byQualityAndSize.Add(new JsonObject
                {
                    ["quality"] = quality,
                    ["size"] = size,
                    ["cell"] = Cell(received.Where(journal => QualityOf(journal) == quality && SizeOf(journal) == size))
                });
            }
        }

        return new JsonObject
        {
            ["kind"] = kind,
            ["verdictSource"] = RunVerdict.SourceOf(kind),
            ["byQuality"] = byQuality,
            ["bySize"] = bySize,
            ["byQualityAndSize"] = byQualityAndSize
        };
    }

    // Uma execução pode ter recebido mais de uma entrega: basta uma com omissão ou fonte velha para o contexto dela não valer como completo e atual.
    private static string QualityOfRun(IEnumerable<ContextDeliveryRecord> deliveries)
    {
        var qualities = deliveries.Select(QualityOf).ToList();
        return qualities.Contains(Degraded) ? Degraded : qualities.Contains(Complete) ? Complete : Unknown;
    }

    // Os sinais são os do registro: itens de fora por falta de espaço (Omitted conta só o orçamento; os outros motivos ficam em Skipped) e fonte marcada
    // como velha na hora da entrega. Fonte de atualidade desconhecida não conta como velha. Entrega sem nenhuma fonte não diz nada sobre completude.
    private static string QualityOf(ContextDeliveryRecord record)
    {
        if (record.Omitted > 0 || record.Sources.Any(source => source.Freshness == ContextFreshness.Stale)) return Degraded;
        return record.Sources.Count == 0 ? Unknown : Complete;
    }

    // Quantos arquivos o impacto do workflow citou, do grafo que o diário gravou. Só o workflow grava o grafo, e só com impacto válido: o resto fica sem dado.
    private static string SizeOf(RunJournal journal)
    {
        if (journal.DependencyGraph?["files"] is not JsonArray files) return Unknown;
        var cited = files.OfType<JsonObject>()
            .Select(file => file["file"] is JsonValue value && value.TryGetValue<string>(out var path) ? path : "")
            .Where(path => path.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .Count();
        return cited == 0 ? Unknown : cited >= ManyFilesFrom ? Many : Few;
    }

    private static JsonObject Cell(IEnumerable<RunJournal> journals)
    {
        var list = journals.ToList();
        var cell = ContextDeliveryEffect.Group(list);
        // Só quem terminou entra na contagem de veredito; a que falhou aparece como "none" (sem veredito), como no RunVerdict.
        var closed = list.Where(journal => journal.State is RunStates.Completed or RunStates.CompletedWithLimitations or RunStates.Failed);
        var counts = closed
            .Select(journal => RunVerdict.Of(journal)?["status"]?.GetValue<string>())
            .OfType<string>()
            .GroupBy(status => status, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        cell["verdicts"] = new JsonArray(counts
            .OrderBy(pair => VerdictRank(pair.Key)).ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => (JsonNode)new JsonObject { ["status"] = pair.Key, ["count"] = pair.Value })
            .ToArray());
        return cell;
    }

    private static int VerdictRank(string status)
    {
        var index = Array.IndexOf(VerdictOrder, status);
        return index < 0 ? VerdictOrder.Length : index;
    }
}
