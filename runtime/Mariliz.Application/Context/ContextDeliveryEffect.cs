using System.Globalization;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Context;

/// <summary>
/// O que o registro de entregas e o diário de execuções dizem juntos: como terminaram as execuções que receberam contexto e como terminaram
/// as outras do mesmo tipo. É uma relação observada, nunca causa: quem recebe contexto pode ser quem tem tarefa mais bem descrita. Só lê.
/// </summary>
public sealed class ContextDeliveryEffect(WorkspaceAuthorizer workspace, IContextDeliveryStore deliveries, IRunStore runs)
{
    /// <summary>Quantas execuções terminadas cada grupo precisa ter para a tela falar em proporção; abaixo disso ela só mostra as contagens.</summary>
    public const int MinimumClosedRuns = 5;

    public JsonObject Read(string projectId)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();

        var records = deliveries.List(projectId);
        var deliveredRunIds = records.Where(record => record.RunId is not null).Select(record => record.RunId!).ToHashSet(StringComparer.Ordinal);
        var journals = runs.ListJournals(projectId);

        var received = journals.Where(journal => deliveredRunIds.Contains(journal.RunId)).ToList();
        // As execuções sem entrega só valem a comparação a partir de quando o registro começa e entre tipos que receberam contexto: antes disso, ou
        // em outro tipo de execução, a falta de entrega não quer dizer que o contexto deixou de ser dado.
        var since = records.Count == 0 ? (DateTimeOffset?)null : records.Min(record => record.DeliveredAt);
        var kinds = received.Select(journal => journal.Kind).ToHashSet(StringComparer.Ordinal);
        var without = since is null
            ? []
            : journals.Where(journal => !deliveredRunIds.Contains(journal.RunId) && kinds.Contains(journal.Kind) && journal.StartedAt >= since).ToList();

        return new JsonObject
        {
            ["projectId"] = projectId,
            ["since"] = since is { } start ? Stamp(start) : null,
            ["minimumClosedRuns"] = MinimumClosedRuns,
            ["kinds"] = new JsonArray(kinds.Order(StringComparer.Ordinal).Select(kind => (JsonNode)JsonValue.Create(kind)!).ToArray()),
            ["withContext"] = Group(received),
            ["withoutContext"] = Group(without),
            // O resultado da execução de cada entrega: é o que o detalhe da entrega mostra.
            ["runs"] = new JsonArray(received.OrderByDescending(journal => journal.StartedAt).Select(journal => (JsonNode)new JsonObject
            {
                ["runId"] = journal.RunId,
                ["kind"] = journal.Kind,
                ["state"] = journal.State
            }).ToArray()),
            // Campo aditivo: motor anterior não o traz, e a tela tolera.
            ["breakdown"] = ContextDeliveryBreakdown.Build(records, received, without, kinds)
        };
    }

    internal static JsonObject Group(IReadOnlyList<RunJournal> journals) => new()
    {
        ["runs"] = journals.Count,
        ["completed"] = journals.Count(journal => journal.State == RunStates.Completed),
        ["completedWithLimitations"] = journals.Count(journal => journal.State == RunStates.CompletedWithLimitations),
        ["failed"] = journals.Count(journal => journal.State == RunStates.Failed),
        // Em andamento, esperando a pessoa ou cancelada: ainda não é, ou nunca foi, um resultado.
        ["open"] = journals.Count(journal => journal.State is not (RunStates.Completed or RunStates.CompletedWithLimitations or RunStates.Failed))
    };

    private static string Stamp(DateTimeOffset value) => value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}
