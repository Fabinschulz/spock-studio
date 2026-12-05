using Mariliz.Application.Context;
using Mariliz.Application.Ports;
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
    KnowledgeMapHistory History);

/// <summary>
/// As contagens do mapa estrutural e do histórico que o índice guarda, para a tela Conhecimento. Só lê: se a inteligência local não está
/// ligada, responde "unavailable" sem subir o processo Python (abrir a tela não o inicia).
/// </summary>
public sealed class ProjectMapService(WorkspaceAuthorizer workspace, IAiRuntime runtime, ProjectStructureMap map, IKnowledgeScanStore? scans = null)
{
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
            summary.Runs, summary.Reviews, summary.Releases, new KnowledgeMapHistory(summary.Commits, summary.Touches, head, scan?.ActivityReadAt));
    }

    private static int Link(MapSummary summary, string kind) => summary.Links.GetValueOrDefault(kind);

    private static ProjectKnowledgeMap Empty(string projectId, string state, string? head, KnowledgeScan? scan) =>
        new(projectId, state, 0, new KnowledgeMapRelations(0, 0, 0), [], 0, ProjectStructureMap.MaxDependents, new KnowledgeMapLinks(0, 0, 0, 0), 0, 0, 0,
            new KnowledgeMapHistory(0, 0, head, scan?.ActivityReadAt));
}
