using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Engineering;

public static class KnowledgeMapStates
{
    /// <summary>O índice respondeu com as contagens.</summary>
    public const string Read = "read";

    /// <summary>A inteligência local está desligada ou não respondeu: a tela não a liga só para contar.</summary>
    public const string Unavailable = "unavailable";

    /// <summary>A inteligência local está ligada, mas o projeto ainda não tem índice.</summary>
    public const string NotIndexed = "notIndexed";
}

public sealed record KnowledgeMapRelations(int Imports, int Uses, int Tests);

public sealed record KnowledgeMapLinks(int Changes, int Violates, int Anchors, int Includes);

/// <param name="Head">Até que commit o histórico do git está no índice (os dez primeiros caracteres).</param>
/// <param name="ReadAt">Quando o histórico chegou a esse commit; nulo se o motor ainda não o registrou.</param>
public sealed record KnowledgeMapHistory(int Commits, int Touches, string? Head, DateTimeOffset? ReadAt);

/// <param name="Unmapped">Linguagens de código no índice para as quais nenhum extrator liga arquivos: o mapa não vê as relações delas.</param>
/// <param name="DependentsCut">Arquivos com dependentes demais: o índice mostra só os primeiros <paramref name="DependentsLimit"/>.</param>
/// <param name="EdgesCut">Arquivos que passaram do teto de arestas do extrator: o índice guarda só as primeiras de cada um.</param>
/// <param name="EdgesDropped">Quantas arestas esse corte tirou, somando os arquivos.</param>
/// <param name="Ambiguous">Relações cuja chave leva a mais de um arquivo: o mapa as mostra, mas não sabe qual é a verdadeira.</param>
public sealed record ProjectKnowledgeMap(
    string ProjectId,
    string State,
    int Files,
    KnowledgeMapRelations Relations,
    IReadOnlyList<MapLanguage> Unmapped,
    int DependentsCut,
    int DependentsLimit,
    KnowledgeMapLinks Links,
    int Runs,
    int Reviews,
    int Releases,
    KnowledgeMapHistory History,
    int EdgesCut = 0,
    int EdgesDropped = 0,
    int Ambiguous = 0);

/// <param name="State">Como em <see cref="ProjectKnowledgeMap"/>: <c>read</c>, <c>unavailable</c> ou <c>notIndexed</c>.</param>
/// <param name="Overview">Os módulos e as relações entre eles; só quando nenhum módulo foi pedido.</param>
/// <param name="Module">Os arquivos do módulo pedido e as relações deles.</param>
public sealed record ProjectKnowledgeGraph(string ProjectId, string State, MapOverview? Overview, MapModule? Module);

/// <param name="Granularity">Sempre <c>month</c>; o campo existe para a tela não supor.</param>
/// <param name="AtCeiling">O índice tem exatamente o teto de commits da leitura do git: pode haver commits mais antigos que ele não guarda.</param>
public sealed record ProjectKnowledgeSeries(
    string ProjectId, string State, string Granularity, string? From, string? To, int Commits, int Undated, bool AtCeiling,
    IReadOnlyList<MapSeriesMonth> Project, IReadOnlyList<MapSeriesModule> Modules, int ModulesCut);

/// <param name="State">Como em <see cref="ProjectKnowledgeMap"/>: <c>read</c>, <c>unavailable</c> ou <c>notIndexed</c>.</param>
/// <param name="Report">O impacto do alvo, o mesmo que <c>spock_impact</c> devolve; nulo quando <paramref name="State"/> não é <c>read</c>.</param>
public sealed record ProjectKnowledgeReach(string ProjectId, string State, ImpactReport? Report);

/// <summary>
/// As contagens do mapa estrutural e do histórico que o índice guarda, para a tela Conhecimento. Só lê: se a inteligência local não está
/// ligada, responde "unavailable" sem subir o processo Python (abrir a tela não o inicia).
/// </summary>
public sealed class ProjectMapService(WorkspaceAuthorizer workspace, IAiRuntime runtime, ProjectStructureMap map, ProjectImpact impact, IKnowledgeScanStore? scans = null)
{
    /// <summary>
    /// O impacto de um arquivo para o painel do mapa: a travessia da <c>spock_impact</c> (<see cref="ProjectImpact"/>), com os testes alcançados e o teto de
    /// dependentes dela, sem a busca por texto (uma menção não é relação do mapa). Só lê o índice e, como o mapa, não liga a inteligência local.
    /// </summary>
    public async Task<ProjectKnowledgeReach> ReachAsync(string projectId, string target, int depth, CancellationToken ct)
    {
        workspace.RequireRoot(projectId);
        if (ProjectImpact.Check(target) is { } reason) throw new EngineException("INVALID_ARGUMENT", reason);
        if (runtime.Probe() != "ready") return new ProjectKnowledgeReach(projectId, KnowledgeMapStates.Unavailable, null);
        var report = await impact.AnalyzeAsync(workspace, projectId, target, new ImpactQuery(ProjectImpact.MaxLimit, depth, IncludeTests: true), ct);
        return report.Indexed
            ? new ProjectKnowledgeReach(projectId, KnowledgeMapStates.Read, report)
            : new ProjectKnowledgeReach(projectId, KnowledgeMapStates.NotIndexed, null);
    }

