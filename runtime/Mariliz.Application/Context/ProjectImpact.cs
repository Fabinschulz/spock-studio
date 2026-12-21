using System.Text.RegularExpressions;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Context;

/// <summary>
/// Quem é afetado se um arquivo ou um nome de código mudar: os arquivos que dependem dele pelo mapa estrutural do índice, até a profundidade pedida
/// (um salto por padrão, que é o resultado de sempre), com a força de cada caminho, o que o mapa não vê e o que os tetos cortaram, mais a linha em que o
/// nome aparece (lida do arquivo no disco, pelas mesmas regras de conhecimento da busca) e, como complemento, os arquivos em que a busca por texto acha o
/// nome inteiro. Só lê. Não é análise de chamadas: o relatório diz o que o mapa não vê.
/// </summary>
/// <remarks>
/// Orquestra e nada mais: o alvo vira sementes em <see cref="ImpactTargets"/>, a travessia é do motor (<see cref="ProjectStructureMap.ReachAsync"/>), a
/// escolha do que mostrar é de <see cref="ImpactDependents"/> e as linhas são de <see cref="ImpactLines"/>. Um salto e a travessia são a mesma pergunta
/// ao motor, com o teto por salto de um salto igual ao que o índice guarda (<see cref="ProjectStructureMap.MaxDependents"/>), para o padrão não perder
/// dependente que a lista de antes mostrava.
/// </remarks>
public sealed class ProjectImpact(IProjectFilesFactory files, IKnowledgeSearchRuntime runtime, string indexRoot, ProjectIndexSearch? mentions = null)
{
    public const int DefaultLimit = 15;
    public const int MaxLimit = 30;
    public const int MaxTarget = 200;
    private const int MentionsAsked = 10;

    /// <summary>O motivo de o alvo não servir, ou nulo quando é um arquivo do projeto ou um nome de código.</summary>
    public static string? Check(string? target) => ImpactTargets.Check(target);

    public Task<ImpactReport> AnalyzeAsync(WorkspaceAuthorizer workspace, string projectId, string target, int limit, CancellationToken ct) =>
        AnalyzeAsync(workspace, projectId, target, new ImpactQuery(limit), ct);

    public async Task<ImpactReport> AnalyzeAsync(WorkspaceAuthorizer workspace, string projectId, string target, ImpactQuery query, CancellationToken ct)
    {
        var root = workspace.RequireRoot(projectId);
        var disk = files.Open(root);
        var map = new ProjectStructureMap(runtime, indexRoot);
        var resolution = await ImpactTargets.ResolveAsync(disk, map, projectId, ImpactTargets.Normalize(target), ct);
        if (resolution.Early is { } early) return early;
        var found = resolution.Target!;
        query = query with { Depth = Math.Clamp(query.Depth, 1, ReachQuery.MaxDepth) };

        var scan = ImpactLines.IsGeneric(found.Name) && found.Mode == ImpactModes.File ? null : ImpactLines.Word(found.Name);
        var reach = await map.ReachAsync(projectId, found.Seeds, ct, AsReach(query), root);
        var visible = reach is null ? null : ImpactVisibility.Read(disk, reach, found.Seeds);
        var selection = reach is null ? ImpactSelection.Empty : ImpactDependents.Select(reach, visible!, query, scan);

        var shown = new List<ImpactDependent>(selection.Dependents);
        var total = selection.Total;
        var mentionLimitations = new List<string>();
        var hasMentions = false;
        if (mentions is not null && shown.Count < query.Limit && scan is not null && found.Name.Length >= 3)
        {
            var (mentioned, stale) = await MentionsAsync(workspace, projectId, found.Name, scan, found.Seeds.ToHashSet(StringComparer.Ordinal), selection.Related, ct);
            hasMentions = mentioned.Count > 0;
            total += mentioned.Count;
            shown.AddRange(mentioned.Take(query.Limit - shown.Count));
            if (stale > 0) mentionLimitations.Add($"{stale} arquivo(s) com menção ficaram de fora porque mudaram depois da indexação: a linha do índice podia estar errada.");
        }

        var withheld = found.Withheld + selection.Withheld;
        var limitations = Limitations(found, reach, query, scan, mentionLimitations, hasMentions, selection, withheld);
        return new ImpactReport(found.Mode, true, found.Definitions, shown, total, withheld, [.. limitations.Distinct(StringComparer.Ordinal)], Reach(reach, visible, selection, query));
    }

