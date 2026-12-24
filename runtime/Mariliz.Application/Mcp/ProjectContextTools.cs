using Mariliz.Application.Compatibility;
using Mariliz.Application.Discovery;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Application.Audit;

namespace Mariliz.Application.Mcp;

// O registro de pastas é relido a cada chamada: um projeto aberto no Spock depois de a IDE iniciar o servidor já aparece.
public sealed partial class ProjectContextTools(
    Func<WorkspaceAuthorizer> workspaces,
    IProjectFilesFactory files,
    IClock clock,
    ITechnologyProfileStore profiles,
    IDecisionStore decisions,
    string workingDirectory,
    IReadOnlySet<string> scope,
    IKnowledgeSearchRuntime? search = null,
    string? indexRoot = null,
    IAuditLog? audit = null,
    Func<WorkspaceAuthorizer, ManagementService>? management = null,
    Func<WorkspaceAuthorizer, ContextEngine>? context = null,
    IdeIndexRefresh? upkeep = null,
    Registry.IKnowledgeStore? registry = null,
    Registry.SharedKnowledgeAccess? shared = null,
    SearchExecutionRecorder? executions = null,
    Func<WorkspaceAuthorizer, ProjectIndexCheck>? indexCheck = null,
    Analysis.IArchitectureReportStore? reports = null,
    Func<WorkspaceAuthorizer, Analysis.Parity.ModernizationParityReader>? parity = null)
{
    public const int DefaultBriefingChars = 6000;
    public const int MinChars = 1000;
    public const int MaxChars = 20000;
    public const int DefaultDecisions = 10;
    public const int MaxDecisions = 50;
    public const int DefaultResults = 5;
    public const int MaxResults = 10;
    public const string ReadAction = AuditActions.IdeContextRead;
    // A trilha guarda os caminhos lidos, não o conteúdo; acima disso, só a contagem.
    public const int MaxAuditedPaths = 20;
    private const int MaxProjectArgument = 200;
    private const int MaxQuery = 200;
    private const int MaxSearchQuery = 300;

    private static readonly JsonObject ProjectArgument = new()
    {
        ["type"] = "string",
        ["description"] = "Nome ou id do projeto, como em spock_list_projects. Sem ele, vale o projeto da pasta atual."
    };

    public static readonly McpToolInfo ListProjects = new(
        "spock_list_projects", "Projetos desta conexão",
        "Lista os projetos desta conexão que a pessoa abriu no Spock Studio e marca o da pasta atual. Só eles têm contexto disponível.",
        new JsonObject { ["type"] = "object", ["properties"] = new JsonObject(), ["additionalProperties"] = false },
        OutputSchema: ProjectContextSchemas.ListProjects(), Aliases: ["list_projects"]);

    public static readonly McpToolInfo Briefing = new(
        "spock_project_briefing", "Resumo do projeto",
        "Resumo compacto do projeto: tecnologias e versões, comandos de build e teste, estado do Harness, integrações vinculadas, " +
        "indicadores de entrega, riscos e marcos calculados pelo Spock, e decisões recentes. " +
        "Diz em que idioma o código do projeto está quando ele não é o português: pergunte nesse idioma. " +
        "Use antes de planejar uma mudança.",
        new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["project"] = ProjectArgument.DeepClone(),
                ["max_chars"] = new JsonObject
                {
                    ["type"] = "integer", ["minimum"] = MinChars, ["maximum"] = MaxChars,
                    ["description"] = $"Tamanho máximo da resposta, em caracteres (padrão {DefaultBriefingChars})."
                }
            },
            ["additionalProperties"] = false
        },
        OutputSchema: ProjectContextSchemas.Briefing(), Aliases: ["project_briefing"]);

    public static readonly McpToolInfo Decisions = new(
        "spock_decisions", "Decisões registradas",
        "Decisões que a equipe registrou no Spock, das mais recentes para as mais antigas, com o que se decidiu e por quê. " +
        "Filtre por texto com 'query'. As decisões junto com o conhecimento aprovado do Registro estão em spock_brain_knowledge.",
        new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["project"] = ProjectArgument.DeepClone(),
                ["query"] = new JsonObject { ["type"] = "string", ["maxLength"] = MaxQuery, ["description"] = "Texto que a decisão precisa conter." },
                ["limit"] = new JsonObject
                {
                    ["type"] = "integer", ["minimum"] = 1, ["maximum"] = MaxDecisions,
                    ["description"] = $"Quantas decisões trazer (padrão {DefaultDecisions})."
                }
            },
            ["additionalProperties"] = false
        },
        OutputSchema: ProjectContextSchemas.Decisions(), Aliases: ["decisions"]);

    public static readonly McpToolInfo Search = new(
        "spock_search_project", "Busca no índice do projeto",
        "Trechos do código, da documentação e das decisões do projeto que falam do assunto, do mais ao menos relevante, com arquivo e linha. " +
        "Use nomes de classes, métodos, ids de requisito ou termos do domínio. O Spock confere o índice antes de buscar (na primeira busca da sessão e, depois, " +
        "a cada 10 minutos) e avisa quando o arquivo mudou depois da indexação. A busca casa palavras e não traduz: se a resposta disser que o código " +
        "está em outro idioma que o da pergunta, pergunte no idioma do código, com os termos dos arquivos.",
        new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["query"] = new JsonObject { ["type"] = "string", ["maxLength"] = MaxSearchQuery, ["description"] = "O que procurar." },
                ["project"] = ProjectArgument.DeepClone(),
                ["limit"] = new JsonObject
                {
                    ["type"] = "integer", ["minimum"] = 1, ["maximum"] = MaxResults,
                    ["description"] = $"Quantos trechos trazer (padrão {DefaultResults})."
                }
            },
            ["required"] = new JsonArray("query"),
            ["additionalProperties"] = false
        },
        OutputSchema: ProjectContextSchemas.Search(), Aliases: ["search_project"]);

    public static IReadOnlyList<McpToolInfo> Catalog { get; } =
        [ContextBootstrapTool.Info, ListProjects, Briefing, Decisions, Search, ImpactTool.Info, BrainAttentionTools.Critical, BrainAttentionTools.Debt, BrainRelationTools.Dependencies, BrainRelationTools.Explain, BrainOverviewTools.Overview, BrainRevisionTool.Revision, BrainKnowledgeTools.FindRule, BrainKnowledgeTools.Knowledge, BrainParityTool.Info, PromptBriefTool.Info, ArchitectureReferenceTool.Info, VersionCheckTool.Info, BootTool.Info];

    // O bootstrap só existe com o Context Engine montado (o modo mcp do motor sempre monta).
    public IReadOnlyList<McpTool> Tools() =>
    [
        .. context is null ? [] : new[] { McpTool.Structured(ContextBootstrapTool.Info, RenderBootstrapAsync) },
        McpTool.Structured(ListProjects with { ServerAudits = true }, _ => Task.FromResult(RenderProjects())),
        McpTool.Structured(Briefing, RenderBriefingAsync),
        McpTool.Structured(Decisions, call => Task.FromResult(RenderDecisions(call))),
        McpTool.Structured(Search, RenderSearchAsync),
        McpTool.Structured(ImpactTool.Info, RenderImpactAsync),
        McpTool.Structured(BrainAttentionTools.Critical, RenderCriticalAsync),
        McpTool.Structured(BrainAttentionTools.Debt, RenderDebtAsync),
        McpTool.Structured(BrainRelationTools.Dependencies, RenderDependenciesAsync),
        McpTool.Structured(BrainRelationTools.Explain, RenderExplainAsync),
        McpTool.Structured(BrainOverviewTools.Overview, RenderOverviewAsync),
        McpTool.Structured(BrainRevisionTool.Revision, RenderRevisionAsync),
        McpTool.Structured(BrainKnowledgeTools.FindRule, RenderFindRuleAsync),
        McpTool.Structured(BrainKnowledgeTools.Knowledge, RenderKnowledgeAsync),
        McpTool.Structured(BrainParityTool.Info, RenderParityAsync),
        McpTool.Structured(PromptBriefTool.Info, RenderPromptBriefAsync),
        McpTool.Structured(ArchitectureReferenceTool.Info, call => Task.FromResult(RenderReference(call))),
        McpTool.Structured(VersionCheckTool.Info, call => Task.FromResult(RenderVersionCheck(call)))
    ];

    // Lê só os manifestos (sem git, python ou node) e compara com o perfil; a trilha guarda quantas diferenças, não os arquivos.
    private McpReply RenderVersionCheck(McpCall call)
    {
        var workspace = workspaces();
        var project = Resolve(workspace, call.Arguments);
        if (!workspace.TryGetRoot(project.ProjectId, out var root)) throw new McpToolException("O projeto não está autorizado no Spock.", McpErrorCodes.ProjectNotAuthorized);
        var scan = ProjectDiscoverer.Scan(files.Open(root));
        var report = VersionCheck.Compare(project.ProjectId, profiles.Read(project.ProjectId),
            ProjectModules.From(scan.Stacks, scan.Frameworks, scan.Runtimes), ReleaseCatalog.Embedded, clock.UtcNow);
        Audit(project.ProjectId, VersionCheckTool.Name, call.Client, report.Changes.Count + report.Incompatible.Count, []);
        return VersionCheckTool.Reply(report);
    }

    private McpReply RenderReference(McpCall call)
    {
        var limit = McpArguments.Number(call.Arguments, "limit", ArchitectureReferenceTool.DefaultLimit, 1, ArchitectureReferenceTool.MaxLimit);
        var id = McpArguments.Text(call.Arguments, "id", 20);
        if (id is not null && !ReferenceId().IsMatch(id)) throw new McpToolException("'id' é um REF-… como REF-R4.");
        var technology = McpArguments.Text(call.Arguments, "technology", 40);
        if (technology is not null && !TechnologyId().IsMatch(technology))
            throw new McpToolException("'technology' é um id de stack em minúsculas, como react, angular ou dotnet.");
        var topic = McpArguments.Text(call.Arguments, "topic", ArchitectureReferenceTool.MaxTopic);
        var workspace = workspaces();
        var project = Resolve(workspace, call.Arguments);
        var stacks = technology is null ? ProjectStacks(project.ProjectId) : [technology];
        var selection = ArchitectureReferenceTool.Select(OrganizationReferences.Patterns, id, stacks, topic, limit);
        // A trilha guarda os ids entregues; o pedido (topic) fica de fora, como na busca.
        Audit(project.ProjectId, ArchitectureReferenceTool.Name, call.Client, selection.Patterns.Count, selection.Patterns.Select(p => p.Id).ToList());
        return ArchitectureReferenceTool.Reply(selection);
    }

    // Só as stacks do registro: o perfil também lista frameworks, que não decidem quais referências valem.
    private IReadOnlyList<string> ProjectStacks(string projectId) =>
        (profiles.Read(projectId)?.Technologies ?? []).Select(item => item.Id)
            .Where(id => Discovery.Technologies.Find(id) is not null).Distinct().ToList();

    private async Task<McpReply> RenderBootstrapAsync(McpCall call)
    {
        var intent = McpArguments.Text(call.Arguments, "intent", 20) ?? ContextIntents.Bootstrap;
        if (!ContextIntents.ForMcp.Contains(intent, StringComparer.Ordinal))
            throw new McpToolException($"'intent' é uma destas: {string.Join(", ", ContextIntents.ForMcp)}.");
        var budget = McpArguments.Number(call.Arguments, "budget_tokens", ContextIntents.DefaultBudget(intent), ContextEngine.MinBudget,
            ContextEngine.MaxBudget);
        var focus = McpArguments.Text(call.Arguments, "focus", ContextFocusInput.MaxLength);
        var question = McpArguments.Text(call.Arguments, "question", ContextQuestions.MaxLength);
        var workspace = workspaces();
        var project = Resolve(workspace, call.Arguments);
        var package = await context!(workspace).ComposeAsync(project.ProjectId, intent, budget, focus, call.Ct,
            destination: new ContextDestination(ContextChannels.McpTool, call.Client), question: question);
        // A trilha guarda o que foi entregue e em qual versão; o pacote não lê conteúdo de arquivo nem de fonte externa. Do foco, só o tipo
        // (arquivo, pasta ou item): o valor pode ser um caminho que a pessoa não quer ver na trilha. A pergunta nem o tipo vão para a trilha.
        Audit(project.ProjectId, ContextBootstrapTool.Name, call.Client, package.Items.Count, [package.ContextVersion], intent, package.Focus?.Kind);
        return ContextBootstrapTool.Reply(package);
    }

    private McpReply RenderProjects()
    {
        var workspace = workspaces();
        var resolver = new McpProjectResolver(workspace, workingDirectory, scope);
        var projects = resolver.Projects();
        var current = resolver.Current()?.ProjectId;
        var structured = new JsonObject
        {
            ["projects"] = new JsonArray(projects.Select(project => (JsonNode)new JsonObject
            {
                ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["stableId"] = workspace.StableIdOf(project.ProjectId),
                ["path"] = project.DisplayPath, ["current"] = project.ProjectId == current
            }).ToArray()),
            ["currentProjectId"] = current
        };
        if (projects.Count == 0)
            return new McpReply("Nenhum dos projetos desta conexão está aberto no Spock. Abra a pasta no aplicativo ou ajuste o --project da configuração.", structured);
        return new McpReply(string.Join("\n", projects
            .Select(project => $"- {project.DisplayName} · id {project.ProjectId}" +
                               (workspace.StableIdOf(project.ProjectId) is { } stable ? $" · projeto {stable}" : "") +
                               $" · {project.DisplayPath}{(project.ProjectId == current ? " (pasta atual)" : "")}")
            .Prepend("Projetos disponíveis para esta conexão:")), structured);
    }

    private async Task<McpReply> RenderBriefingAsync(McpCall call)
    {
        var maxChars = McpArguments.Number(call.Arguments, "max_chars", DefaultBriefingChars, MinChars, MaxChars);
        var workspace = workspaces();
        var project = Resolve(workspace, call.Arguments);
        var profile = profiles.Read(project.ProjectId);
        // Só o índice que o aplicativo montou, sem modelo nem rede: sem índice ou sem a busca nesta instalação, o resumo sai sem a linha.
        var codeLanguage = search is null || indexRoot is null ? null : await new ProjectCodeLanguage(search, indexRoot).ReadAsync(project.ProjectId, call.Ct);
        var harness = Harness(workspace, project.ProjectId);
        var recorded = new DecisionMemory(workspace, decisions).Documents(project.ProjectId);
        var sections = ProjectBriefing.Sections(project, profile, harness, recorded, Management(workspace, project.ProjectId), management is not null, codeLanguage).ToList();
        Audit(project.ProjectId, Briefing.Name, call.Client, sections.Count, []);
        var (kept, truncated) = McpText.Split(sections, maxChars);
        return new McpReply(McpText.Fit(sections, maxChars, "Peça de novo com max_chars maior se precisar do resto."), new JsonObject
        {
            ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["path"] = project.DisplayPath,
            ["technologies"] = new JsonArray((profile?.Technologies ?? []).Select(technology => (JsonNode)new JsonObject
            {
                ["id"] = technology.Id, ["name"] = technology.Name, ["category"] = technology.Category,
                ["versions"] = McpSchema.StringArray(technology.Versions), ["roots"] = McpSchema.StringArray(technology.Roots),
                ["confidence"] = ConfidenceText.Of(technology.Confidence)
            }).ToArray()),
            ["analyzedAt"] = profile?.AnalyzedAt.ToString("O"),
            ["codeLanguage"] = codeLanguage,
            ["tooling"] = new JsonArray((profile?.Tooling ?? []).Select(tool => (JsonNode)new JsonObject
            {
                ["kind"] = tool.Kind, ["name"] = tool.Name, ["command"] = tool.Command
            }).ToArray()),
            ["harness"] = harness is null ? null : new JsonObject
            {
                ["applied"] = harness.Applied, ["aiEnvironment"] = harness.AiEnvironment, ["specificationVersion"] = harness.SpecificationVersion,
                ["intact"] = harness.Intact, ["kept"] = harness.Kept, ["modified"] = harness.Modified, ["missing"] = harness.Missing
            },
            ["decisions"] = new JsonObject { ["total"] = recorded.Count, ["shown"] = Math.Min(ProjectBriefing.Decisions, recorded.Count) },
            ["sections"] = McpSchema.StringArray(kept),
            ["truncated"] = truncated
        });
    }

    private McpReply RenderDecisions(McpCall call)
    {
        var limit = McpArguments.Number(call.Arguments, "limit", DefaultDecisions, 1, MaxDecisions);
        var query = McpArguments.Text(call.Arguments, "query", MaxQuery);
        var workspace = workspaces();
        var project = Resolve(workspace, call.Arguments);
        var found = new DecisionMemory(workspace, decisions).Documents(project.ProjectId)
            .Where(item => query is null || item.Text.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Take(limit)
            .Select(item => item.Text)
            .ToList();
        Audit(project.ProjectId, Decisions.Name, call.Client, found.Count, []);
        var (kept, truncated) = McpText.Split(found, MaxChars);
        var structured = new JsonObject
        {
            ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["query"] = query,
            ["decisions"] = McpSchema.StringArray(kept), ["truncated"] = truncated
        };
        if (found.Count == 0)
            return new McpReply(query is null ? $"Nenhuma decisão registrada em {project.DisplayName}." : $"Nenhuma decisão de {project.DisplayName} fala de '{query}'.", structured);
        return new McpReply(McpText.Fit(found, MaxChars, "Use 'query' ou um 'limit' menor para trazer o que falta."), structured);
    }

    // Prompt Intelligence v1: mesmo índice do search_project; o pedido original volta intacto (só redação de segredos).
    private async Task<McpReply> RenderPromptBriefAsync(McpCall call)
    {
        var request = PromptBriefComposer.NormalizeRequest(McpArguments.Text(call.Arguments, "request", PromptBriefComposer.MaxRequest));
        var limit = McpArguments.Number(call.Arguments, "limit", PromptBriefComposer.DefaultLimit, 1, PromptBriefComposer.MaxEvidence);
        var workspace = workspaces();
        var project = Resolve(workspace, call.Arguments);
        if (search is null || indexRoot is null)
            throw new McpToolException("A busca no índice não está disponível nesta instalação do Spock.", McpErrorCodes.Unavailable);

        var found = await new ProjectIndexSearch(files, decisions, search, indexRoot, registry, shared, executions)
            .SearchAsync(workspace, project.ProjectId, request, limit, ProjectStacks(project.ProjectId), call.Ct,
                origin: new SearchOrigin(SearchOrigins.IdePromptBrief, call.Client));
        var brief = PromptBriefComposer.Compose(project.ProjectId, project.DisplayName, request, found);
        Audit(project.ProjectId, PromptBriefTool.Name, call.Client, brief.Evidence.Count, brief.Evidence.Select(item => item.Path).ToList());
        return PromptBriefTool.Reply(brief);
    }

    // A conferência de cada trecho contra as regras de agora, e o que sai e o que não sai, é de ProjectIndexSearch: a evidência por foco do
    // Context Engine usa a mesma.
    private async Task<McpReply> RenderSearchAsync(McpCall call)
    {
        var query = McpArguments.Text(call.Arguments, "query", MaxSearchQuery) ?? throw new McpToolException("Informe 'query' com o que procurar no projeto.");
        var limit = McpArguments.Number(call.Arguments, "limit", DefaultResults, 1, MaxResults);
        var workspace = workspaces();
        var project = Resolve(workspace, call.Arguments);
        if (search is null || indexRoot is null) throw new McpToolException("A busca no índice não está disponível nesta instalação do Spock.", McpErrorCodes.Unavailable);

        var found = await new ProjectIndexSearch(files, decisions, search, indexRoot, registry, shared, executions)
            .SearchAsync(workspace, project.ProjectId, query, limit, ProjectStacks(project.ProjectId), call.Ct, origin: new SearchOrigin(SearchOrigins.IdeSearch, call.Client));
        var state = upkeep?.State(project.ProjectId) ?? IdeIndexState.NotChecked;
        var freshness = await IndexFreshnessNoteAsync(workspace, project.ProjectId, call.Ct);
        // O aviso é de quem perguntou num idioma e achou o código em outro: não muda o que a busca devolve, só diz como perguntar melhor.
        var languageNote = CodeLanguages.MismatchNote(found.Language);
        string Note() => languageNote is null ? "" : $" {languageNote}";
        string Stale() => IndexNote(state) + freshness + Note();
        JsonObject Structured(IReadOnlyList<JsonNode> shown, int hidden, bool cut) => new()
        {
            ["projectId"] = project.ProjectId, ["name"] = project.DisplayName, ["query"] = query, ["indexed"] = found.Indexed,
            ["results"] = new JsonArray(shown.ToArray()), ["withheld"] = hidden, ["truncated"] = cut, ["languageNote"] = languageNote
        };
        // A busca que voltou vazia também fica na trilha: só a contagem (zero) e nenhum caminho; o texto procurado nunca entra.
        if (found.Found == 0)
        {
            Audit(project.ProjectId, Search.Name, call.Client, 0, []);
            return new McpReply(found.Indexed
                ? $"Nada no índice de {project.DisplayName} casa com '{query}'. Tente nomes de classes, métodos, ids de requisito ou termos do domínio.{Stale()}"
                : NotIndexed(project.DisplayName, state) + freshness,
                Structured([], 0, false));
        }

        var blocks = new List<string>();
        var results = new List<JsonNode>();
        foreach (var hit in found.Delivered)
        {
            blocks.Add(Render(hit));
            results.Add(new JsonObject
            {
                ["path"] = hit.Path, ["startLine"] = hit.StartLine, ["heading"] = hit.Heading.Length > 0 ? hit.Heading : null, ["stale"] = hit.Stale,
                ["indexedAt"] = hit.IndexedAt?.ToString("O"), ["classification"] = Classification(hit.Kind), ["body"] = hit.Body.TrimEnd(),
                ["staleVia"] = new JsonArray([.. (hit.StaleVia ?? []).Select(path => (JsonNode)JsonValue.Create(path)!)]),
                ["endLine"] = hit.EndLine, ["score"] = hit.Score, ["channel"] = hit.Channel
            });
        }

        if (blocks.Count == 0)
        {
            Audit(project.ProjectId, Search.Name, call.Client, 0, []);
            return new McpReply($"Os {found.Found} trechos que casam com '{query}' ficaram de fora: os arquivos saíram das regras de conhecimento, não existem mais ou vêm de uma fonte externa.{Note()}",
                Structured([], found.Withheld, false));
        }

        var header = $"{Count(blocks.Count, "trecho", "trechos")} do índice de {project.DisplayName} para '{query}', do mais ao menos relevante.";
        if (found.Withheld > 0)
            header += $" {Count(found.Withheld, "trecho ficou", "trechos ficaram")} de fora: o arquivo saiu das regras de conhecimento, não existe mais ou vem de uma fonte externa.";
        header += Stale();
        Audit(project.ProjectId, Search.Name, call.Client, blocks.Count, found.Delivered.Select(hit => hit.Path).ToList());
        // O JSON leva os trechos que o texto entrega inteiros (o cabeçalho conta como o primeiro bloco), não mais que isso.
        var (kept, truncated) = McpText.Split(blocks.Prepend(header), MaxChars);
        return new McpReply(McpText.Fit(blocks.Prepend(header), MaxChars, "Peça um 'limit' menor ou uma busca mais específica."),
            Structured(results.Take(Math.Max(0, kept.Count - 1)).ToList(), found.Withheld, truncated));
    }

    // "Quem usa X?": o mapa estrutural do índice, com a linha confirmada no arquivo. Só lê; não entra no histórico de buscas.
    private async Task<McpReply> RenderImpactAsync(McpCall call)
    {
        var target = McpArguments.Text(call.Arguments, "target", ProjectImpact.MaxTarget);
        if (ProjectImpact.Check(target) is { } problem) throw new McpToolException(problem);
        var query = ImpactTool.Query(call.Arguments);
        var workspace = workspaces();
        var project = Resolve(workspace, call.Arguments);
        if (search is null || indexRoot is null) throw new McpToolException("O mapa do índice não está disponível nesta instalação do Spock.", McpErrorCodes.Unavailable);

        var mentions = new ProjectIndexSearch(files, decisions, search, indexRoot, registry, shared);
        var report = await new ProjectImpact(files, search, indexRoot, mentions).AnalyzeAsync(workspace, project.ProjectId, target!, query, call.Ct);
        var notes = new List<string>();
        if (IndexNote(upkeep?.State(project.ProjectId) ?? IdeIndexState.NotChecked).Trim() is { Length: > 0 } upkeepNote)
            notes.Add(upkeepNote);
        if ((await IndexFreshnessNoteAsync(workspace, project.ProjectId, call.Ct)).Trim() is { Length: > 0 } gitNote)
            notes.Add(gitNote.Trim());
        if (notes.Count > 0)
            report = report with { Limitations = [.. report.Limitations, .. notes] };
        // A trilha guarda os arquivos entregues, não o alvo pedido.
        Audit(project.ProjectId, ImpactTool.Name, call.Client, report.Dependents.Count + report.Reach.Tests.Count,
            [.. report.Definitions.Select(item => item.Path), .. report.Dependents.Select(item => item.Path), .. report.Reach.Tests.Select(item => item.Path)]);
        return ImpactTool.Reply(project.ProjectId, project.DisplayName, target!, report);
    }

    // O que cada trecho tem de velho já sai no próprio trecho; isto é o que a busca não tem como mostrar: o que ainda não entrou no índice.
    private static string IndexNote(IdeIndexState state) => state switch
    {
        IdeIndexState.Running => " A atualização do índice ainda não terminou: o que mudou há pouco pode não aparecer. Repita a busca em instantes.",
        IdeIndexState.Failed => " O índice não pôde ser conferido agora: o que mudou desde a última conferência pode não aparecer. Chame spock_boot com capabilityId engineering.knowledge_refresh.",
        IdeIndexState.Partial => " O índice está incompleto: parte das fontes do projeto ainda não foi indexada. Chame spock_boot com capabilityId engineering.knowledge_refresh.",
        _ => ""
    };

    private async Task<string> IndexFreshnessNoteAsync(WorkspaceAuthorizer workspace, string projectId, CancellationToken ct)
    {
        if (indexCheck is null) return "";
        try
        {
            var freshness = await indexCheck(workspace).CheckAsync(projectId, ct);
            if (freshness.State is IndexStates.Current or IndexStates.Unknown) return "";
            upkeep?.Invalidate(projectId);
            return $" {freshness.Message} Chame spock_boot com capabilityId engineering.knowledge_refresh (ou busque de novo) para atualizar o índice.";
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    private static string NotIndexed(string name, IdeIndexState state) => state switch
    {
        IdeIndexState.Running =>
            $"O índice de {name} está sendo montado agora, a pedido desta busca. Num projeto grande leva alguns minutos: repita a busca em instantes.",
        IdeIndexState.Failed =>
            $"O Spock não conseguiu montar o índice de {name} agora. Chame spock_boot com capabilityId engineering.knowledge_refresh, ou no aplicativo use Conhecimento → Atualizar agora.",
        _ => $"O índice de {name} ainda não foi montado. A próxima busca tenta montar; ou chame spock_boot com capabilityId engineering.knowledge_refresh."
    };

    private static string Classification(IndexedHitKind kind) => kind switch
    {
        IndexedHitKind.Decision => ContextClassifications.Approved,
        IndexedHitKind.Knowledge => ContextClassifications.Approved,
        IndexedHitKind.Reference => ContextClassifications.Reference,
        IndexedHitKind.Shared => ContextClassifications.Reference,
        IndexedHitKind.Analysis => ContextClassifications.Calculated,
        IndexedHitKind.Work => ContextClassifications.Calculated,
        _ => ContextClassifications.Discovered
    };

    private static string Render(IndexedHit hit)
    {
        var title = hit.Kind == IndexedHitKind.Decision ? "## Decisão registrada no Spock"
            : hit.Kind == IndexedHitKind.Knowledge ? "## Conhecimento aprovado neste projeto"
            : hit.Kind == IndexedHitKind.Shared ? "## Conhecimento promovido de outro projeto seu (referência, não convenção deste projeto)"
            : hit.Kind == IndexedHitKind.Reference ? $"## Referência da Organização{(hit.Heading.Length > 0 ? $" · {hit.Heading}" : "")}"
            : hit.Kind == IndexedHitKind.Analysis ? $"## Análise de arquitetura deste projeto{(hit.Heading.Length > 0 ? $" · {hit.Heading}" : "")}"
            : hit.Kind == IndexedHitKind.Work ? $"## Registro do Spock{(hit.Heading.Length > 0 ? $" · {hit.Heading}" : "")}"
            : $"## {hit.Path}:{hit.StartLine}{(hit.Heading.Length > 0 ? $" · {hit.Heading}" : "")}";
        var warning = hit.Stale ? "\n(O arquivo mudou depois da indexação: confira no disco antes de confiar neste trecho.)" : "";
        if (hit.StaleVia is { Count: > 0 } via)
            warning += $"\n(Este arquivo depende de {string.Join(", ", via.Take(3))}{(via.Count > 3 ? $" e mais {via.Count - 3}" : "")}, que mudou depois da indexação: o trecho pode estar defasado.)";
        return $"{title}{warning}\n{hit.Body.TrimEnd()}";
    }

    private void Audit(string projectId, string tool, string? client, int items, IReadOnlyList<string> paths, string? intent = null, string? focus = null)
    {
        if (audit is null) return;
        var unique = paths.Distinct(StringComparer.Ordinal).ToList();
        var detail = new JsonObject
        {
            ["projectId"] = projectId,
            ["tool"] = tool,
            ["items"] = items,
            ["paths"] = new JsonArray(unique.Take(MaxAuditedPaths).Select(path => (JsonNode)path).ToArray()),
            ["files"] = unique.Count
        };
        if (client is not null) detail["client"] = client;
        // O bootstrap não grava a intenção, como sempre: o registro dele continua igual; só as outras dizem qual leram.
        if (intent is not null and not ContextIntents.Bootstrap) detail["intent"] = intent;
        if (focus is not null) detail["focus"] = focus;
        audit.Record(ReadAction, detail);
    }

    private AuthorizedProject Resolve(WorkspaceAuthorizer workspace, JsonObject args) =>
        new McpProjectResolver(workspace, workingDirectory, scope).Resolve(McpArguments.Text(args, "project", MaxProjectArgument));

    private HarnessStatus? Harness(WorkspaceAuthorizer workspace, string projectId)
    {
        try
        {
            return new HarnessStatusService(workspace, files, clock).Inspect(projectId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private ManagementSnapshot? Management(WorkspaceAuthorizer workspace, string projectId)
    {
        if (management is null) return null;
        try
        {
            var service = management(workspace);
            return new ManagementSnapshot(service.Metrics(projectId, null), service.Risks(projectId), service.Milestones(projectId));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static string Count(int value, string one, string many) => $"{value} {(value == 1 ? one : many)}";

    [GeneratedRegex("^REF-[A-Z]+[0-9]+$", RegexOptions.IgnoreCase)]
    private static partial Regex ReferenceId();

    [GeneratedRegex("^[a-z0-9-]{1,40}$")]
    private static partial Regex TechnologyId();
}