    public async Task<ProjectKnowledgeMap> ReadAsync(string projectId, CancellationToken ct)
    {
        workspace.RequireRoot(projectId);
        var scan = scans?.ReadScan(projectId);
        var head = scan?.ActivityHead is { Length: >= 10 } sha ? sha[..10] : null;
        if (runtime.Probe() != "ready") return Empty(projectId, KnowledgeMapStates.Unavailable, head, scan);
        if (await map.SummaryAsync(projectId, ct) is not { } summary) return Empty(projectId, KnowledgeMapStates.NotIndexed, head, scan);
        return new ProjectKnowledgeMap(projectId, KnowledgeMapStates.Read, summary.Files,
            new KnowledgeMapRelations(summary.Imports, summary.Uses, summary.Tests), summary.Unmapped, summary.DependentsCut, ProjectStructureMap.MaxDependents,
            new KnowledgeMapLinks(Link(summary, "changes"), Link(summary, "violates"), Link(summary, "anchors"), Link(summary, "includes")),
            summary.Runs, summary.Reviews, summary.Releases, new KnowledgeMapHistory(summary.Commits, summary.Touches, head, scan?.ActivityReadAt),
            summary.EdgesCut, summary.EdgesDropped, summary.Ambiguous);
    }

    /// <summary>
    /// O mapa para a tela, em dois níveis: sem <paramref name="module"/>, os módulos e o que liga um ao outro; com ele, os arquivos do módulo e as
    /// relações deles. Só lê o índice e, como as contagens, não liga a inteligência local para responder.
    /// </summary>
    public async Task<ProjectKnowledgeGraph> GraphAsync(string projectId, string? module, CancellationToken ct)
    {
        workspace.RequireRoot(projectId);
        if (module is not null && !ValidModule(module))
            throw new EngineException("INVALID_ARGUMENT", "O módulo precisa ser uma pasta do projeto, sem barra invertida nem '..'.");
        if (runtime.Probe() != "ready") return new ProjectKnowledgeGraph(projectId, KnowledgeMapStates.Unavailable, null, null);
        if (module is null)
            return await map.OverviewAsync(projectId, ct) is { } overview
                ? new ProjectKnowledgeGraph(projectId, KnowledgeMapStates.Read, overview, null)
                : new ProjectKnowledgeGraph(projectId, KnowledgeMapStates.NotIndexed, null, null);
        return await map.ModuleAsync(projectId, module, ct) is { } detail
            ? new ProjectKnowledgeGraph(projectId, KnowledgeMapStates.Read, null, detail)
            : new ProjectKnowledgeGraph(projectId, KnowledgeMapStates.NotIndexed, null, null);
    }

    /// <summary>
    /// Commits por mês do projeto e dos módulos mais ativos, lidos do índice. Só contagem, e, como o mapa, sem ligar a inteligência local:
    /// <c>atCeiling</c> diz que o índice tem exatamente o teto da leitura do git, então pode haver commits mais antigos fora dele.
    /// </summary>
    public async Task<ProjectKnowledgeSeries> SeriesAsync(string projectId, CancellationToken ct, int ceiling = GitHistoryReader.MaxCommits)
    {
        workspace.RequireRoot(projectId);
        if (runtime.Probe() != "ready") return Series(projectId, KnowledgeMapStates.Unavailable, null, ceiling);
        return await map.SeriesAsync(projectId, ct) is { } series
            ? Series(projectId, KnowledgeMapStates.Read, series, ceiling)
            : Series(projectId, KnowledgeMapStates.NotIndexed, null, ceiling);
    }

    private static ProjectKnowledgeSeries Series(string projectId, string state, MapSeries? series, int ceiling) =>
        new(projectId, state, "month", series?.From, series?.To, series?.Commits ?? 0, series?.Undated ?? 0,
            series is not null && series.Documents >= ceiling, series?.Project ?? [], series?.Modules ?? [], series?.ModulesCut ?? 0);

    private static bool ValidModule(string module) =>
        module.Length is > 0 and <= 500 && !module.Contains('\\') && !module.Split('/').Contains("..");

    private static int Link(MapSummary summary, string kind) => summary.Links.GetValueOrDefault(kind);

    private static ProjectKnowledgeMap Empty(string projectId, string state, string? head, KnowledgeScan? scan) =>
        new(projectId, state, 0, new KnowledgeMapRelations(0, 0, 0), [], 0, ProjectStructureMap.MaxDependents, new KnowledgeMapLinks(0, 0, 0, 0), 0, 0, 0,
            new KnowledgeMapHistory(0, 0, head, scan?.ActivityReadAt));
}
