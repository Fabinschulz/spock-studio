using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Assessment.Data;

namespace Mariliz.Application.Protocol;

internal sealed class QualityDataRequestHandler(TestDataService data, AssessmentExecutionService execution) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.QualityData;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.QualityDataGet => Wrap(data.View(p.Str("projectId"), p.Str("assessmentId"))),
        ProtocolMethods.QualityDataTargetSet => Wrap(data.SetTarget(p.Str("projectId"), p.Str("assessmentId"), p.Str("connectionId"), p.Flag("markedAsTest"), p.Str("isolation"), p.OptionalStr("note"))),
        ProtocolMethods.QualityDataTargetClear => Wrap(data.ClearTarget(p.Str("projectId"), p.Str("assessmentId"))),
        ProtocolMethods.QualityDataCredentialsSet => Wrap(data.SetWriteCredentials(p.Str("projectId"), p.Str("assessmentId"), p.Str("username"), p.Str("password"))),
        ProtocolMethods.QualityDataCredentialsDiscard => Wrap(data.DiscardWriteCredentials(p.Str("projectId"), p.Str("assessmentId"))),
        ProtocolMethods.QualityDataSchema => new JsonObject { ["schema"] = IntegrationJson.Node(await data.SchemaAsync(p.Str("projectId"), p.Str("assessmentId"), ct)) },
        ProtocolMethods.QualityDataPlanSet => await SetPlan(p, ct),
        ProtocolMethods.QualityDataPlanClear => Wrap(data.ClearPlan(p.Str("projectId"), p.Str("assessmentId"))),
        ProtocolMethods.QualityDataCleanup => await Cleanup(p, ct),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    // Um plano que o motor não aceita volta com os problemas, e não como erro: quem escreveu o plano precisa vê-los todos.
    private async Task<JsonObject> SetPlan(RequestParams p, CancellationToken ct)
    {
        var submission = await data.SetPlanAsync(p.Str("projectId"), p.Str("assessmentId"), p.Object("plan"), ct);
        return new JsonObject
        {
            ["accepted"] = submission.Accepted,
            ["plan"] = IntegrationJson.Node(submission.Stored),
            ["problems"] = IntegrationJson.Node(submission.Problems)
        };
    }

    // A limpeza muda o que o relatório da última execução diz: ele é refeito do inventário de agora.
    private async Task<JsonObject> Cleanup(RequestParams p, CancellationToken ct)
    {
        var projectId = p.Str("projectId");
        var assessmentId = p.Str("assessmentId");
        var view = await data.CleanNowAsync(projectId, assessmentId, ct);
        execution.RefreshReport(projectId, assessmentId);
        return Wrap(view);
    }

    // O estado da credencial de escrita diz só se existe e até quando: o usuário e a senha nunca voltam numa resposta.
    private static JsonObject Wrap(DataView view) => new() { ["data"] = IntegrationJson.Node(view) };
}
