namespace Mariliz.Application.Mcp;

// As ferramentas que todo servidor MCP do Spock oferece, na ordem em que a tela de Agentes as mostra. As de nuvem por leitura
// (aws_*, azure_*, gcp_*) dependem do que o projeto liberou e por isso ficam de fora: cloud_connections diz quais existem.
public static class McpCatalog
{
    public static IReadOnlyList<McpToolInfo> Fixed { get; } =
    [
        .. ProjectContextTools.Catalog,
        KnowledgeProposeTool.Info,
        ContextDeliveriesTool.Info,
        HarnessRulesTool.Info,
        QualityStateTools.Architecture, QualityStateTools.Evals,
        ReviewHistoryTool.Info,
        SystemQualityTools.Assessments, SystemQualityTools.Security,
        ArchitectureAssessmentTools.Prepare, ArchitectureAssessmentTools.Check,
        AssessmentPlanTools.Prepare, AssessmentPlanTools.Check,
        ParityScenarioTools.Prepare, ParityScenarioTools.Check,
        ModernizationPlanTools.Prepare, ModernizationPlanTools.Check,
        ProjectDesignTools.Prepare, ProjectDesignTools.Check,
        ProjectScaffoldTools.Prepare, ProjectScaffoldTools.Check,
        DesignThemeTools.Read,
        WorkItemContextTool.Info,
        WorkItemsTool.Info,
        ReviewChangesTool.Info,
        DeliveryCheckTool.Info,
        CloudMcpTools.Connections,
        IacMcpTools.Status, IacMcpTools.Validate, IacMcpTools.PlanSummary, IacMcpTools.History, IacMcpTools.Drift, IacMcpTools.State,
        IacMcpTools.Blueprint, IacMcpTools.Prepare,
        GitChangesTool.Info,
        PullRequestStatusTool.Info,
        TaskCycleTools.Status, TaskCycleTools.Register,
        TaskProgressTool.Info,
        RunChecksTool.Info
    ];
}
