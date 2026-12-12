using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Planning;

namespace Mariliz.Application.Protocol;

internal sealed class PlanningRequestHandler(PlanningService service, Mariliz.Application.Pipeline.PipelineCycle? cycle = null) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Planning;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.PlanningAnalyze => Outcome(await service.AnalyzeAsync(p.Str("projectId"), PlanInputParser.Parse(p), p.OptionalStr("planId"), Version(p, "baseVersion"), ct)),
        ProtocolMethods.PlanningAdjust => Outcome(await AdjustAsync(p, ct)),
        ProtocolMethods.PlanningGet => Plan(service.Get(p.Str("projectId"), p.Str("planId"), Version(p, "version"))),
        ProtocolMethods.PlanningVersions => new JsonObject { ["versions"] = IntegrationJson.Node(service.Versions(p.Str("projectId"), p.OptionalStr("planId"))) },
        ProtocolMethods.PlanningApprove => await ApproveAsync(p, ct),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    // Aprovar abre uma tarefa do ciclo por item selecionado (EP-15); o ciclo nunca derruba a aprovação, que já foi gravada.
    private async Task<JsonObject> ApproveAsync(RequestParams p, CancellationToken ct)
    {
        var projectId = p.Str("projectId");
        var planId = p.Str("planId");
        var version = Version(p, "version") ?? throw new ParamException("'version' é obrigatório.");
        var approved = Plan(service.Approve(projectId, planId, version, p.Str("contentHash")));
        if (cycle is not null)
        {
            try { await cycle.OpenForPlanAsync(projectId, planId, version, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { }
        }
        return approved;
    }

    private async Task<PlanOutcome> AdjustAsync(RequestParams p, CancellationToken ct)
    {
        IReadOnlyList<PlanItemInput> add = [];
        if (p.Values?["add"] is { } node)
            add = node is JsonArray array ? PlanInputParser.Items(array, "add") : throw new ParamException("'add' precisa ser uma lista de itens.");
        var remove = p.StringList("remove").Select(key => PlanInputParser.Key(key, "remove")).Distinct(StringComparer.Ordinal).ToList();
        if (add.Count == 0 && remove.Count == 0) throw new ParamException("Informe 'add' ou 'remove': sem mudança na seleção não há versão nova.");
        return await service.AdjustAsync(p.Str("projectId"), p.Str("planId"), Version(p, "baseVersion") ?? throw new ParamException("'baseVersion' é obrigatório."), add, remove, ct);
    }

    private static int? Version(RequestParams p, string name) =>
        p.OptionalInt(name) is { } number ? (number >= 1 ? number : throw new ParamException($"'{name}' precisa ser um inteiro a partir de 1.")) : null;

    private static JsonObject Outcome(PlanOutcome outcome) => new() { ["plan"] = IntegrationJson.Node(outcome.Plan), ["created"] = outcome.Created };

    private static JsonObject Plan(PlanVersionRecord record) => new() { ["plan"] = IntegrationJson.Node(record) };
}
