using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Protocol;

internal sealed class ContextRequestHandler(ContextReviewService? review = null, PromptBriefService? promptBrief = null,
    ContextDeliveryReader? deliveries = null, TaskContextService? taskContext = null, ContextDeliveryEffect? effect = null,
    ContextFocusService? focus = null) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Context;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.ContextReview when review is not null =>
            IntegrationJson.Node(await review.ReviewAsync(p.Str("projectId"), p.Str("goal"), ct))!.AsObject(),
        ProtocolMethods.ContextPromptBrief when promptBrief is not null =>
            PromptBriefService.ToJson(await promptBrief.ComposeAsync(
                p.Str("projectId"),
                p.Str("request"),
                ContextConsumer.App,
                p.OptionalInt("limit") ?? PromptBriefComposer.DefaultLimit,
                ct)),
        ProtocolMethods.ContextDeliveriesList when deliveries is not null => new JsonObject
        {
            ["deliveries"] = new JsonArray(deliveries.List(p.Str("projectId"), p.OptionalInt("limit"))
                .Select(record => (JsonNode)ContextDeliveryReader.ToJson(record)).ToArray())
        },
        ProtocolMethods.ContextDeliveriesGet when deliveries is not null => new JsonObject
        {
            ["delivery"] = ContextDeliveryReader.ToJson(deliveries.Get(p.Str("projectId"), p.Str("deliveryId")))
        },
        ProtocolMethods.ContextDeliveriesEffect when effect is not null => effect.Read(p.Str("projectId")),
        ProtocolMethods.ContextTaskContext when taskContext is not null => TaskContextService.ToJson(await taskContext.ComposeAsync(
            p.Str("projectId"),
            p.OptionalStr("runId"),
            p.OptionalStr("taskKey"),
            p.OptionalStr("goal") ?? "",
            ContextRoles.Parse(p.OptionalStr("role")) ?? throw new ParamException($"'role' é um de: {string.Join(", ", ContextRoles.Names)}."),
            ct)),
        ProtocolMethods.ContextFocus when focus is not null => ContextFocusService.ToJson(p.Str("projectId"),
            await focus.ComposeAsync(p.Str("projectId"), p.Str("kind"), p.Str("target"), ct)),
        ProtocolMethods.ContextReview or ProtocolMethods.ContextPromptBrief or ProtocolMethods.ContextDeliveriesList or ProtocolMethods.ContextDeliveriesGet
            or ProtocolMethods.ContextDeliveriesEffect or ProtocolMethods.ContextTaskContext or ProtocolMethods.ContextFocus =>
            throw new InvalidOperationException($"Método {method} sem serviço nesta sessão."),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };
}
