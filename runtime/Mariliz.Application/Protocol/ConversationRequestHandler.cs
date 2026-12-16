using System.Text.Json.Nodes;
using Mariliz.Application.Conversation;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Protocol;

internal sealed class ConversationRequestHandler(ConversationTurnService service, EventRelay? relay = null) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Conversation;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.ConversationTurn => new JsonObject
        {
            ["turn"] = IntegrationJson.Node(await service.TurnAsync(
                new ConversationTurnRequest(p.Str("projectId"), p.Str("text"), ProgressChannel.From(p, relay), p.OptionalStr("sessionId")), ct))
        },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

}
