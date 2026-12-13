using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Discovery;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Mcp;

// No modo Sessão: o agente avalia a arquitetura com a análise e as referências do Spock, grava a avaliação no projeto e
// confere aqui. Nada chama modelo nem muda o código; a pessoa lê o resultado na página do projeto.
public sealed class ArchitectureAssessmentTools(Func<WorkspaceAuthorizer> workspaces, IProjectFilesFactory files, string workingDirectory,
    IReadOnlySet<string> scope, IAuditLog? audit = null)
{
    public const string PrepareTool = "spock_architecture_assessment_prepare";
    public const string CheckTool = "spock_architecture_assessment_check";
    private const int MaxArgument = 200;
    private const int MaxReferences = 60;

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
        PrepareTool, "Preparar a avaliação de arquitetura",
        "Para o agente avaliar a arquitetura do projeto sem que o Spock chame modelo: devolve a análise determinística do código " +
        "(camadas, dependências, violações, tamanho e testes), as referências REF-* das stacks do projeto, o formato da avaliação e " +
        "onde gravá-la. Só leitura.",
        ProjectOnly.DeepClone().AsObject(),
        OutputSchema: SessionToolSchemas.ArchitectureAssessmentPrepare());

    public static readonly McpToolInfo Check = new(
        CheckTool, "Conferir a avaliação de arquitetura",
        "Confere a avaliação que o agente gravou no projeto: cada divergência classificada (risk, cost, style), com arquivo que " +
        "existe e apoiada numa REF-* ou num achado da análise. Devolve o que falha. Só leitura.",
        ProjectOnly.DeepClone().AsObject(),
        OutputSchema: SessionToolSchemas.ArchitectureAssessmentCheck());

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Prepare, PrepareAsync), McpTool.Structured(Check, CheckAsync)];

    private Task<McpReply> PrepareAsync(McpCall call)
    {
        var (project, projectFiles, root) = Open(call);
        var report = ArchitectureAnalyzer.Analyze(project.ProjectId, projectFiles, DateTimeOffset.UnixEpoch);
        var stacks = ProjectDiscoverer.Scan(projectFiles).Stacks.Select(stack => stack.Id).Distinct().ToList();
        var references = OrganizationReferences.Patterns.Where(pattern => pattern.AppliesTo(stacks)).ToList();

        var text = new StringBuilder($"Avaliação de arquitetura de {project.DisplayName}. O Spock não chama modelo aqui: você avalia, o Spock confere e a pessoa decide.\n");
        text.Append("\n## Análise do Spock (determinística)\n\n");
        var analysis = ArchitectureAnalysisDocuments.Render(report);
        text.Append(analysis.Length == 0 ? "A análise não achou projeto .NET nem frontend que reconheça; avalie pelo código e pelas referências.\n" : analysis);
        text.Append($"\n## Referências das stacks do projeto ({(stacks.Count == 0 ? "nenhuma stack reconhecida" : string.Join(", ", stacks))})\n\n");
        foreach (var pattern in references.Take(MaxReferences))
            text.Append($"- {pattern.Id} · {pattern.Title} ({pattern.Section})\n");
        if (references.Count > MaxReferences) text.Append($"- e mais {references.Count - MaxReferences}; filtre com spock_architecture_reference.\n");
        if (references.Count == 0) text.Append("Nenhuma referência da pasta Organização vale para estas stacks; apoie cada divergência num achado da análise.\n");
        var guide = ArchitectureAssessmentGuide.For(FullPath(root, projectFiles));
        text.Append("\n## Como avaliar\n\n").Append(guide);
        var existing = ArchitectureAssessments.Read(projectFiles, report);
        if (existing is not null)
            text.Append($"\nJá existe uma avaliação ({Status(existing)}). Gravar de novo a substitui.");

        Audit(project.ProjectId, PrepareTool, call.Client, report.Findings.Count);
        return Task.FromResult(new McpReply(text.ToString(), new JsonObject
        {
            ["projectId"] = project.ProjectId, ["name"] = project.DisplayName,
            ["stacks"] = McpSchema.StringArray(stacks), ["findings"] = report.Findings.Count, ["analysis"] = analysis,
            ["references"] = new JsonArray(references.Take(MaxReferences).Select(pattern => (JsonNode)new JsonObject
            {
                ["id"] = pattern.Id, ["title"] = pattern.Title, ["section"] = pattern.Section
            }).ToArray()),
            ["referencesOmitted"] = Math.Max(0, references.Count - MaxReferences),
            ["assessmentPath"] = FullPath(root, projectFiles),
            ["existing"] = existing is null ? null : new JsonObject
            {
                ["valid"] = existing.Valid, ["checksPassed"] = existing.Checks.Count(check => check.Passed), ["checksTotal"] = existing.Checks.Count
            },
            ["guide"] = guide
        }));
    }

    private Task<McpReply> CheckAsync(McpCall call)
    {
        var (project, projectFiles, root) = Open(call);
        var report = ArchitectureAnalyzer.Analyze(project.ProjectId, projectFiles, DateTimeOffset.UnixEpoch);
        var assessment = ArchitectureAssessments.Read(projectFiles, report);
        Audit(project.ProjectId, CheckTool, call.Client, assessment?.Divergences.Count ?? 0);
        if (assessment is null)
            return Task.FromResult(new McpReply($"Nenhuma avaliação gravada em {FullPath(root, projectFiles)}. Grave o arquivo no formato de {PrepareTool} e chame de novo.",
                new JsonObject
                {
                    ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["found"] = false, ["path"] = FullPath(root, projectFiles),
                    ["valid"] = false, ["summary"] = null, ["checks"] = null, ["failedChecks"] = new JsonArray(), ["divergences"] = null, ["conventions"] = null
                }));

        var text = new StringBuilder($"Avaliação de {project.DisplayName}: {Status(assessment)}.");
        if (assessment.Summary is not null)
        {
            var counts = DivergenceClassifications.All.Select(kind => $"{assessment.Divergences.Count(d => d.Classification == kind)} {kind}");
            text.Append($"\n{assessment.Divergences.Count} divergência(s) ({string.Join(", ", counts)}) e {assessment.Conventions.Count} convenção(ões).");
        }
        foreach (var check in assessment.Checks.Where(check => !check.Passed))
            text.Append($"\n- {check.Description}{(check.Detail is null ? "" : $" ({check.Detail})")}");
        text.Append(assessment.Valid
            ? "\nA pessoa lê a avaliação na página do projeto no Spock, seção Arquitetura."
            : "\nCorrija o arquivo e confira de novo.");
        return Task.FromResult(new McpReply(text.ToString(), new JsonObject
        {
            ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["found"] = true, ["path"] = FullPath(root, projectFiles),
            ["valid"] = assessment.Valid, ["summary"] = assessment.Summary,
            ["checks"] = new JsonObject { ["passed"] = assessment.Checks.Count(check => check.Passed), ["total"] = assessment.Checks.Count },
            ["failedChecks"] = new JsonArray(assessment.Checks.Where(check => !check.Passed).Select(check => (JsonNode)new JsonObject
            {
                ["scope"] = null, ["description"] = check.Description, ["detail"] = check.Detail
            }).ToArray()),
            ["divergences"] = assessment.Summary is null ? null : new JsonObject
            {
                ["risk"] = assessment.Divergences.Count(d => d.Classification == DivergenceClassifications.Risk),
                ["cost"] = assessment.Divergences.Count(d => d.Classification == DivergenceClassifications.Cost),
                ["style"] = assessment.Divergences.Count(d => d.Classification == DivergenceClassifications.Style),
                ["total"] = assessment.Divergences.Count
            },
            ["conventions"] = assessment.Summary is null ? null : assessment.Conventions.Count
        }));
    }

    private static string Status(ArchitectureAssessment assessment)
    {
        var failed = assessment.Checks.Count(check => !check.Passed);
        return failed == 0 ? $"passa nas {assessment.Checks.Count} verificações" : $"{failed} de {assessment.Checks.Count} verificações falhando";
    }

    // Caminho completo: a sessão do agente pode estar aberta em outra pasta, e um caminho relativo iria parar lá.
    private static string FullPath(string root, IProjectFiles projectFiles) =>
        Path.Combine(root, ArchitectureAssessments.PathIn(projectFiles).Replace('/', Path.DirectorySeparatorChar));

    private (AuthorizedProject Project, IProjectFiles Files, string Root) Open(McpCall call)
    {
        var authorizer = workspaces();
        var project = new McpProjectResolver(authorizer, workingDirectory, scope).Resolve(McpArguments.Text(call.Arguments, "project", MaxArgument));
        if (!authorizer.TryGetRoot(project.ProjectId, out var root)) throw new McpToolException("O projeto não está autorizado no Spock.", McpErrorCodes.ProjectNotAuthorized);
        return (project, files.Open(root), root);
    }

    private void Audit(string projectId, string tool, string? client, int items)
    {
        if (audit is null) return;
        var detail = new JsonObject { ["projectId"] = projectId, ["tool"] = tool, ["items"] = items, ["paths"] = new JsonArray(), ["files"] = 0 };
        if (client is not null) detail["client"] = client;
        audit.Record(ProjectContextTools.ReadAction, detail);
    }
}
