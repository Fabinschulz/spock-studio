using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Assessment.Package;

namespace Mariliz.Application.Protocol;

// O pacote de uma avaliação e o comentário sobre uma evidência. Só a interface chama: salvar na pasta Downloads da pessoa e escrever o
// comentário são decisões dela, e nenhum destes métodos entra no catálogo do Boot nem no MCP.
internal sealed class QualityPackageRequestHandler(AssessmentPackageService package, EvidenceCommentService comments) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.QualityPackage;

    public Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(method switch
    {
        ProtocolMethods.QualityPackagePreview => new JsonObject { ["package"] = IntegrationJson.Node(package.Preview(p.Str("projectId"), p.Str("assessmentId"))) },
        // O aviso de ambiente que não é local é um campo explícito: só um `true` vindo da tela libera o pacote.
        ProtocolMethods.QualityPackageExport => new JsonObject
        {
            ["package"] = IntegrationJson.Node(package.Export(p.Str("projectId"), p.Str("assessmentId"), p.Flag("acknowledgeNonLocal")))
        },
        ProtocolMethods.QualityEvidenceComments => new JsonObject { ["comments"] = IntegrationJson.Node(comments.List(p.Str("projectId"), p.Str("assessmentId"))) },
        ProtocolMethods.QualityEvidenceCommentSet => CommentSet(p),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    });

    private JsonObject CommentSet(RequestParams p)
    {
        var set = comments.Set(p.Str("projectId"), p.Str("assessmentId"), p.Str("scenarioId"), p.OptionalInt("stepIndex") is >= 0 and var step ? step : throw new ParamException("'stepIndex' é obrigatório."),
            // Texto vazio tira o comentário do passo: é o único campo que pode vir sem conteúdo.
            p.OptionalStr("text") ?? "");
        return new JsonObject { ["comments"] = IntegrationJson.Node(set.Comments), ["redacted"] = set.Redacted };
    }
}
