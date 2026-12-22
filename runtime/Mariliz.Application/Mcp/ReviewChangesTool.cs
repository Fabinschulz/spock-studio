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
    string workingDirectory, IReadOnlySet<string> scope, WorkingCopyResolver? copies = null, Func<string, IReadOnlyList<string>>? taskBases = null)
{
    public const string Name = "spock_review_changes";
    private const int MaxFindings = 12;
    private const int MaxBase = 200;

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
        ["limitations"] = McpSchema.Strings("O que esta revisão não fez."),
        [ReviewImpactView.Key] = ReviewImpactView.Schema()
    }, ReviewImpactView.Key);

    public static readonly McpToolInfo Info = new(
        Name, "Revisar as alterações locais",
        "Antes de encerrar um turno em que você alterou arquivo, revise o que mudou no git. Juízes determinísticos, sem modelo e sem " +
        "comando do projeto: o relatório fica na pasta de dados do Spock e nada é gravado no projeto. Se o veredito for rejected, corrija " +
        "e chame de novo. Com alterações não commitadas, revisa só elas; com a pasta limpa e commits na branch da tarefa, revisa o diff da branch " +
        "contra a base (a do ambiente da tarefa, ou a que você informar em 'base'), então vale chamar antes ou depois do commit. " +
        "spock_delivery_check só lê uma revisão já gravada; esta ferramenta é a que a dispara. A resposta traz também o impacto dos arquivos alterados no mapa do índice " +
        "(impact): quem depende deles e ficou fora da alteração, a distância e a força, quais o mapa não liga a um teste e os pontos cegos. É fato do mapa, informa e não muda o veredito.",
        new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["project"] = new JsonObject { ["type"] = "string", ["description"] = "Nome ou id do projeto, como em spock_list_projects. Sem ele, vale o projeto da pasta atual." },
                ["base"] = new JsonObject
                {
                    ["type"] = "string", ["maxLength"] = MaxBase,
                    ["description"] = "A branch ou o commit contra o qual comparar os commits da branch, só quando a pasta está limpa. Sem ele, vale a base registrada no ambiente da tarefa e, na falta dela, origin/develop, origin/master ou origin/main. Com alterações não commitadas, é ignorado."
                }
            },
            ["additionalProperties"] = false
        },
        OutputSchema: OutputSchema(), ContractVersion: 3);

    // Na falta de uma base registrada: a que o repositório aponta como padrão e, depois, as de sempre, na ordem em que o Spock corta uma tarefa (develop, master, main).
    private static readonly string[] DefaultBases = ["origin/HEAD", "origin/develop", "origin/master", "origin/main", "develop", "master", "main"];

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Info, RunAsync)];

    private async Task<McpReply> RunAsync(McpCall call)
    {
        var authorizer = workspaces();
        var project = new McpProjectResolver(authorizer, workingDirectory, scope).Resolve(McpArguments.Text(call.Arguments, "project", 200));
        if (!authorizer.TryGetRoot(project.ProjectId, out var root))
            throw new McpToolException("O projeto não está autorizado no Spock.", McpErrorCodes.ProjectNotAuthorized);

        // No ambiente de uma tarefa a IDE roda numa worktree: é o trabalho do agente que se revisa, não a pasta original do projeto.
        var copy = copies is null ? new WorkingCopy(root) : await copies.ResolveAsync(root, workingDirectory, call.Ct);
        var explicitBase = McpArguments.Text(call.Arguments, "base", MaxBase);
        // A base do ambiente da tarefa vem do registro que o Spock guardou ao criar a worktree, e só vale quando a pasta lida é essa worktree.
        var candidates = copy.IsTaskWorktree && taskBases is not null ? taskBases(copy.Root) : [];
        var notes = new List<string>();

        JournalReview review;
        IReadOnlyList<ReviewFinding> shown = [];
        IReadOnlyList<string> limitations = [];
        ConformanceLine? conformance = null;
        ReviewImpact? impact = null;
        var reviewedCommits = false;
        try
        {
            var record = await reviews(authorizer).ReviewWorkingTreeOrBranchAsync(project.ProjectId, copy.IsTaskWorktree ? copy.Root : null, explicitBase,
                [.. candidates, .. DefaultBases], ReviewOptions.Default, notes, call.Ct);
            reviewedCommits = record.Mode == ReviewModes.Branch;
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
            impact = record.Impact;
        }
        catch (EngineException ex)
        {
            review = new JournalReview { Verdict = ReviewVerdicts.NotRun, Summary = ex.Message, Error = ex.Code };
            limitations = [ex.Message];
        }

        var prefix = new List<string>();
        if (copy.IsTaskWorktree) prefix.Add(copy.Notice!);
        else if (copy.OutsideNotice is { } outside) prefix.Add(outside);
        prefix.AddRange(notes);
        if (copy.IsTaskWorktree && !reviewedCommits)
            prefix.Add("Revisão das alterações ainda não commitadas dessa pasta; os commits da branch da tarefa só entram quando a pasta está limpa, contra a base (veja os commits em spock_git_changes).");
        limitations = [.. prefix, .. limitations];

        var structured = Structure(project.ProjectId, project.DisplayName, review, shown, limitations, conformance, impact);
        return new McpReply(Text(review, shown, conformance, impact), structured);
    }

    private static JsonObject Structure(string projectId, string name, JournalReview review, IReadOnlyList<ReviewFinding> findings, IReadOnlyList<string> limitations, ConformanceLine? conformance, ReviewImpact? impact)
    {
        var structured = new JsonObject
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
        ReviewImpactView.Add(structured, impact);
        return structured;
    }

    private static JsonObject Finding(ReviewFinding finding) => new()
    {
        ["path"] = finding.Path,
        ["ruleId"] = finding.RuleId,
        ["title"] = finding.Title,
        ["severity"] = finding.Severity,
        ["line"] = finding.StartLine
    };

    private static string Text(JournalReview review, IReadOnlyList<ReviewFinding> findings, ConformanceLine? conformance, ReviewImpact? impact)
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
        if (impact is not null) text.Append('\n').Append(ReviewImpactView.Sentence(impact));
        if (review.Verdict == ReviewVerdicts.Rejected)
            text.Append("\nCorrija o que bloqueia e chame spock_review_changes de novo antes de dizer que terminou.");
        return text.ToString();
    }
}
