using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Assessment;

namespace Mariliz.Application.Protocol;

internal sealed class QualityAssessmentRequestHandler(QualityAssessmentService service, AssessmentExecutionService execution, AssessmentSurfaceService? surface = null,
    AssessmentPlanProposalService? proposals = null, AssessmentRegressionService? regression = null, AssessmentPanelService? panel = null) : IRequestHandler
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
        ProtocolMethods.QualityAssessmentCancel => Wrap(execution.Cancel(p.Str("projectId"), p.Str("assessmentId"))),
        ProtocolMethods.QualityAssessmentRemove => Remove(p),
        ProtocolMethods.QualityAssessmentPlanSet => SetPlan(p),
        ProtocolMethods.QualityAssessmentPlanGet => new JsonObject
        {
            ["plan"] = IntegrationJson.Node(execution.GetPlan(p.Str("projectId"), p.Str("assessmentId"))),
            ["versions"] = IntegrationJson.Node(execution.GetPlanVersions(p.Str("projectId"), p.Str("assessmentId")))
        },
        ProtocolMethods.QualityAssessmentPlanProposal => new JsonObject
        {
            ["proposal"] = IntegrationJson.Node((proposals ?? throw new EngineException("PLAN_PROPOSAL_UNAVAILABLE", "A leitura do plano gravado no projeto não está disponível nesta sessão.")).Read(p.Str("projectId")))
        },
        ProtocolMethods.QualityAssessmentRun => new JsonObject
        {
            // A aprovação do plano de dados de teste (se há um) vem separada: outra impressão, outra decisão da pessoa.
            ["runId"] = execution.Start(p.Str("projectId"), p.Str("assessmentId"), p.Str("planHash"), p.StringList("confirmedScenarios"),
                p.OptionalStr("dataPlanHash") is { } dataHash ? new Quality.Assessment.Data.DataApproval(dataHash, p.Flag("acceptSharedData")) : null, p.Flag("liveView"), p.OptionalStr("viewport")).RunId
        },
        ProtocolMethods.QualityAssessmentFrame => new JsonObject { ["frame"] = Frame(execution.GetFrame(p.Str("projectId"), p.Str("assessmentId"), p.OptionalInt("afterSeq"))) },
        // Pausar não muda o que se executa nem o que se decide: só segura o passo seguinte. O estado volta junto com a leitura da execução.
        // A imagem sai só do que o resultado registrou, com o hash conferido; o arquivo vem em base64 como o quadro ao vivo.
        ProtocolMethods.QualityAssessmentEvidenceImage => EvidenceImageNode(execution.GetEvidenceImage(p.Str("projectId"), p.Str("assessmentId"), p.Str("file"))),
        ProtocolMethods.QualityAssessmentPause => new JsonObject { ["paused"] = execution.SetPaused(p.Str("projectId"), p.Str("assessmentId"), p.Flag("paused")) },
        ProtocolMethods.QualityAssessmentExecution => new JsonObject
        {
            ["execution"] = IntegrationJson.Node(execution.GetExecution(p.Str("projectId"), p.Str("assessmentId"))),
            ["paused"] = execution.IsPaused(p.Str("projectId"), p.Str("assessmentId"))
        },
        ProtocolMethods.QualityAssessmentReport => new JsonObject { ["report"] = IntegrationJson.Node(execution.GetReport(p.Str("projectId"), p.Str("assessmentId"))) },
        // A cobertura do mapa e o risco entram na mesma resposta; sem o serviço do painel (sessão sem git), o histórico segue inteiro e sem eles.
        ProtocolMethods.QualityAssessmentHistory => new JsonObject
        {
            ["history"] = IntegrationJson.Node(panel is null ? execution.History(p.Str("projectId")) : await panel.WithCoverageAsync(p.Str("projectId"), execution.History(p.Str("projectId")), ct))
        },
        ProtocolMethods.QualityAssessmentMapScan => new JsonObject { ["map"] = IntegrationJson.Node(await Surface().ScanAsync(p.Str("projectId"), p.Str("assessmentId"), ct)) },
        ProtocolMethods.QualityAssessmentMapObserve => new JsonObject { ["map"] = IntegrationJson.Node(await Surface().ObserveAsync(p.Str("projectId"), p.Str("assessmentId"), ct)) },
        ProtocolMethods.QualityAssessmentMapGet => new JsonObject { ["map"] = IntegrationJson.Node(Surface().Get(p.Str("projectId"), p.Str("assessmentId"))) },
        ProtocolMethods.QualityAssessmentRegression => new JsonObject
        {
            ["regression"] = IntegrationJson.Node(await (regression ?? throw new EngineException("REGRESSION_UNAVAILABLE", "A regressão pelo diff não está disponível nesta sessão."))
                .SuggestAsync(p.Str("projectId"), p.Str("assessmentId"), p.OptionalStr("baseRef"), ct))
        },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static JsonObject EvidenceImageNode(EvidenceImage image) => new()
    {
        ["mime"] = image.Mime, ["sha256"] = image.Sha256, ["data"] = Convert.ToBase64String(image.Data)
    };

    private static JsonNode? Frame(LiveFrame? frame) => frame is null ? null : new JsonObject
    {
        ["seq"] = frame.Seq, ["scenarioId"] = frame.ScenarioId, ["scenarioIndex"] = frame.ScenarioIndex, ["stepIndex"] = frame.StepIndex,
        ["stepKind"] = frame.StepKind, ["at"] = frame.At, ["url"] = frame.Url, ["mime"] = "image/jpeg", ["data"] = Convert.ToBase64String(frame.Jpeg)
    };

    private AssessmentSurfaceService Surface() =>
        surface ?? throw new EngineException("SURFACE_UNAVAILABLE", "A leitura de rotas do código não está disponível nesta sessão.");

    private static EnvironmentInput ReadEnvironment(RequestParams p)
    {
        if (p.Object("environment") is not { } node) throw new ParamException("'environment' precisa ser um objeto com kind e baseUrl.");
        var fields = new RequestParams(node);
        return new EnvironmentInput(fields.Str("kind"), fields.Str("baseUrl"), fields.StringList("allowedOrigins"), fields.StringList("readOnlyOrigins"), fields.Flag("allowPrivateNetwork"));
    }

    // Um plano que o motor não aceita volta com os problemas, e não como erro: quem escreveu o plano precisa vê-los todos.
    private JsonObject SetPlan(RequestParams p)
    {
        var submission = execution.SetPlan(p.Str("projectId"), p.Str("assessmentId"), p.Object("plan"));
        return new JsonObject
        {
            ["accepted"] = submission.Accepted,
            ["plan"] = IntegrationJson.Node(submission.Stored),
            ["problems"] = IntegrationJson.Node(submission.Problems)
        };
    }

    private JsonObject Remove(RequestParams p)
    {
        execution.Remove(p.Str("projectId"), p.Str("assessmentId"));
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