    // Um salto pede o teto do índice (200); mais de um usa os tetos que a régua do impacto mediu (100 por salto, 300 no total), que é o que dá o tempo.
    private static ReachQuery AsReach(ImpactQuery query) => query.Depth == 1
        ? new ReachQuery(1, null, query.MinConfidence, ProjectStructureMap.MaxDependents, ProjectStructureMap.MaxDependents)
        : new ReachQuery(query.Depth, null, query.MinConfidence);

    // A ordem é a de sempre num salto: a frase do mapa e a das linhas na frente, o que cada situação disse depois, e o resto no fim.
    private static List<string> Limitations(
        ImpactTarget found, ReachResult? reach, ImpactQuery query, Regex? scan, List<string> mentionLimitations, bool hasMentions, ImpactSelection selection, int withheld)
    {
        var limitations = new List<string>();
        if (reach is null) limitations.Add("O mapa estrutural não respondeu: só há menções por texto.");
        else if (reach.BlindSpots.FirstOrDefault(spot => spot.Kind == BlindSpotKinds.Approximation) is { } approximation) limitations.Add(approximation.Detail);
        if (scan is not null)
            limitations.Add(found.Mode == ImpactModes.File
                ? $"Como o alvo é um arquivo, as linhas são onde o nome dele ('{found.Name}') aparece como palavra inteira; quem o usa por outro nome declarado nele sai sem linha."
                : $"As linhas são do arquivo no disco agora, onde '{found.Name}' aparece como palavra inteira (até {ImpactLines.MaxPerFile} por arquivo). Arquivo sem linha: o mapa o liga por outro nome declarado nele, ou ele mudou depois da indexação.");
        limitations.AddRange(found.Limitations);
        if (reach?.BlindSpots.Any(spot => spot.Kind == BlindSpotKinds.DependentsCut) is true)
            limitations.Add($"O índice guarda só os primeiros {ProjectStructureMap.MaxDependents} dependentes de um arquivo: há mais do que a lista mostra.");
        if (scan is null) limitations.Add($"O nome do arquivo ('{found.Name}') é genérico demais para procurar linhas: os dependentes saem sem linha.");
        limitations.AddRange(mentionLimitations);
        if (hasMentions) limitations.Add("Itens 'mention' vêm da busca por texto, só pela palavra inteira: mostram que o nome aparece no arquivo, não que o código o usa.");
        if (selection.Total + selection.TestsTotal == 0 && reach is not null)
            limitations.Add($"Nenhum arquivo do mapa depende de '{found.Name}'. Isso não prova que ninguém usa: confirme com spock_search_project e lendo o código.");
        if (withheld > 0) limitations.Add($"{withheld} arquivo(s) ligados pelo mapa ficaram de fora: saíram das regras de conhecimento do projeto ou não existem mais.");
        if (reach is not null && !query.IsDefault)
        {
            limitations.AddRange(reach.Limitations);
            if (found.Mode == ImpactModes.Symbol)
                limitations.Add("O símbolo vale pelos arquivos que o declaram: o alcance é o do arquivo inteiro, não só do símbolo, e um diff ainda não é alvo.");
        }
        return limitations;
    }

    private static ImpactReach Reach(ReachResult? reach, ImpactVisibility? visible, ImpactSelection selection, ImpactQuery query) =>
        reach is null || visible is null
            ? ImpactReach.NothingSearched("O mapa estrutural não respondeu: nada foi procurado nele.")
            : new ImpactReach(
                reach.Depth, reach.GraphRevision, selection.Tests, selection.TestsTotal, reach.Cut,
                new ReachStale(reach.Stale.Checked, [.. reach.Stale.Files.Where(visible.Allows)]),
                [.. reach.BlindSpots.Where(spot => !ImpactVisibility.IsAboutFile(spot) || visible.Allows(spot.Where!))]);

    private async Task<(IReadOnlyList<ImpactDependent> Found, int Stale)> MentionsAsync(WorkspaceAuthorizer workspace, string projectId, string name, Regex scan,
        IReadOnlySet<string> definitions, IReadOnlySet<string> related, CancellationToken ct)
    {
        var result = await mentions!.ProbeAsync(workspace, projectId, name, MentionsAsked, [], ct);
        var found = new List<ImpactDependent>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var stale = 0;
        foreach (var hit in result.Delivered.Where(hit => hit.Kind == IndexedHitKind.File && !definitions.Contains(hit.Path) && !related.Contains(hit.Path)))
        {
            if (!seen.Add(hit.Path)) continue;
            if (hit.Stale)
            {
                stale++;
                continue;
            }
            if (ImpactLines.Matching(hit.Body, scan, hit.StartLine) is { Count: > 0 } lines) found.Add(new ImpactDependent(hit.Path, ImpactKinds.Mention, lines));
        }
        return (found, stale);
    }
}
