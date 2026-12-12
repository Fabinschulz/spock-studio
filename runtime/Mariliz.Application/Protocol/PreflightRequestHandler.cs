using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Preflight;

namespace Mariliz.Application.Protocol;

// Só leitura: nenhuma conferência escreve em provedor, e a resposta não leva credencial nem texto do provedor.
internal sealed class PreflightRequestHandler(PreflightService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Preflight;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.IntegrationPreflight => new JsonObject
        {
            ["preflight"] = IntegrationJson.Node(await service.CheckAsync(p.Str("projectId"), Purposes(p), p.OptionalStr("key"), ct))
        },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    // `purpose` é um propósito só; `purposes` é a lista. Um propósito que não existe é recusado, não ignorado.
    private static IReadOnlyList<string> Purposes(RequestParams p)
    {
        var purposes = p.Has("purposes") ? p.StringList("purposes") : p.OptionalStr("purpose") is { } one ? [one] : [];
        if (purposes.Count == 0) throw new ParamException("Informe 'purpose' (ou a lista 'purposes').");
        if (purposes.Count > PreflightPurposes.All.Count) throw new ParamException("Há propósitos demais.");
        if (purposes.FirstOrDefault(purpose => !PreflightPurposes.All.Contains(purpose)) is not null)
            throw new ParamException($"Os propósitos são: {string.Join(", ", PreflightPurposes.All)}.");
        return purposes;
    }
}
