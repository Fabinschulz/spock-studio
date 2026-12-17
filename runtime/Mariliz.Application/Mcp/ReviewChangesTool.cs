using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Conformance;
using Mariliz.Application.Quality.Rules;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Mcp;

// A revisão simples das alterações locais, chamada pelo agente antes de encerrar um turno que mudou arquivo.
// Não usa modelo, não roda comando do projeto e não grava nada na pasta do projeto: o relatório fica na pasta de dados do Spock.
// O JSON segue contracts/schemas/mcp/spock_review_changes.output.schema.json; um teste confere.
public sealed class ReviewChangesTool(Func<WorkspaceAuthorizer> workspaces, Func<WorkspaceAuthorizer, CodeReviewService> reviews,
    string workingDirectory, IReadOnlySet<string> scope, WorkingCopyResolver? copies = null)
{
    public const string Name = "spock_review_changes";
    private const int MaxFindings = 12;

    public static JsonObject OutputSchema() => McpSchema.Root(new JsonObject
    {
        ["projectId"] = McpSchema.Text("Id da cópia de trabalho (p-)."),
        ["name"] = McpSchema.Text("Nome de exibição do projeto."),
        ["verdict"] = McpSchema.Enum("O veredito dos juízes determinísticos.",
            ReviewVerdicts.Approved, ReviewVerdicts.ApprovedWithWarnings, ReviewVerdicts.Rejected, ReviewVerdicts.Inconclusive, ReviewVerdicts.NotRun),
        ["reviewId"] = McpSchema.NullableText("Id da revisão gravada (rev-...), nulo quando ela não rodou."),
        ["summary"] = McpSchema.Text("O veredito em uma frase, sem trecho de código."),
        ["blocking"] = McpSchema.Count("Quantos achados bloqueiam a entrega."),
        ["error"] = McpSchema.NullableText("Código estável quando a revisão não rodou, como REVIEW_NOT_A_REPOSITORY."),
        ["findings"] = McpSchema.List(McpSchema.Object("Um achado que pesa no veredito.", new JsonObject
        {
            ["path"] = McpSchema.Text("Arquivo alterado."),
            ["ruleId"] = McpSchema.Text("Regra QR-*."),
            ["title"] = McpSchema.Text("O que foi encontrado, sem o valor de um segredo."),
            ["severity"] = McpSchema.Text("critical, high, medium, low ou informational."),
            ["line"] = McpSchema.NullableCount("Linha nova, quando a evidência é uma linha.")
        }), "Achados que bloqueiam ou pedem conferência, no máximo doze. Os só informativos ficam de fora."),
        ["conformance"] = McpSchema.Object("A conformidade da alteração com as regras e skills do Harness: só a conferência de conformidade, que a pessoa pede à parte na tela, a confere, e esta ferramenta nunca usa modelo.", new JsonObject
        {
            ["state"] = McpSchema.Enum("Se a conformidade foi conferida.", ConformanceStates.NotChecked, ConformanceStates.Ran, ConformanceStates.NotRun),
            ["summary"] = McpSchema.Text("O estado em português, sem o trecho de nenhuma regra. Não verificada ou não rodada nunca é aprovação."),
            ["notice"] = McpSchema.Text("O que a conformidade mede e o que não mede.")
        }, nullable: true),
        ["limitations"] = McpSchema.Strings("O que esta revisão não fez.")
    });

    public static readonly McpToolInfo Info = new(
        Name, "Revisar as alterações locais",
        "Antes de encerrar um turno em que você alterou arquivo, revise o que mudou no git. Juízes determinísticos, sem modelo e sem " +
        "comando do projeto: o relatório fica na pasta de dados do Spock e nada é gravado no projeto. Se o veredito for rejected, corrija " +
        "e chame de novo. spock_delivery_check só lê uma revisão já gravada; esta ferramenta é a que a dispara.",
        new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["project"] = new JsonObject { ["type"] = "string", ["description"] = "Nome ou id do projeto, como em spock_list_projects. Sem ele, vale o projeto da pasta atual." }
            },
            ["additionalProperties"] = false
        },
        OutputSchema: OutputSchema());

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Info, RunAsync)];

    private async Task<McpReply> RunAsync(McpCall call)
    {
        var authorizer = workspaces();
        var project = new McpProjectResolver(authorizer, workingDirectory, scope).Resolve(McpArguments.Text(call.Arguments, "project", 200));
        if (!authorizer.TryGetRoot(project.ProjectId, out var root))
            throw new McpToolException("O projeto não está autorizado no Spock.", McpErrorCodes.ProjectNotAuthorized);

        // No ambiente de uma tarefa a IDE roda numa worktree: é o trabalho do agente que se revisa, não a pasta original do projeto.
        var copy = copies is null ? new WorkingCopy(root) : await copies.ResolveAsync(root, workingDirectory, call.Ct);

        JournalReview review;
        IReadOnlyList<ReviewFinding> shown = [];
        IReadOnlyList<string> limitations = [];
        ConformanceLine? conformance = null;
        try
        {
            var record = await reviews(authorizer).ReviewWorkingTreeAsync(project.ProjectId, copy.IsTaskWorktree ? copy.Root : null, ReviewOptions.Default, call.Ct);
            review = new JournalReview
            {
                Verdict = record.Verdict,
                ReviewId = record.Id,
                Summary = record.Summary,
                Blocking = record.Findings.Count(ReviewJudges.IsBlocking)
            };
            shown = record.Findings.Where(finding => RuleCatalog.ModeOf(finding) != RuleModes.Informative).Take(MaxFindings).ToList();
            limitations = record.Limitations;
            conformance = ConformanceLine.Of(record);
        }
        catch (EngineException ex)
        {
            review = new JournalReview { Verdict = ReviewVerdicts.NotRun, Summary = ex.Message, Error = ex.Code };
            limitations = [ex.Message];
        }

        if (copy.IsTaskWorktree)
            limitations = [copy.Notice!, "Revisão das alterações ainda não commitadas dessa pasta: o que já foi commitado na branch da tarefa não entra aqui (veja os commits em spock_git_changes).", .. limitations];
        else if (copy.OutsideNotice is { } outside)
            limitations = [outside, .. limitations];

        var structured = Structure(project.ProjectId, project.DisplayName, review, shown, limitations, conformance);
        return new McpReply(Text(review, shown, conformance), structured);
    }

    private static JsonObject Structure(string projectId, string name, JournalReview review, IReadOnlyList<ReviewFinding> findings, IReadOnlyList<string> limitations, ConformanceLine? conformance) => new()
    {
        ["projectId"] = projectId,
        ["name"] = name,
        ["verdict"] = review.Verdict,
        ["reviewId"] = review.ReviewId,
        ["summary"] = review.Summary,
        ["blocking"] = review.Blocking,
        ["error"] = review.Error,
        ["findings"] = new JsonArray(findings.Select(Finding).ToArray()),
        ["conformance"] = conformance is null ? null : new JsonObject
        {
            ["state"] = conformance.State, ["summary"] = conformance.ToSentence(), ["notice"] = conformance.Notice
        },
        ["limitations"] = McpSchema.StringArray(limitations)
    };

    private static JsonObject Finding(ReviewFinding finding) => new()
    {
        ["path"] = finding.Path,
        ["ruleId"] = finding.RuleId,
        ["title"] = finding.Title,
        ["severity"] = finding.Severity,
        ["line"] = finding.StartLine
    };

    private static string Text(JournalReview review, IReadOnlyList<ReviewFinding> findings, ConformanceLine? conformance)
    {
        var text = new StringBuilder();
        text.Append("Veredito: ").Append(review.Verdict).Append(". ").Append(review.Summary);
        foreach (var finding in findings)
        {
            text.Append("\n- ").Append(finding.RuleId).Append(' ').Append(finding.Path);
            if (finding.StartLine is { } line) text.Append(':').Append(line);
            text.Append(": ").Append(finding.Title);
        }
        if (conformance is not null) text.Append('\n').Append(conformance.ToSentence());
        if (review.Verdict == ReviewVerdicts.Rejected)
            text.Append("\nCorrija o que bloqueia e chame spock_review_changes de novo antes de dizer que terminou.");
        return text.ToString();
    }
}
