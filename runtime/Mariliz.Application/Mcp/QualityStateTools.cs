using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Mcp;

/// <summary>
/// Duas leituras do que a pessoa já vê no Spock, para o agente não decidir às cegas: a arquitetura do projeto (achados da análise e a
/// avaliação gravada) e o resultado dos evals da última aplicação ou validação do Harness. Só leitura; nenhuma roda eval: a arquitetura
/// vem do relatório gravado quando o índice não mudou (<see cref="ArchitectureReportService"/>) e é recalculada, sem modelo, quando mudou, e os evals só leem o diário.
/// </summary>
public sealed class QualityStateTools(Func<WorkspaceAuthorizer> workspaces, IProjectFilesFactory files, ArchitectureReportService reports, Func<WorkspaceAuthorizer, HarnessEvalService> evals,
    string workingDirectory, IReadOnlySet<string> scope)
{
    public const string ArchitectureName = "spock_architecture_state";
    public const string EvalsName = "spock_harness_evals";
    private const int MaxArgument = 200;
    private const int MaxFindings = 30;
    private const int MaxEvidence = 5;
    private const int MaxDivergences = 30;
    private const int MaxCycles = 20;
    private const int MaxCycleNodes = 12;
    private const int MaxAttention = 20;
    private const int MaxBlindSpots = 30;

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

    public static readonly McpToolInfo Architecture = new(
        ArchitectureName, "Estado da arquitetura do projeto",
        "Mostra a arquitetura como o Spock a vê agora: os achados da análise do código (código, gravidade, título, a classe da relação que os prova e até 5 arquivos de evidência), " +
        "os ciclos, as relações ambíguas que ficam como ponto de atenção e o que o mapa não enxerga; diz se veio do mapa do índice ou do caminho sem ele. Se a pessoa " +
        "ou um agente já gravou, traz a avaliação (resumo, convenções e divergências com classificação). Só leitura; para gravar a avaliação use as ferramentas de avaliação de arquitetura.",
        InputSchema, OutputSchema: ArchitectureSchema(), ReadOnly: true, ContractVersion: 2);

    public static readonly McpToolInfo Evals = new(
        EvalsName, "Resultado dos evals do Harness",
        "Mostra o resultado dos evals da última aplicação ou validação do Harness neste projeto: qual execução foi, e cada eval com tipo, se é exigido e o estado " +
        "(passou, falhou, não rodou). Só lê o que já foi gravado; não roda nenhum eval.",
        InputSchema, OutputSchema: EvalsSchema(), ReadOnly: true);

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Architecture, ReadArchitectureAsync), McpTool.Structured(Evals, ReadEvalsAsync)];

    public static JsonObject ArchitectureSchema() => Root(new JsonObject
    {
        ["projectId"] = Text("Id da cópia de trabalho (p-)."),
        ["name"] = Text("Nome de exibição do projeto."),
        ["analyzedAt"] = Text("Quando a análise foi feita (date-time)."),
        ["findings"] = List(Object("Um achado da análise determinística.", new JsonObject
        {
            ["code"] = Text("Código estável do achado."),
            ["severity"] = Text("Gravidade."),
            ["title"] = Text("O achado em uma linha."),
            ["evidence"] = Strings("Até 5 caminhos que o sustentam."),
            ["confidence"] = NullableText("A classe da relação que prova o achado (declared, extracted ou inferred); nula quando o achado não vem de uma relação.")
        }, optional: ["confidence"]), "Até 30 achados, na ordem da análise."),
        ["findingsTotal"] = Count("Quantos achados a análise tem ao todo."),
        ["source"] = Enum("De onde vêm as relações: o mapa do índice ou, sem ele, os manifestos e a leitura textual.", ArchitectureSources.Index, ArchitectureSources.Fallback),
        ["origin"] = Enum("De onde saiu o relatório: lido do disco, calculado agora ou calculado sem mapa.", ArchitectureReportOrigins.Persisted, ArchitectureReportOrigins.Computed, ArchitectureReportOrigins.Fallback),
        ["fallbackReason"] = NullableText("Por que não houve mapa; nulo quando a fonte é o índice."),
        ["graphRevision"] = NullableCount("A revisão do grafo do índice que chaveia o relatório; nula sem mapa."),
        ["storeProblem"] = NullableText("Por que o relatório não pôde ser lido ou gravado no disco; nulo quando o disco não atrapalhou. A leitura não falha por isso."),
        ["cycles"] = List(Object("Um ciclo de dependência achado pelo motor.", new JsonObject
        {
            ["scope"] = Enum("Onde: entre projetos .NET, entre pacotes de frontend ou entre features.", ArchitectureCycleScopes.DotnetProjects, ArchitectureCycleScopes.FrontendPackages, ArchitectureCycleScopes.Features),
            ["nodes"] = Strings("Os nós do ciclo."),
            ["example"] = Strings("Um caminho que o fecha, na ordem.")
        }), "Os ciclos; vazio quando não há ou quando não houve mapa."),
        ["attention"] = List(Object("Uma relação que o índice não afirma: nunca é violação.", new JsonObject
        {
            ["code"] = Text("Código estável do ponto."),
            ["title"] = Text("O ponto em uma linha."),
            ["evidence"] = Strings("Até 5 caminhos."),
            ["candidates"] = Strings("Os arquivos que o nome pode ser.")
        }), "Os pontos de atenção."),
        ["blindSpots"] = List(Object("O que o mapa não enxerga.", new JsonObject
        {
            ["kind"] = Text("O tipo do ponto cego."),
            ["detail"] = Text("O que não é visto."),
            ["where"] = NullableText("O arquivo ou a linguagem; nulo quando vale para tudo.")
        }), "Sempre presente, e é o que torna esta versão do contrato incompatível com a 1: um relatório sem pontos cegos declarados não se explicou."),
        ["limitations"] = Strings("O que o relatório não afirma."),
        ["assessment"] = Object("A avaliação gravada no projeto; nula quando ainda não existe.", new JsonObject
        {
            ["path"] = Text("Onde está, relativo ao projeto."),
            ["valid"] = Flag("Passou nas checagens do motor."),
            ["summary"] = NullableText("O resumo da avaliação."),
            ["conventions"] = Strings("O que o projeto faz de propósito."),
            ["divergences"] = List(Object("Uma divergência.", new JsonObject
            {
                ["id"] = Text("D1, D2..."),
                ["title"] = Text("A divergência em uma linha."),
                ["classification"] = Enum("Tipo.", "risk", "cost", "style"),
                ["recommendation"] = Text("O que fazer.")
            }), "Até 30 divergências.")
        }, nullable: true),
        ["assessmentPath"] = Text("Onde a avaliação deve ser gravada, mesmo antes de existir."),
        ["notice"] = Text("Como ler este resultado.")
    }, "source", "origin", "fallbackReason", "graphRevision", "storeProblem", "cycles", "attention", "limitations");

    public static JsonObject EvalsSchema() => Root(new JsonObject
    {
        ["projectId"] = Text("Id da cópia de trabalho (p-)."),
        ["name"] = Text("Nome de exibição do projeto."),
        ["run"] = Object("A execução que gerou o resultado; nula quando o Harness nunca foi aplicado nem validado.", new JsonObject
        {
            ["runId"] = Text("Id da execução."),
            ["kind"] = Text("apply ou validate."),
            ["state"] = Text("Estado final da execução."),
            ["at"] = Text("Quando terminou (date-time).")
        }, nullable: true),
        ["evals"] = List(Object("Um eval.", new JsonObject
        {
            ["id"] = Text("Id do eval."),
            ["name"] = Text("Nome em português."),
            ["kind"] = Enum("Como é decidido.", "deterministic", "model"),
            ["required"] = Flag("Reprova a execução quando falha."),
            ["status"] = Text("Estado gravado.")
        }), "Vazio quando não há execução."),
        ["notice"] = Text("Como ler este resultado.")
    });

    private async Task<McpReply> ReadArchitectureAsync(McpCall call)
    {
        var authorizer = workspaces();
        var project = Resolve(authorizer, call);
        var projectFiles = files.Open(authorizer.RequireRoot(project.ProjectId));
        var result = await reports.GetAsync(project.ProjectId, projectFiles, call.Ct);
        var report = result.Report;
        var provenance = report.Provenance;
        var assessment = ArchitectureAssessments.Read(projectFiles, report);
        var path = ArchitectureAssessments.PathIn(projectFiles);
        var structured = new JsonObject
        {
            ["projectId"] = project.ProjectId,
            ["name"] = project.DisplayName,
            ["analyzedAt"] = report.AnalyzedAt.ToString("O"),
            ["findings"] = new JsonArray(report.Findings.Take(MaxFindings).Select(finding => (JsonNode)new JsonObject
            {
                ["code"] = finding.Code, ["severity"] = finding.Severity, ["title"] = finding.Title,
                ["evidence"] = StringArray(finding.Evidence.Take(MaxEvidence).Select(evidence => evidence.Path)), ["confidence"] = finding.Confidence
            }).ToArray()),
            ["findingsTotal"] = report.Findings.Count,
            ["source"] = provenance.Source,
            ["origin"] = result.Origin,
            ["fallbackReason"] = provenance.FallbackReason,
            ["graphRevision"] = provenance.GraphRevision,
            ["storeProblem"] = result.StoreProblem,
            ["cycles"] = new JsonArray(provenance.Cycles.Take(MaxCycles).Select(cycle => (JsonNode)new JsonObject
            {
                ["scope"] = cycle.Scope, ["nodes"] = StringArray(cycle.Nodes.Take(MaxCycleNodes)), ["example"] = StringArray(cycle.Example.Take(MaxCycleNodes))
            }).ToArray()),
            ["attention"] = new JsonArray(provenance.Attention.Take(MaxAttention).Select(point => (JsonNode)new JsonObject
            {
                ["code"] = point.Code, ["title"] = point.Title, ["evidence"] = StringArray(point.Evidence.Take(MaxEvidence).Select(evidence => evidence.Path)),
                ["candidates"] = StringArray(point.Candidates)
            }).ToArray()),
            ["blindSpots"] = new JsonArray(provenance.BlindSpots.Take(MaxBlindSpots).Select(spot => (JsonNode)new JsonObject
            {
                ["kind"] = spot.Kind, ["detail"] = spot.Detail, ["where"] = spot.Where
            }).ToArray()),
            ["limitations"] = StringArray(provenance.Limitations),
            ["assessment"] = assessment is null ? null : new JsonObject
            {
                ["path"] = assessment.Path,
                ["valid"] = assessment.Valid,
                ["summary"] = assessment.Summary,
                ["conventions"] = StringArray(assessment.Conventions.Select(convention => convention.Title)),
                ["divergences"] = new JsonArray(assessment.Divergences.Take(MaxDivergences).Select(divergence => (JsonNode)new JsonObject
                {
                    ["id"] = divergence.Id, ["title"] = divergence.Title, ["classification"] = divergence.Classification,
                    ["recommendation"] = divergence.Recommendation
                }).ToArray())
            },
            ["assessmentPath"] = path,
            ["notice"] = "A análise é determinística e reflete os arquivos de agora; a avaliação é a última gravada e pode estar desatualizada em relação ao código."
        };
        var message = $"{project.DisplayName}: {report.Findings.Count} achado(s) na análise" +
                      (assessment is null ? "; ainda não há avaliação de arquitetura gravada." : $"; avaliação com {assessment.Divergences.Count} divergência(s).");
        return new McpReply(message, structured);
    }

    private Task<McpReply> ReadEvalsAsync(McpCall call)
    {
        var authorizer = workspaces();
        var project = Resolve(authorizer, call);
        var result = evals(authorizer).Read(project.ProjectId);
        var structured = new JsonObject
        {
            ["projectId"] = project.ProjectId,
            ["name"] = project.DisplayName,
            ["run"] = result.Run is null ? null : new JsonObject
            {
                ["runId"] = result.Run.RunId, ["kind"] = result.Run.Kind, ["state"] = result.Run.State, ["at"] = result.Run.At.ToString("O")
            },
            ["evals"] = new JsonArray(result.Evals.Select(eval => (JsonNode)new JsonObject
            {
                ["id"] = eval.Id, ["name"] = eval.Name, ["kind"] = eval.Kind, ["required"] = eval.Required, ["status"] = eval.Status
            }).ToArray()),
            ["notice"] = "Resultado da última aplicação ou validação feita na tela Configurar; nenhum eval foi rodado agora. 'Não rodou' não é aprovação."
        };
        var message = result.Run is null
            ? $"{project.DisplayName} ainda não teve o Harness aplicado nem validado: não há resultado de eval."
            : $"{result.Evals.Count} eval(s) da última execução ({result.Run.Kind}) de {project.DisplayName}.";
        return Task.FromResult(new McpReply(message, structured));
    }

    private AuthorizedProject Resolve(WorkspaceAuthorizer authorizer, McpCall call)
    {
        var project = new McpProjectResolver(authorizer, workingDirectory, scope).Resolve(McpArguments.Text(call.Arguments, "project", MaxArgument));
        call.ProjectId = project.ProjectId;
        return project;
    }
}
