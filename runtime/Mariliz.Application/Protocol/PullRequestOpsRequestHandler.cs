using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.PullRequestOps;

namespace Mariliz.Application.Protocol;

/// <summary>
/// As operações de escrita no pull request, sempre em duas etapas: preparar (o motor confere as pré-condições e devolve exatamente o que será enviado, com
/// uma confirmação de uso único) e confirmar. Só a interface chama: nenhum destes métodos entra no MCP nem no Boot, porque escrever no provedor Git é
/// ação da pessoa. Aprovar a avaliação do Spock (pipeline.decision.approve) não aprova o PR nem mescla, e o inverso também vale.
/// </summary>
internal sealed class PullRequestOpsRequestHandler(PullRequestOpsService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.PullRequestWrite;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.ManagementPullRequestPrepare => new JsonObject
        {
            ["proposal"] = IntegrationJson.Node(await service.PrepareAsync(Prepare(p), ct))
        },
        ProtocolMethods.ManagementPullRequestConfirm => new JsonObject
        {
            ["result"] = IntegrationJson.Node(await service.ConfirmAsync(Confirm(p), ct))
        },
        ProtocolMethods.ManagementPullRequestCancel => new JsonObject
        {
            ["revoked"] = service.Cancel(p.Str("projectId"), p.Str("confirmationId"))
        },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static PrPrepareRequest Prepare(RequestParams p) => new(
        p.Str("projectId"), p.Str("action"), p.OptionalStr("integrationId"), p.OptionalStr("taskId"), Number(p), p.OptionalStr("head"), p.OptionalStr("base"),
        p.OptionalStr("title"), p.OptionalStr("body"), p.OptionalFlag("draft"), p.OptionalStr("mergeMethod"), p.OptionalStr("actor"));

    private static PrConfirmRequest Confirm(RequestParams p) => new(
        p.Str("projectId"), p.Str("confirmationId"), p.Str("action"), Number(p), p.Str("contentHash"), p.OptionalStr("actor"));

    private static int? Number(RequestParams p) =>
        p.OptionalInt("number") is { } number ? (number >= 1 ? number : throw new ParamException("'number' precisa ser um inteiro a partir de 1.")) : null;
}
