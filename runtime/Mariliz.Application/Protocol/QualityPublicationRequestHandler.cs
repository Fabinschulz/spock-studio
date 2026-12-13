using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Assessment.Publication;

namespace Mariliz.Application.Protocol;

// Publicar o resultado de uma avaliação no Jira. Só a interface chama: a prévia e a confirmação são da pessoa, e nenhum destes métodos entra
// no catálogo do Boot nem no MCP (as IDEs montam o conector sem transporte de escrita e não alcançam este caminho).
internal sealed class QualityPublicationRequestHandler(AssessmentPublicationService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.QualityPublication;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.QualityPublicationTargets => new JsonObject { ["targets"] = IntegrationJson.Node(service.Targets(p.Str("projectId"))) },
        ProtocolMethods.QualityPublicationPreview => new JsonObject
        {
            ["publication"] = IntegrationJson.Node(service.Preview(p.Str("projectId"), p.Str("assessmentId"), ReadOptions(p)))
        },
        // A confirmação é um campo explícito: só um `true` vindo da tela, ao lado do hash da prévia que ela mostrou, deixa o envio sair.
        ProtocolMethods.QualityPublicationConfirm => new JsonObject
        {
            ["publication"] = IntegrationJson.Node(await service.ConfirmAsync(p.Str("projectId"), p.Str("assessmentId"), p.Str("publicationId"), p.Str("previewHash"), p.Flag("confirm"), ct))
        },
        ProtocolMethods.QualityPublicationList => new JsonObject { ["publications"] = IntegrationJson.Node(service.List(p.Str("projectId"), p.Str("assessmentId"))) },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static PublicationOptions ReadOptions(RequestParams p) =>
        new(p.Str("integrationId"), p.OptionalStr("taskKey"), p.Flag("summary"), p.StringList("defectScenarioIds"), p.OptionalStr("issueType") ?? "", p.StringList("imageFiles"));
}
