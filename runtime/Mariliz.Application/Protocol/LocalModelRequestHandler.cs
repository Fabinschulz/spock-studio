using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Models.Local;

namespace Mariliz.Application.Protocol;

internal sealed class LocalModelRequestHandler(LocalModelService models) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.LocalModel;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct)
    {
        var status = method switch
        {
            ProtocolMethods.LocalModelStatus => await models.StatusAsync(ct),
            ProtocolMethods.LocalModelPull => await models.StartPullAsync(p.Str("model"), ct),
            ProtocolMethods.LocalModelCancel => await models.CancelPullAsync(p.Str("model"), ct),
            ProtocolMethods.LocalModelRemove => await models.RemoveAsync(p.Str("model"), ct),
            // Sem "model", ou nulo, a pessoa deixou de usar o modelo local.
            ProtocolMethods.LocalModelActivate => await models.ActivateAsync(p.OptionalStr("model"), ct),
            ProtocolMethods.LocalModelSetAiProfile => await models.SetAiProfileAsync(p.Str("profile"), ct),
            _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
        };
        return IntegrationJson.Node(status)!.AsObject();
    }
}
