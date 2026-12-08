using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Assessment;

namespace Mariliz.Application.Protocol;

internal sealed class QualityAssessmentRequestHandler(QualityAssessmentService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.QualityAssessment;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.QualityAssessmentCreate => Wrap(await service.CreateAsync(p.Str("projectId"), ReadEnvironment(p), ct)),
        ProtocolMethods.QualityAssessmentCheck => Wrap(await service.RecheckAsync(p.Str("projectId"), p.Str("assessmentId"), ct)),
        ProtocolMethods.QualityAssessmentList => new JsonObject
        {
            ["assessments"] = new JsonArray([.. service.List(p.Str("projectId"), p.OptionalInt("limit") ?? QualityAssessmentService.MaxStored).Select(Summary)])
        },
        ProtocolMethods.QualityAssessmentDetail => Wrap(service.Detail(p.Str("projectId"), p.Str("assessmentId"))),
        ProtocolMethods.QualityAssessmentCredentialsSet => Wrap(service.SetCredentials(p.Str("projectId"), p.Str("assessmentId"), p.Str("username"), p.Str("password"))),
        ProtocolMethods.QualityAssessmentCredentialsDiscard => Wrap(service.DiscardCredentials(p.Str("projectId"), p.Str("assessmentId"))),
        ProtocolMethods.QualityAssessmentCancel => Wrap(service.Cancel(p.Str("projectId"), p.Str("assessmentId"))),
        ProtocolMethods.QualityAssessmentRemove => Remove(p),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static EnvironmentInput ReadEnvironment(RequestParams p)
    {
        if (p.Object("environment") is not { } node) throw new ParamException("'environment' precisa ser um objeto com kind e baseUrl.");
        var fields = new RequestParams(node);
        return new EnvironmentInput(fields.Str("kind"), fields.Str("baseUrl"), fields.StringList("allowedOrigins"), fields.StringList("readOnlyOrigins"), fields.Flag("allowPrivateNetwork"));
    }

    private JsonObject Remove(RequestParams p)
    {
        service.Remove(p.Str("projectId"), p.Str("assessmentId"));
        return new JsonObject { ["removed"] = true };
    }

    // O estado das credenciais diz só se existem e até quando: o usuário e a senha nunca voltam numa resposta.
    private static JsonObject Wrap(AssessmentView view) => new()
    {
        ["assessment"] = IntegrationJson.Node(view.Assessment),
        ["credentials"] = IntegrationJson.Node(view.Credentials)
    };

    private static JsonNode? Summary(AssessmentRecord record) => IntegrationJson.Node(new
    {
        record.Id,
        record.CreatedAt,
        record.UpdatedAt,
        record.State,
        record.Environment.Kind,
        record.Environment.BaseUrl,
        Environment = record.Stages.First(stage => stage.Name == StageNames.Environment).State,
        Problem = record.Check.ProblemCode
    });
}
