using System.Text.Json.Nodes;
using Mariliz.Application.Quality;
using Mariliz.Application.Workspace;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Mcp;

/// <summary>
/// "Como têm sido as revisões deste projeto?": as últimas revisões gravadas, com o veredito, a contagem de achados e o resultado de cada
/// juiz. Só leitura e sem texto de código nem justificativa de juiz: é o retrato que a tela Qualidade mostra, não o conteúdo da revisão
/// (para isso há spock_delivery_check, sobre uma revisão só). Nada roda aqui.
/// </summary>
public sealed class ReviewHistoryTool(Func<WorkspaceAuthorizer> workspaces, IReviewReader reviews, string workingDirectory, IReadOnlySet<string> scope)
{
    public const string Name = "spock_review_history";
    public const int DefaultLimit = 10;
    public const int MaxLimit = 30;
    private const int MaxArgument = 200;

    private static readonly JsonObject InputSchema = new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["project"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "Nome ou id do projeto, como em spock_list_projects. Sem ele, vale o projeto da pasta atual."
            },
            ["limit"] = new JsonObject
            {
                ["type"] = "integer", ["minimum"] = 1, ["maximum"] = MaxLimit,
                ["description"] = $"Quantas revisões listar, da mais nova para a mais antiga (padrão {DefaultLimit})."
            }
        },
        ["additionalProperties"] = false
    };

    public static readonly McpToolInfo Info = new(
        Name, "Histórico das revisões e dos juízes",
        "Lista as últimas revisões de código gravadas neste projeto: veredito, modo, contagem de achados e o resultado de cada juiz (determinístico ou por modelo). " +
        "Sem trechos de código nem justificativas. Só leitura: não roda revisão (para isso, spock_review_changes) e não detalha uma revisão (para isso, spock_delivery_check).",
        InputSchema, OutputSchema: OutputSchema(), ReadOnly: true);

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Info, ReadAsync)];

    public static JsonObject OutputSchema() => Root(new JsonObject
    {
        ["projectId"] = Text("Id da cópia de trabalho (p-)."),
        ["name"] = Text("Nome de exibição do projeto."),
        ["total"] = Count("Quantas revisões o projeto tem gravadas."),
        ["reviews"] = List(Object("Uma revisão.", new JsonObject
        {
            ["id"] = Text("Id da revisão (rev-...)."),
            ["createdAt"] = Text("Quando começou (date-time)."),
            ["mode"] = Text("Como foi pedida (pasta de trabalho, ramo, commit...)."),
            ["branch"] = NullableText("O ramo, quando há."),
            ["verdict"] = Enum("O veredito.", ReviewVerdicts.Approved, ReviewVerdicts.ApprovedWithWarnings, ReviewVerdicts.Rejected, ReviewVerdicts.Inconclusive, ReviewVerdicts.NotRun),
            ["findings"] = Count("Achados ao todo."),
            ["blocking"] = Count("Achados que bloqueiam a entrega."),
            ["needsCheck"] = Count("Achados que pedem conferência."),
            ["judges"] = List(Object("O resultado de um juiz.", new JsonObject
            {
                ["id"] = Text("Id do juiz."),
                ["name"] = Text("Nome em português."),
                ["verdict"] = Text("O veredito do juiz."),
                ["deterministic"] = Flag("Decidido por regra, sem modelo.")
            }), "Os juízes que a revisão consultou.")
        }), "Da mais nova para a mais antiga."),
        ["notice"] = Text("Como ler este resultado.")
    });

    private Task<McpReply> ReadAsync(McpCall call)
    {
        var authorizer = workspaces();
        var project = new McpProjectResolver(authorizer, workingDirectory, scope).Resolve(McpArguments.Text(call.Arguments, "project", MaxArgument));
        var limit = McpArguments.Number(call.Arguments, "limit", DefaultLimit, 1, MaxLimit);
        call.ProjectId = project.ProjectId;
        var all = reviews.List(project.ProjectId);
        var shown = all.Take(limit).ToList();
        var structured = new JsonObject
        {
            ["projectId"] = project.ProjectId,
            ["name"] = project.DisplayName,
            ["total"] = all.Count,
            ["reviews"] = new JsonArray(shown.Select(review => (JsonNode)new JsonObject
            {
                ["id"] = review.Id,
                ["createdAt"] = review.CreatedAt.ToString("O"),
                ["mode"] = review.Mode,
                ["branch"] = review.Branch,
                ["verdict"] = review.Verdict,
                ["findings"] = review.Findings.Count,
                ["blocking"] = review.Findings.Count(ReviewJudges.IsBlocking),
                ["needsCheck"] = review.Counts.NeedsCheck,
                ["judges"] = new JsonArray(review.Judges.Select(judge => (JsonNode)new JsonObject
                {
                    ["id"] = judge.Id, ["name"] = judge.Name, ["verdict"] = judge.Verdict, ["deterministic"] = judge.Deterministic
                }).ToArray())
            }).ToArray()),
            ["notice"] = "Cada revisão é um retrato da data dela; o código pode ter mudado depois. 'Aprovada' vale só para o que os juízes listados conferem, e juiz que não rodou não aprova."
        };
        var message = all.Count == 0
            ? $"{project.DisplayName} ainda não tem revisão gravada."
            : $"{shown.Count} de {all.Count} revisão(ões) de {project.DisplayName}, da mais nova para a mais antiga.";
        return Task.FromResult(new McpReply(message, structured));
    }
}
