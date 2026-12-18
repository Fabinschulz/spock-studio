using Mariliz.Application.Context;
using Mariliz.Application.Design;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Registry;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Boot;

/// <summary>
/// Lê do projeto o que o brief precisa e <see cref="TaskBriefComposer"/> não sabe: os arquivos citados que existem, as evidências do índice, as
/// versões do perfil e a política do Harness. Só lê. A leitura do índice tem orçamento de tempo: um índice lento ou fora do ar vira uma
/// limitação com código <c>[CODE]</c> e o brief sai com o que se tem, em vez de segurar ou derrubar o <c>spock_boot</c>.
/// </summary>
public sealed partial class TaskBriefReader(PromptBriefService? prompts, ITechnologyProfileStore? profiles, HarnessStatusService? harness, TimeSpan? budget = null,
    IKnowledgeStore? knowledge = null, IProjectFilesFactory? files = null)
{
    public static readonly TimeSpan DefaultBudget = TimeSpan.FromSeconds(8);
    private const int MaxPolicyLines = 4;
    private const int MaxVersions = 5;

    public async Task<TaskBrief> ComposeAsync(WorkspaceAuthorizer workspace, string projectId, string request, CancellationToken ct)
    {
        var read = TaskSignalReader.Read(request);
        var limitations = new List<string>();
        var root = workspace.RequireRoot(projectId);
        var existing = read.CitedPaths.Where(path => Exists(root, path)).ToList();

        var evidence = await EvidenceAsync(projectId, request, limitations, ct);
        var constraints = Constraints(projectId, limitations);
        // A decisão de design system do projeto chega ao agente junto das demais restrições, sem ele precisar procurá-la.
        if (InterfaceDecision.ReadFrom(root) is { } design) constraints.AddRange(UiKitGuidance.TaskConstraints(design));
        constraints.AddRange(LayoutConstraints(root, request));
        return TaskBriefComposer.Compose(request, new TaskBriefSources(existing, evidence, constraints, limitations, PendingProposals(projectId)));
    }

    // O formato da interface chega ao agente sem a pessoa pedir: a análise gravada no desenho ou, se o projeto ainda não a tem, a calculada agora dos artefatos e do código.
    // Só para projetos com frontend e para pedidos de interface; um pedido de backend não recebe o formato.
    private IReadOnlyList<string> LayoutConstraints(string root, string request)
    {
        if (files is null || !InterfaceRequest(request)) return [];
        try
        {
            var project = files.Open(root);
            var hasFrontend = InterfaceDecision.Read(project) is not null || InterfaceLayout.Read(project) is not null || InterfaceSignalReader.Existing(project) is not null;
            return hasFrontend ? InterfaceLayoutGuidance.TaskConstraints(InterfaceLayouts.Resolve(project), request) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\b(tela|telas|p[aá]gina|interface|ui|frontend|front-end|componente|formul[aá]rio|lista|listagem|tabela|menu|navega\w*|layout|modal|drawer|gaveta|filtro\w*|cadastro|painel|dashboard|screen|page|form|sidebar)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex InterfaceWords();

    internal static bool InterfaceRequest(string request) => InterfaceWords().IsMatch(request);

    // A fila que a ferramenta de proposta respeita: o lembrete do brief diz o que existe de verdade, e não promete o que a ferramenta vai recusar.
    private int? PendingProposals(string projectId)
    {
        if (knowledge is null) return null;
        try
        {
            return knowledge.List(projectId).Count(entry => entry.State == KnowledgeStates.Candidate && entry.Origin.Source == KnowledgeProposeTool.IdeSource);
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task<IReadOnlyList<TaskBriefEvidence>?> EvidenceAsync(string projectId, string request, List<string> limitations, CancellationToken ct)
    {
        if (prompts is null)
        {
            limitations.Add($"[{McpUnavailable}] O índice de conhecimento não está disponível nesta sessão: o brief sai sem evidências.");
            return null;
        }

        var window = budget ?? DefaultBudget;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(window);
        try
        {
            var found = await prompts.ComposeAsync(projectId, request, ContextConsumer.Ide, TaskBriefComposer.MaxEvidence, timeout.Token);
            if (!found.Indexed)
            {
                limitations.Add("[INDEX_NOT_BUILT] O índice do projeto ainda não foi montado (o Spock o monta ao abrir o projeto no aplicativo): sem evidências.");
                return null;
            }
            if (found.Evidence.Count == 0)
                limitations.Add("[NO_EVIDENCE] Nada no índice casou com o pedido; o brief não inventa escopo. Refine com spock_search_project.");
            return [.. found.Evidence.Select(item => new TaskBriefEvidence(item.Path, item.StartLine, item.Heading))];
        }
        // O cliente desistiu: não há a quem responder.
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            limitations.Add($"[CONTEXT_TIMEOUT] O índice demorou mais de {(int)Math.Ceiling(window.TotalSeconds)} s: o brief sai sem evidências. Chame spock_search_project ou spock_context_bootstrap com foco.");
            return null;
        }
        catch (EngineException ex)
        {
            limitations.Add($"[{ex.Code}] Não foi possível ler o índice do projeto agora: o brief sai sem evidências.");
            return null;
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException)
        {
            limitations.Add($"[{McpInternal}] Falha ao ler o índice do projeto ({ex.GetType().Name}): o brief sai sem evidências.");
            return null;
        }
    }

    private List<string> Constraints(string projectId, List<string> limitations)
    {
        var constraints = new List<string>();
        if (profiles is null || profiles.Read(projectId) is not { } profile)
            limitations.Add("Perfil tecnológico ausente: sem as versões do projeto para limitar o código novo. A pessoa analisa o projeto no Spock.");
        else
            foreach (var technology in profile.Technologies.Where(item => item.Versions.Count > 0).Take(MaxVersions))
                constraints.Add($"{technology.Name} {string.Join(" / ", technology.Versions)}: não use recurso de versão mais nova que a do projeto.");

        if (harness is null) return constraints;
        if (!harness.Inspect(projectId).Applied)
        {
            limitations.Add("Harness não aplicado neste projeto: sem as regras e a política dos agentes. A pessoa aplica o Harness na tela Configurar.");
            return constraints;
        }
        constraints.Add("Siga as regras do Harness do projeto (CLAUDE.md, AGENTS.md e spock.yaml).");
        foreach (var rule in AgentPolicyService.Read().Rules.Where(rule => rule.Decision is "deny" or "ask").Take(MaxPolicyLines))
            constraints.Add($"Política dos agentes ({(rule.Decision == "deny" ? "bloqueado" : "pede confirmação")}): {rule.Plain}");
        return constraints;
    }

    // Só relativo à raiz autorizada: o caminho citado pelo agente nunca sai dela.
    private static bool Exists(string root, string relative)
    {
        try
        {
            var full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            var rooted = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(rooted, StringComparison.OrdinalIgnoreCase) && (File.Exists(full) || Directory.Exists(full));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }

    private const string McpUnavailable = "CONTEXT_UNAVAILABLE";
    private const string McpInternal = "INTERNAL_ERROR";
}
