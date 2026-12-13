using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Iteration;

namespace Mariliz.Application.Protocol;

/// <summary>
/// As decisões da pessoa sobre a entrega (aprovar a avaliação do Spock, pedir alterações, rejeitar) e a análise crítica que as acompanha. Só a
/// interface chama: nenhum destes métodos entra no MCP, porque decidir sobre a entrega é da pessoa, não do agente. Aprovar a avaliação não aprova
/// o pull request nem faz o merge.
/// </summary>
internal sealed class IterationRequestHandler(IterationService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.PipelineDecision;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.PipelineDecisionApprove => Outcome(await service.DecideAsync(Request(p, DecisionKinds.ApproveEvaluation), ct)),
        ProtocolMethods.PipelineDecisionRequestChanges => Outcome(await service.DecideAsync(Request(p, DecisionKinds.RequestChanges), ct)),
        ProtocolMethods.PipelineDecisionReject => Outcome(await service.DecideAsync(Request(p, DecisionKinds.Reject), ct)),
        ProtocolMethods.PipelineDecisionAnalyze => new JsonObject
        {
            ["analysis"] = IntegrationJson.Node(await service.AnalyzeAsync(p.Str("projectId"), p.Str("taskId"), Evidence(p), p.OptionalStr("reopenFrom"), ct))
        },
        ProtocolMethods.PipelineDecisionGet => new JsonObject { ["iterations"] = IntegrationJson.Node(service.Get(p.Str("projectId"), p.Str("taskId"))) },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static DecisionRequest Request(RequestParams p, string kind) => new(
        p.Str("projectId"), p.Str("taskId"), kind, p.OptionalStr("actor"), p.OptionalStr("reason"), p.OptionalStr("problem"), p.OptionalStr("expected"),
        p.OptionalStr("guidance"), Evidence(p), p.OptionalStr("reopenFrom"), p.StringList("scopeRemove"), ScopeAdd(p), Limit(p));

    private static List<DivergenceRef> Evidence(RequestParams p)
    {
        var list = new List<DivergenceRef>();
        if (p.Values?["evidence"] is not { } node) return list;
        if (node is not JsonArray array) throw new ParamException("'evidence' precisa ser uma lista de objetos.");
        if (array.Count > IterationLimits.MaxEvidence) throw new ParamException($"'evidence' passa de {IterationLimits.MaxEvidence} itens.");
        foreach (var item in array)
        {
            if (item is not JsonObject obj) throw new ParamException("'evidence' só aceita objetos.");
            list.Add(new DivergenceRef(Text(obj, "kind"), Text(obj, "ref"), Text(obj, "note", required: false)));
        }
        return list;
    }

    private static List<ScopeAddInput> ScopeAdd(RequestParams p)
    {
        var list = new List<ScopeAddInput>();
        if (p.Values?["scopeAdd"] is not { } node) return list;
        if (node is not JsonArray array) throw new ParamException("'scopeAdd' precisa ser uma lista de objetos.");
        if (array.Count > IterationLimits.MaxScopeKeys) throw new ParamException($"'scopeAdd' passa de {IterationLimits.MaxScopeKeys} itens.");
        foreach (var item in array)
        {
            if (item is not JsonObject obj) throw new ParamException("'scopeAdd' só aceita objetos.");
            list.Add(new ScopeAddInput(Text(obj, "key"), Text(obj, "title", required: false)));
        }
        return list;
    }

    private static int? Limit(RequestParams p) =>
        p.OptionalInt("maxIterations") is { } number ? (number >= 1 ? number : throw new ParamException("'maxIterations' precisa ser um inteiro a partir de 1.")) : null;

    private static string Text(JsonObject obj, string name, bool required = true)
    {
        if (obj[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text)) return text;
        return required ? throw new ParamException($"'{name}' é obrigatório em cada item.") : "";
    }

    private static JsonObject Outcome(DecisionOutcome outcome) => new()
    {
        ["decision"] = IntegrationJson.Node(outcome.Decision),
        ["iterations"] = IntegrationJson.Node(outcome.View),
        ["created"] = outcome.Created
    };
}
