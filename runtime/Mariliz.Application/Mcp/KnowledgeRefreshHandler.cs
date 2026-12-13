using System.Text.Json.Nodes;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Mcp;

// Atualização do índice pelo Boot da IDE: a mesma preparação do aplicativo, só na pasta de dados do Spock (DD-PB-8).
internal sealed class KnowledgeRefreshHandler(Func<string, CancellationToken, Task<KnowledgeRefresh>> refresh) : IRequestHandler
{
    public IReadOnlyList<string> Methods { get; } = [ProtocolMethods.EngineeringKnowledgeRefresh];

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct)
    {
        if (method != ProtocolMethods.EngineeringKnowledgeRefresh)
            throw new InvalidOperationException($"Método sem tratador: {method}.");
        return IntegrationJson.Node(await refresh(p.Str("projectId"), ct))!.AsObject();
    }
}
