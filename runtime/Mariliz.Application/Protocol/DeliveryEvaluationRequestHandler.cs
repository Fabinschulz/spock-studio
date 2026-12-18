using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Delivery;

namespace Mariliz.Application.Protocol;

// Só leitura: não roda revisão, modelo, build nem testes. O plano e os critérios vêm do pedido; o motor não os inventa.
internal sealed class DeliveryEvaluationRequestHandler(DeliveryEvaluationService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.QualityDelivery;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.QualityDeliveryEvaluate => new JsonObject { ["evaluation"] = IntegrationJson.Node(await service.EvaluateAsync(Read(p), ct)) },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static DeliveryRequest Read(RequestParams p)
    {
        string? integrationId = null;
        string? key = null;
        if (p.Has("item"))
        {
            if (p.Values?["item"] is not JsonObject node) throw new ParamException("'item' precisa ser um objeto com integrationId e key.");
            var fields = new RequestParams(node);
            integrationId = fields.Str("integrationId");
            key = fields.Str("key");
        }
        var criteria = p.Has("criteria") ? p.StringList("criteria") : null;
        var story = p.OptionalStr("story");
        if (story is not null && BacklogStories.NormalizeId(story) is null) throw new ParamException("'story' precisa ser o id de uma história do backlog, como US-16.");
        return new DeliveryRequest(p.Str("projectId"), p.OptionalStr("reviewId"), integrationId, key, criteria, ReadPlan(p), story is null ? null : BacklogStories.NormalizeId(story));
    }

    private static DeliveryPlan? ReadPlan(RequestParams p)
    {
        if (!p.Has("plan")) return null;
        if (p.Values?["plan"] is not JsonObject node) throw new ParamException("'plan' precisa ser um objeto com os passos.");
        var plan = new RequestParams(node);
        if (node["steps"] is not JsonArray steps) throw new ParamException("'plan.steps' precisa ser uma lista de passos.");
        var list = new List<DeliveryPlanStep>();
        foreach (var item in steps)
        {
            if (item is not JsonObject stepNode) throw new ParamException("Cada passo de 'plan.steps' precisa ser um objeto com title.");
            var step = new RequestParams(stepNode);
            var title = step.Str("title");
            list.Add(new DeliveryPlanStep(step.OptionalStr("id") ?? "", title, step.Has("paths") ? step.StringList("paths") : []));
        }
        return new DeliveryPlan(plan.OptionalStr("source") ?? "informed", list);
    }
}
