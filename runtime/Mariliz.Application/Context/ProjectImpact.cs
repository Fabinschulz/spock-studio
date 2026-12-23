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
/// escolha do que mostrar é de <see cref="ImpactDependents"/> (pedida por <see cref="ImpactTravel"/>, que a revisão também usa) e as linhas são de <see cref="ImpactLines"/>. Um salto e a travessia são a mesma pergunta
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
        var travel = await ImpactTravel.ReadAsync(map, disk, projectId, root, found.Seeds, query, _ => scan, ct);
        var reach = travel.Result;
        var selection = travel.Selection;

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
        var report = new ImpactReport(found.Mode, true, found.Definitions, shown, total, withheld, [.. limitations.Distinct(StringComparer.Ordinal)], travel.ToReach(query));
        if (!query.IncludeAttention && !query.IncludeEntryPoints && !query.IncludeCapabilities) return report;
        var paths = report.Definitions.Select(item => item.Path).Concat(report.Dependents.Select(item => item.Path)).Concat(selection.Tests.Select(item => item.Path))
            .Distinct(StringComparer.Ordinal).Take(ProjectStructureMap.MaxPaths).ToList();
        if (query.IncludeAttention) report = await WithAttentionAsync(map, disk, projectId, report, paths, ct);
        return query.IncludeEntryPoints || query.IncludeCapabilities
            ? await ImpactEntryReach.AddAsync(map, disk, projectId, root, report, paths, query.IncludeCapabilities, ct)
            : report;
    }

    // A pergunta é uma só, sobre o alvo e os arquivos que a resposta mostra (a de atenção do projeto inteiro é a das ferramentas spock_brain_*): o motor mede o projeto todo
    // uma vez por revisão e guarda, então só a primeira pergunta de um conjunto novo de arquivos paga o cálculo. Nada é recalculado aqui.
    private static async Task<ImpactReport> WithAttentionAsync(
        ProjectStructureMap map, IProjectFiles disk, string projectId, ImpactReport report, IReadOnlyList<string> paths, CancellationToken ct)
    {
        if (paths.Count == 0 || await map.AttentionAsync(projectId, ct, paths: paths) is not { } attention)
            return report with { Attention = [], AttentionRules = [], Limitations = [.. report.Limitations, "A atenção dos arquivos não foi calculada: o mapa estrutural não respondeu."] };

        var gate = new AttentionGate(disk);
        gate.Load(attention.Entries.SelectMany(entry => entry.Signals.SelectMany(signal => AttentionView.Cited(signal.Value))).Concat(attention.Entries.Select(entry => entry.File)));
        var entries = attention.Entries.Where(entry => gate.Allows(entry.File)).Select(entry => AttentionView.Redact(gate, entry)).ToList();
        var seen = report.Reach.BlindSpots.Select(spot => (spot.Kind, spot.Detail, spot.Where)).ToHashSet();
        var spots = AttentionView.BlindSpots(gate, attention.BlindSpots).Where(spot => seen.Add((spot.Kind, spot.Detail, spot.Where)));
        var present = entries.SelectMany(entry => entry.Signals.Select(signal => signal.Name)).ToHashSet(StringComparer.Ordinal);
        return report with
        {
            Attention = entries, AttentionRules = [.. attention.Rules.Signals.Where(rule => present.Contains(rule.Name))],
            Reach = report.Reach with { BlindSpots = [.. report.Reach.BlindSpots, .. spots] }
        };
    }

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
