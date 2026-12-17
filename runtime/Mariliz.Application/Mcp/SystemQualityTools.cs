using System.Text.Json.Nodes;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Security;
using Mariliz.Application.Workspace;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Mcp;

/// <summary>
/// Duas leituras da área Qualidade para o agente: o histórico das avaliações do sistema em execução (E2E) e a varredura de segurança.
/// Só leitura. O histórico lê o que as avaliações já gravaram, sem o endereço do ambiente testado nem credencial; a varredura é a mesma
/// da tela, determinística, e nunca traz o valor encontrado, só onde está. Corrigir é pela tela, com plano e aprovação.
/// </summary>
public sealed class SystemQualityTools(Func<WorkspaceAuthorizer> workspaces, IAssessmentStore assessments, IAssessmentArtifacts artifacts,
    IProjectFilesFactory files, IClock clock, string workingDirectory, IReadOnlySet<string> scope)
{
    public const string AssessmentsName = "spock_assessment_history";
    public const string SecurityName = "spock_security_scan";
    private const int MaxArgument = 200;
    private const int MaxFindings = 50;

    private static readonly JsonObject InputSchema = new()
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

    public static readonly McpToolInfo Assessments = new(
        AssessmentsName, "Histórico das avaliações do sistema",
        "Mostra as avaliações do sistema em execução (testes E2E) deste projeto: estado, veredito, taxa de aprovação e os totais de cenários da última execução de cada uma, " +
        "mais as contagens e a tendência. Só lê o que já foi gravado; não executa nada e não traz o endereço do ambiente testado nem credenciais.",
        InputSchema, OutputSchema: AssessmentsSchema(), ReadOnly: true);

    public static readonly McpToolInfo Security = new(
        SecurityName, "Varredura de segurança do projeto",
        "Varre os arquivos do projeto com as regras de segurança do Spock e lista os achados (tipo, gravidade, arquivo, linha, regra, orientação, se tem correção automática). " +
        "Só leitura e determinística: nunca devolve o valor de uma credencial, só onde ela está. Corrigir é pela tela Qualidade, com plano e aprovação.",
        InputSchema, OutputSchema: SecuritySchema(), ReadOnly: true);

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Assessments, ReadAssessmentsAsync), McpTool.Structured(Security, ScanAsync)];

    private static JsonObject TotalsSchema(string description, bool nullable) => Object(description, new JsonObject
    {
        ["passed"] = Count("Passaram."), ["failed"] = Count("Falharam."), ["blocked"] = Count("Bloqueados."),
        ["inconclusive"] = Count("Sem conclusão."), ["notRun"] = Count("Não rodaram.")
    }, nullable);

    public static JsonObject AssessmentsSchema() => Root(new JsonObject
    {
        ["projectId"] = Text("Id da cópia de trabalho (p-)."),
        ["name"] = Text("Nome de exibição do projeto."),
        ["counts"] = Object("Contagens das avaliações do projeto.", new JsonObject
        {
            ["assessments"] = Count("Quantas existem."), ["open"] = Count("Abertas."), ["cancelled"] = Count("Canceladas."),
            ["executed"] = Count("Com uma execução que chegou ao fim."), ["scenarios"] = TotalsSchema("Soma dos cenários da última execução de cada avaliação.", false)
        }),
        ["items"] = List(Object("Uma avaliação.", new JsonObject
        {
            ["id"] = Text("Id da avaliação."),
            ["createdAt"] = Text("Quando foi criada (date-time)."),
            ["state"] = Text("Estado da avaliação."),
            ["environmentKind"] = Text("Tipo do ambiente testado."),
            ["executionState"] = NullableText("Estado da última execução; nulo quando nunca rodou."),
            ["finishedAt"] = NullableText("Quando a execução terminou (date-time)."),
            ["totals"] = TotalsSchema("Cenários da última execução; nulo quando nunca rodou.", true),
            ["verdict"] = NullableText("O veredito; nulo sem execução."),
            ["passRate"] = new JsonObject { ["type"] = new JsonArray("number", "null"), ["description"] = "Taxa de aprovação; nula quando nenhum cenário passou, falhou ou ficou sem conclusão." },
            ["hasReport"] = Flag("Há relatório gravado.")
        }), "Da mais nova para a mais antiga."),
        ["passRateFormula"] = Text("Como a taxa de aprovação é calculada."),
        ["notice"] = Text("Como ler este resultado.")
    });

    public static JsonObject SecuritySchema() => Root(new JsonObject
    {
        ["projectId"] = Text("Id da cópia de trabalho (p-)."),
        ["name"] = Text("Nome de exibição do projeto."),
        ["scannedAt"] = Text("Quando a varredura foi feita (date-time)."),
        ["filesScanned"] = Count("Quantos arquivos foram lidos."),
        ["truncated"] = Flag("A varredura parou no limite de arquivos: pode haver achados fora dela."),
        ["findingsTotal"] = Count("Quantos achados a varredura tem ao todo."),
        ["findings"] = List(Object("Um achado.", new JsonObject
        {
            ["id"] = Text("Id do achado."), ["kind"] = Text("Tipo."), ["severity"] = Text("Gravidade."), ["path"] = Text("Arquivo."),
            ["line"] = NullableCount("Linha, quando há."), ["rule"] = Text("Regra."), ["title"] = Text("O que foi achado, sem o valor."),
            ["advice"] = Text("Orientação."), ["fixable"] = Flag("Tem correção automática pela tela Qualidade.")
        }), "Até 50 achados, na ordem da varredura."),
        ["notice"] = Text("Como ler este resultado.")
    });

    private Task<McpReply> ReadAssessmentsAsync(McpCall call)
    {
        var project = Resolve(call, out var authorizer);
        authorizer.RequireRoot(project.ProjectId);
        var history = AssessmentHistoryReader.Read(project.ProjectId, [.. assessments.List(project.ProjectId).Take(QualityAssessmentService.MaxStored)], artifacts);
        var structured = new JsonObject
        {
            ["projectId"] = project.ProjectId,
            ["name"] = project.DisplayName,
            ["counts"] = new JsonObject
            {
                ["assessments"] = history.Counts.Assessments, ["open"] = history.Counts.Open, ["cancelled"] = history.Counts.Cancelled,
                ["executed"] = history.Counts.Executed, ["scenarios"] = Totals(history.Counts.Scenarios)
            },
            ["items"] = new JsonArray(history.Items.Select(item => (JsonNode)new JsonObject
            {
                ["id"] = item.Id, ["createdAt"] = item.CreatedAt.ToString("O"), ["state"] = item.State, ["environmentKind"] = item.Kind,
                ["executionState"] = item.ExecutionState, ["finishedAt"] = item.FinishedAt?.ToString("O"),
                ["totals"] = item.Totals is null ? null : Totals(item.Totals), ["verdict"] = item.Verdict, ["passRate"] = item.PassRate, ["hasReport"] = item.HasReport
            }).ToArray()),
            ["passRateFormula"] = history.PassRateFormula,
            ["notice"] = "Cada execução é um retrato da data dela. Apagar e rodar de novo substitui a anterior; cenário que não rodou não conta como aprovado."
        };
        var message = history.Counts.Assessments == 0
            ? $"{project.DisplayName} ainda não tem avaliação do sistema."
            : $"{history.Counts.Assessments} avaliação(ões) de {project.DisplayName}, {history.Counts.Executed} com execução terminada.";
        return Task.FromResult(new McpReply(message, structured));
    }

    private Task<McpReply> ScanAsync(McpCall call)
    {
        var project = Resolve(call, out var authorizer);
        var (found, scanned, truncated) = SecurityScanner.Scan(files.Open(authorizer.RequireRoot(project.ProjectId)));
        var structured = new JsonObject
        {
            ["projectId"] = project.ProjectId,
            ["name"] = project.DisplayName,
            ["scannedAt"] = clock.UtcNow.ToString("O"),
            ["filesScanned"] = scanned,
            ["truncated"] = truncated,
            ["findingsTotal"] = found.Count,
            ["findings"] = new JsonArray(found.Take(MaxFindings).Select(finding => (JsonNode)new JsonObject
            {
                ["id"] = finding.Id, ["kind"] = finding.Kind, ["severity"] = finding.Severity, ["path"] = finding.Path, ["line"] = finding.Line,
                ["rule"] = finding.Rule, ["title"] = finding.Title, ["advice"] = finding.Advice, ["fixable"] = finding.Fixable
            }).ToArray()),
            ["notice"] = "Varredura por regras, não prova ausência de problema: arquivo fora do limite ou de formato que as regras não leem não entra. Nenhum valor de credencial é devolvido."
        };
        var message = found.Count == 0
            ? $"Nenhum achado de segurança em {project.DisplayName} ({scanned} arquivo(s) lidos)."
            : $"{found.Count} achado(s) de segurança em {project.DisplayName} ({scanned} arquivo(s) lidos).";
        return Task.FromResult(new McpReply(message, structured));
    }

    private static JsonObject Totals(ExecutionTotals totals) => new()
    {
        ["passed"] = totals.Passed, ["failed"] = totals.Failed, ["blocked"] = totals.Blocked, ["inconclusive"] = totals.Inconclusive, ["notRun"] = totals.NotRun
    };

    private AuthorizedProject Resolve(McpCall call, out WorkspaceAuthorizer authorizer)
    {
        authorizer = workspaces();
        var project = new McpProjectResolver(authorizer, workingDirectory, scope).Resolve(McpArguments.Text(call.Arguments, "project", MaxArgument));
        call.ProjectId = project.ProjectId;
        return project;
    }
}
