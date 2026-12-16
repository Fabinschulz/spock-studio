using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Execution;
using Mariliz.Application.Management;
using Mariliz.Application.Management.Assistant;
using Mariliz.Application.Management.Investigation;

namespace Mariliz.Application.Protocol;

internal sealed class ManagementRequestHandler(ManagementService service, ManagementAssistant? assistant, ReportService? report = null, InvestigationService? investigation = null,
    PortfolioAssistant? portfolioAssistant = null) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Management;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.ManagementEvidence => IntegrationJson.Node(Assistant().Evidence(p.Str("projectId")))!.AsObject(),
        ProtocolMethods.ManagementAsk => IntegrationJson.Node(await Assistant().AskAsync(p.Str("projectId"), p.Str("question"), ct))!.AsObject(),
        ProtocolMethods.ManagementInvestigate => IntegrationJson.Node(await Investigation().InvestigateAsync(p.Str("projectId"), p.Str("question"), ct))!.AsObject(),
        ProtocolMethods.ManagementPortfolioEvidence => IntegrationJson.Node(Portfolio().Evidence(p.StringList("projectIds")))!.AsObject(),
        ProtocolMethods.ManagementPortfolioAsk => IntegrationJson.Node(await Portfolio().AskAsync(p.Str("question"), p.StringList("projectIds"), ct))!.AsObject(),
        ProtocolMethods.ManagementPortfolio => IntegrationJson.Node(service.Portfolio())!.AsObject(),
        ProtocolMethods.ManagementMetrics => IntegrationJson.Node(service.Metrics(p.Str("projectId"), p.OptionalInt("weeks")))!.AsObject(),
        ProtocolMethods.ManagementForecast => IntegrationJson.Node(service.Forecast(p.Str("projectId")))!.AsObject(),
        ProtocolMethods.ManagementReport => IntegrationJson.Node(Report().Build(p.Str("projectId"), p.OptionalInt("weeks")))!.AsObject(),
        ProtocolMethods.ManagementRiskHistory => IntegrationJson.Node(service.RiskHistory(p.Str("projectId")))!.AsObject(),
        ProtocolMethods.ManagementMilestones => IntegrationJson.Node(service.Milestones(p.Str("projectId")))!.AsObject(),
        ProtocolMethods.ManagementWorkItems => IntegrationJson.Node(service.OpenItems(p.Str("projectId"), p.OptionalInt("limit"),
            p.StringList("assignee").Contains(ProjectOpenItems.MineValue, StringComparer.Ordinal)))!.AsObject(),
        ProtocolMethods.ManagementTaskDelivery => IntegrationJson.Node(service.TaskDelivery(p.Str("projectId"), p.OptionalStr("key"), p.OptionalStr("branch")))!.AsObject(),
        ProtocolMethods.ManagementRisks =>IntegrationJson.Node(service.Risks(p.Str("projectId")))!.AsObject(),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private ReportService Report() =>
        report ?? throw new EngineException("REPORT_UNAVAILABLE", "O relatório não está disponível nesta sessão do motor.");

    private PortfolioAssistant Portfolio() =>
        portfolioAssistant ?? throw new EngineException("MODEL_NOT_CONFIGURED", "O assistente não está disponível nesta sessão do motor.");

    private InvestigationService Investigation() =>
        investigation ?? throw new EngineException("INVESTIGATION_UNAVAILABLE", "A investigação não está disponível nesta sessão do motor.");

    private ManagementAssistant Assistant() =>
        assistant ?? throw new EngineException("MODEL_NOT_CONFIGURED", "O assistente não está disponível nesta sessão do motor.");
}
