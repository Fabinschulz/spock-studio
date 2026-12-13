using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Iteration;
using Mariliz.Application.Learning;

namespace Mariliz.Application.Protocol;

/// <summary>
/// O ciclo das lições de engenharia. Só a interface chama: promover uma lição muda o que os agentes passam a seguir, e isso é decisão da pessoa; por
/// isso nenhum destes métodos existe como ferramenta do MCP (o agente só propõe candidatas pelo caminho do registro).
/// </summary>
internal sealed class LearningRequestHandler(LessonService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Learning;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.LearningLessonPropose => Outcome(service.Propose(Proposal(p))),
        ProtocolMethods.LearningLessonEvaluate => View(await service.EvaluateAsync(p.Str("projectId"), p.Str("lessonId"), p.OptionalStr("actor"), ct)),
        ProtocolMethods.LearningLessonVersion => View(service.Version(p.Str("projectId"), p.Str("lessonId"), p.OptionalStr("actor"))),
        ProtocolMethods.LearningLessonPromote => View(service.Promote(p.Str("projectId"), p.Str("lessonId"), p.OptionalStr("actor"), p.OptionalStr("approval"))),
        ProtocolMethods.LearningLessonReject => View(service.Reject(p.Str("projectId"), p.Str("lessonId"), p.OptionalStr("actor"), p.OptionalStr("note"))),
        ProtocolMethods.LearningLessonGet => View(service.Get(p.Str("projectId"), p.Str("lessonId"))),
        ProtocolMethods.LearningLessonList => new JsonObject
        {
            ["lessons"] = IntegrationJson.Node(service.List(p.Str("projectId"), p.OptionalStr("state"), p.OptionalStr("layer"), p.OptionalStr("taskId"))),
            ["layers"] = IntegrationJson.Node(LessonLayers.All)
        },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static LessonProposal Proposal(RequestParams p) => new(
        p.Str("projectId"), p.Str("layer"), p.Str("title"), p.Str("problem"), p.Str("improvement"), Targets(p), Knowledge(p),
        p.OptionalStr("originKind") ?? LessonOriginKinds.Manual, p.OptionalStr("taskId"), p.OptionalStr("decisionId"), p.OptionalInt("iteration"),
        Evidence(p), p.OptionalStr("actor"));

    private static List<LessonTarget> Targets(RequestParams p)
    {
        var list = new List<LessonTarget>();
        if (p.Values?["targets"] is not { } node) return list;
        if (node is not JsonArray array) throw new ParamException("'targets' precisa ser uma lista de objetos.");
        if (array.Count > LearningLimits.MaxEvidences) throw new ParamException($"'targets' passa de {LearningLimits.MaxEvidences} itens.");
        foreach (var item in array)
        {
            if (item is not JsonObject obj) throw new ParamException("'targets' só aceita objetos.");
            list.Add(new LessonTarget(Text(obj, "kind"), Text(obj, "ref")));
        }
        return list;
    }

    private static KnowledgePayload? Knowledge(RequestParams p)
    {
        if (p.Values?["knowledge"] is not { } node) return null;
        if (node is not JsonObject obj) throw new ParamException("'knowledge' precisa ser um objeto.");
        var anchors = new List<string>();
        if (obj["anchors"] is { } raw)
        {
            if (raw is not JsonArray array) throw new ParamException("'knowledge.anchors' precisa ser uma lista de textos.");
            foreach (var item in array)
                anchors.Add(item is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text)
                    ? text : throw new ParamException("'knowledge.anchors' precisa ser uma lista de textos."));
        }
        return new KnowledgePayload(Text(obj, "kind"), Text(obj, "text"), anchors);
    }

    private static List<DivergenceRef> Evidence(RequestParams p)
    {
        var list = new List<DivergenceRef>();
        if (p.Values?["evidence"] is not { } node) return list;
        if (node is not JsonArray array) throw new ParamException("'evidence' precisa ser uma lista de objetos.");
        if (array.Count > LearningLimits.MaxEvidences) throw new ParamException($"'evidence' passa de {LearningLimits.MaxEvidences} itens.");
        foreach (var item in array)
        {
            if (item is not JsonObject obj) throw new ParamException("'evidence' só aceita objetos.");
            list.Add(new DivergenceRef(Text(obj, "kind"), Text(obj, "ref"), obj["note"] is JsonValue note && note.TryGetValue<string>(out var text) ? text : ""));
        }
        return list;
    }

    private static string Text(JsonObject obj, string name) =>
        obj[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text)
            ? text : throw new ParamException($"'{name}' é obrigatório em cada item.");

    private static JsonObject View(LessonView view) => new() { ["lesson"] = IntegrationJson.Node(view) };

    private static JsonObject Outcome(LessonOutcome outcome) => new() { ["lesson"] = IntegrationJson.Node(outcome.View), ["created"] = outcome.Created };
}
