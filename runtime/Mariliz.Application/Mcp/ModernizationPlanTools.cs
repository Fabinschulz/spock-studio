using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Compatibility;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Mcp;

// No modo Sessão: o agente propõe o plano a partir da avaliação, grava no projeto e confere aqui. As aprovações
// vêm da pasta de dados do Spock, onde só a pessoa as registra pela tela; daqui o agente só as lê.
public sealed class ModernizationPlanTools(Func<WorkspaceAuthorizer> workspaces, IProjectFilesFactory files, string workingDirectory,
    IReadOnlySet<string> scope, IModernizationApprovalStore approvals, IAuditLog? audit = null, IClock? clock = null, ReleaseCatalog? catalog = null)
{
    public const string PrepareTool = "spock_modernization_plan_prepare";
    public const string CheckTool = "spock_modernization_plan_check";
    private const int MaxArgument = 200;

    private static readonly JsonObject ProjectOnly = new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["project"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "Nome ou id do projeto, como em spock_list_projects. Sem ele, vale o projeto da pasta atual."
            }
        },
        ["additionalProperties"] = false
    };

    public static readonly McpToolInfo Prepare = new(
        PrepareTool, "Preparar o plano de modernização",
        "Para o agente propor a modernização do projeto sem que o Spock chame modelo: devolve as divergências da avaliação de " +
        "arquitetura (D1, D2...), as versões desatualizadas com o caminho de saltos (V1, V2...), o formato do plano e onde gravá-lo. " +
        "Passos estruturais exigem a avaliação de spock_architecture_assessment_prepare; saltos de versão, não. Só leitura.",
        ProjectOnly.DeepClone().AsObject(),
        OutputSchema: SessionToolSchemas.ModernizationPlanPrepare());

    public static readonly McpToolInfo Check = new(
        CheckTool, "Conferir o plano de modernização",
        "Confere o plano que o agente gravou (caracterização, passos reversíveis e verificáveis, reescrita só declarada e com " +
        "custo, risco e convivência) e diz quais passos a pessoa aprovou no Spock. Só leitura.",
        ProjectOnly.DeepClone().AsObject(),
        OutputSchema: SessionToolSchemas.ModernizationPlanCheck());

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Prepare, PrepareAsync), McpTool.Structured(Check, CheckAsync)];

    private Task<McpReply> PrepareAsync(McpCall call)
    {
        var (project, modernization, root) = Open(call);
        Audit(project.ProjectId, PrepareTool, call.Client, (modernization.Assessment?.Divergences.Count ?? 0) + modernization.Versions.Count);
        var assessment = modernization.Assessment is { Valid: true } valid ? valid : null;
        if (assessment is null && modernization.Versions.Count == 0)
        {
            var reason = $"O plano de modernização parte da avaliação de arquitetura de {project.DisplayName}, e ela " +
                         $"{(modernization.Assessment is null ? "ainda não existe" : "não passa nas verificações")}; nenhuma versão está atrás da recomendada. " +
                         $"Faça a avaliação com {ArchitectureAssessmentTools.PrepareTool} e confira com {ArchitectureAssessmentTools.CheckTool} antes.";
            return Task.FromResult(new McpReply(reason, Prepared(project, modernization, root, assessment, ready: false, reason)));
        }

        var text = new StringBuilder($"Plano de modernização de {project.DisplayName}. O Spock não chama modelo aqui: você propõe, o Spock confere e a pessoa aprova cada passo.\n");
        if (assessment is null)
            text.Append($"\nSem avaliação de arquitetura válida: o plano pode ter só saltos de versão. Passos estruturais pedem antes {ArchitectureAssessmentTools.PrepareTool}.\n");
        else
        {
            if (assessment.Summary is not null) text.Append($"\n## Avaliação de arquitetura\n\n{assessment.Summary}\n");
            text.Append("\n## Divergências (cite pelo id)\n\n");
            foreach (var divergence in assessment.Divergences)
            {
                text.Append($"- {divergence.Id} [{divergence.Classification}] {divergence.Title}: {divergence.Description}\n");
                text.Append($"  Arquivos: {string.Join(", ", divergence.Files)}. Recomendação da avaliação: {divergence.Recommendation}\n");
            }
            if (assessment.Conventions.Count > 0)
            {
                text.Append("\n## Convenções do projeto (o plano preserva)\n\n");
                foreach (var convention in assessment.Conventions) text.Append($"- {convention.Title}\n");
            }
        }
        AppendVersions(text, modernization.Versions);
        var guide = ModernizationPlanGuide.For(FullPath(root, modernization.PlanPath));
        text.Append("\n## Como planejar\n\n").Append(guide);
        if (modernization.Plan is { } plan)
        {
            text.Append($"\nJá existe um plano ({Status(plan)}). Gravar de novo o substitui; passo que mudar perde a aprovação.");
            AppendDecisions(text, modernization);
        }
        return Task.FromResult(new McpReply(text.ToString(), Prepared(project, modernization, root, assessment, ready: true, guide)));
    }

    private static JsonObject Prepared(AuthorizedProject project, ProjectModernization modernization, string root, ArchitectureAssessment? valid, bool ready, string guide) => new()
    {
        ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["ready"] = ready,
        ["assessment"] = valid is not null ? "valid" : modernization.Assessment is null ? "missing" : "invalid",
        ["summary"] = valid?.Summary,
        ["divergences"] = new JsonArray((valid?.Divergences ?? []).Select(divergence => (JsonNode)new JsonObject
        {
            ["id"] = divergence.Id, ["classification"] = divergence.Classification, ["title"] = divergence.Title,
            ["description"] = divergence.Description, ["files"] = McpSchema.StringArray(divergence.Files), ["recommendation"] = divergence.Recommendation
        }).ToArray()),
        ["conventions"] = McpSchema.StringArray((valid?.Conventions ?? []).Select(convention => convention.Title)),
        ["versions"] = new JsonArray(modernization.Versions.Select(finding => (JsonNode)new JsonObject
        {
            ["id"] = finding.Id, ["root"] = finding.Root is "" or "." ? "raiz" : finding.Root, ["name"] = finding.Name, ["version"] = finding.Version,
            ["cycle"] = finding.Cycle, ["status"] = finding.Status, ["statusLabel"] = finding.StatusLabel, ["eol"] = finding.Eol, ["target"] = finding.Target,
            ["hops"] = new JsonArray(finding.Hops.Select(hop => (JsonNode)new JsonObject { ["from"] = hop.From, ["to"] = hop.To, ["guide"] = hop.Guide }).ToArray())
        }).ToArray()),
        ["planPath"] = FullPath(root, modernization.PlanPath),
        ["existingPlan"] = modernization.Plan is { } plan ? new JsonObject { ["valid"] = plan.Valid, ["steps"] = plan.Steps.Count } : null,
        ["decisions"] = Decisions(modernization),
        ["guide"] = guide
    };

    private static JsonArray Decisions(ProjectModernization modernization) =>
        new(modernization.Steps.Select(state => (JsonNode)new JsonObject { ["stepId"] = state.StepId, ["status"] = state.Status }).ToArray());

    // Os saltos vêm prontos: o agente não escolhe a linha de destino, só planeja cada trecho com o que a página oficial diz.
    private static void AppendVersions(StringBuilder text, IReadOnlyList<VersionFinding> versions)
    {
        if (versions.Count == 0) return;
        text.Append("\n## Versões atrás da recomendada (cite pelo id em upgrade.finding)\n\n");
        foreach (var finding in versions)
        {
            var root = finding.Root is "" or "." ? "raiz" : finding.Root;
            text.Append($"- {finding.Id} {root}: {finding.Name} {finding.Version ?? finding.Cycle} ({finding.StatusLabel}{(finding.Eol is null ? "" : $", fim do suporte {finding.Eol}")}). ");
            text.Append($"Recomendada: {finding.Target}. Caminho: {finding.Cycle} → {string.Join(" → ", finding.Hops.Select(hop => hop.To))}\n");
            foreach (var hop in finding.Hops)
                text.Append($"  {hop.From} → {hop.To}: {hop.Guide ?? "sem página conhecida pelo Spock; cite a da fonte oficial (https)"}\n");
        }
    }
    private Task<McpReply> CheckAsync(McpCall call)
    {
        var (project, modernization, root) = Open(call);
        var plan = modernization.Plan;
        Audit(project.ProjectId, CheckTool, call.Client, plan?.Steps.Count ?? 0);
        var path = FullPath(root, modernization.PlanPath);
        if (plan is null)
            return Task.FromResult(new McpReply($"Nenhum plano gravado em {path}. Grave o arquivo no formato de {PrepareTool} e chame de novo.", new JsonObject
            {
                ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["found"] = false, ["path"] = path, ["valid"] = false, ["checks"] = null,
                ["failedChecks"] = new JsonArray(), ["steps"] = 0, ["decisions"] = new JsonArray(), ["approvedSteps"] = new JsonArray()
            }));

        var text = new StringBuilder($"Plano de modernização de {project.DisplayName}: {Status(plan)}.");
        foreach (var check in plan.Checks.Where(check => !check.Passed))
            text.Append($"\n- {check.Description}{(check.Detail is null ? "" : $" ({check.Detail})")}");
        JsonObject Structured(IReadOnlyList<string> executable) => new()
        {
            ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["found"] = true, ["path"] = path, ["valid"] = plan.Valid,
            ["checks"] = new JsonObject { ["passed"] = plan.Checks.Count(check => check.Passed), ["total"] = plan.Checks.Count },
            ["failedChecks"] = new JsonArray(plan.Checks.Where(check => !check.Passed).Select(check => (JsonNode)new JsonObject
            {
                ["scope"] = null, ["description"] = check.Description, ["detail"] = check.Detail
            }).ToArray()),
            ["steps"] = plan.Steps.Count, ["decisions"] = plan.Valid ? Decisions(modernization) : new JsonArray(), ["approvedSteps"] = McpSchema.StringArray(executable)
        };
        if (!plan.Valid) return Task.FromResult(new McpReply(text.Append("\nCorrija o arquivo e confira de novo.").ToString(), Structured([])));

        AppendDecisions(text, modernization);
        // O passo que a pessoa concluiu continua aprovado, mas já foi entregue: não volta para a lista do que executar.
        var approved = modernization.Steps.Where(state => state.Status == ModernizationStepStatuses.Approved && state.Completion is null).Select(state => state.StepId).ToList();
        text.Append(approved.Count > 0 ? $"\nPode executar, em ordem e rodando a verificação de cada um, só: {string.Join(", ", approved)}."
            : modernization.Steps.Any(state => state.Completion is not null)
                ? "\nNenhum passo aprovado por executar: os aprovados já foram concluídos pela pessoa. Não execute nada antes de ela aprovar outro passo."
                : "\nNenhum passo aprovado ainda: a pessoa aprova cada passo no Spock, página Arquitetura. Não execute nada antes.");
        return Task.FromResult(new McpReply(text.ToString(), Structured(approved)));
    }

    private static void AppendDecisions(StringBuilder text, ProjectModernization modernization)
    {
        if (modernization.Steps.Count == 0) return;
        text.Append("\nDecisões da pessoa por passo:");
        foreach (var state in modernization.Steps) text.Append($"\n- {state.StepId}: {(state.Completion is null ? Label(state.Status) : "aprovado e concluído pela pessoa")}");
    }

    private static string Label(string status) => status switch
    {
        ModernizationStepStatuses.Approved => "aprovado",
        ModernizationStepStatuses.Rejected => "recusado",
        ModernizationStepStatuses.Changed => "mudou depois da decisão; precisa de nova aprovação",
        _ => "aguardando a pessoa"
    };

    private static string Status(ModernizationPlan plan)
    {
        var failed = plan.Checks.Count(check => !check.Passed);
        return failed == 0 ? $"passa nas {plan.Checks.Count} verificações, {plan.Steps.Count} passo(s)" : $"{failed} de {plan.Checks.Count} verificações falhando";
    }

    // Caminho completo: a sessão do agente pode estar aberta em outra pasta, e um caminho relativo iria parar lá.
    private static string FullPath(string root, string relative) => Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));

    private (AuthorizedProject Project, ProjectModernization Modernization, string Root) Open(McpCall call)
    {
        var authorizer = workspaces();
        var project = new McpProjectResolver(authorizer, workingDirectory, scope).Resolve(McpArguments.Text(call.Arguments, "project", MaxArgument));
        if (!authorizer.TryGetRoot(project.ProjectId, out var root)) throw new McpToolException("O projeto não está autorizado no Spock.", McpErrorCodes.ProjectNotAuthorized);
        var modernization = ModernizationService.Read(project.ProjectId, files.Open(root), clock?.UtcNow ?? DateTimeOffset.UtcNow, approvals.List(project.ProjectId), catalog);
        return (project, modernization, root);
    }

    private void Audit(string projectId, string tool, string? client, int items)
    {
        if (audit is null) return;
        var detail = new JsonObject { ["projectId"] = projectId, ["tool"] = tool, ["items"] = items, ["paths"] = new JsonArray(), ["files"] = 0 };
        if (client is not null) detail["client"] = client;
        audit.Record(ProjectContextTools.ReadAction, detail);
    }
}
