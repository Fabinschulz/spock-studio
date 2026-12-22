using Mariliz.Application.Execution;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Context;

/// <param name="Distance">Quantos saltos separam o arquivo do da evidência (1 é dependente direto); nulo numa menção por texto, que o mapa não ligou.</param>
/// <param name="Strength">Um de <see cref="ImpactStrength"/>: faixa nomeada, nunca probabilidade. Uma menção por texto vale <see cref="ImpactStrength.Possible"/>.</param>
public sealed record TaskDependent(string Path, string Kind, int? Line, string Of, int? Distance = null, string Strength = ImpactStrength.Possible);

/// <summary>O que ficou fora das listas: <paramref name="Omitted"/> pelos tetos do motor, <paramref name="Dependents"/> e <paramref name="Tests"/> pelo limite do recorte. Zero é "nada cortado".</summary>
public sealed record TaskImpactCut(int Omitted, int Dependents, int Tests);

/// <summary>
/// O impacto dos arquivos da evidência como o recorte o leva: quem os usa até <see cref="TaskImpactReader.Depth"/> saltos e, em lista própria, os testes a rodar
/// (os dos arquivos e os dos dependentes). <paramref name="BlindSpots"/> nunca vem vazio: sem resposta do mapa, o ponto cego é o próprio motivo.
/// </summary>
/// <param name="Checked">O mapa respondeu para ao menos um arquivo da evidência.</param>
/// <param name="Depth">Os saltos que a travessia seguiu; zero quando o mapa não foi consultado.</param>
public sealed record TaskImpact(
    IReadOnlyList<TaskDependent> Dependents, IReadOnlyList<TaskDependent> Tests, bool Checked, int Depth, TaskImpactCut Cut, ReachStale Stale,
    IReadOnlyList<ReachBlindSpot> BlindSpots)
{
    public static TaskImpact NotChecked(string reason) => new([], [], false, 0, new TaskImpactCut(0, 0, 0), new ReachStale(false, []), Blind(reason));

    public static IReadOnlyList<ReachBlindSpot> Blind(string reason) => ImpactReach.NothingSearched(reason).BlindSpots;
}

/// <summary>
/// Pergunta ao mapa, pela mesma <see cref="ProjectImpact"/> da <c>spock_impact</c>, quem é afetado pelos primeiros arquivos da evidência e junta as respostas:
/// cada arquivo conta uma vez, pela menor distância e pela faixa mais firme, e os testes saem à parte. O impacto informa, não reprova: nada aqui barra a tarefa.
/// </summary>
internal sealed class TaskImpactReader(WorkspaceAuthorizer workspace, ProjectImpact? impact)
{
    public const int MaxFiles = 3;
    public const int MaxDependents = 8;
    public const int MaxTests = 8;
    public const int MaxBlindSpots = 10;
    public const int MaxStale = 10;

    // O segundo círculo é o que o recorte precisa para listar os testes a rodar; 650 ms p95 em 10 mil arquivos é o que a régua do impacto mediu para dois saltos.
    public const int Depth = 2;
    private static readonly ImpactQuery Query = new(MaxDependents, Depth, IncludeTests: true);

    public async Task<TaskImpact> ReadAsync(string projectId, IReadOnlyList<TaskEvidence> evidence, List<string> limitations, CancellationToken ct)
    {
        if (evidence.Count == 0) return TaskImpact.NotChecked("Nenhum arquivo da evidência para consultar no mapa: o impacto não foi calculado.");
        if (impact is null)
        {
            limitations.Add("O mapa de dependentes não está disponível nesta montagem do motor: antes de editar, chame spock_impact para os arquivos da evidência.");
            return TaskImpact.NotChecked("O mapa de dependentes não está disponível nesta montagem do motor.");
        }

        var targets = evidence.Select(item => item.Path).Distinct(StringComparer.Ordinal).Where(path => ProjectImpact.Check(path) is null).Take(MaxFiles).ToList();
        if (targets.Count == 0) return TaskImpact.NotChecked("Os arquivos da evidência não servem de alvo do mapa.");

        var dependents = new List<TaskDependent>();
        var tests = new List<TaskDependent>();
        var blind = new List<ReachBlindSpot>();
        var stale = new List<string>();
        var checkedDisk = true;
        var answered = 0;
        var depth = 0;
        int engineCut = 0, dependentsBeyondLimit = 0, testsBeyondLimit = 0;
        var failed = false;
        foreach (var target in targets)
        {
            ImpactReport report;
            try
            {
                report = await impact.AnalyzeAsync(workspace, projectId, target, Query, ct);
            }
            catch (Exception ex) when (ex is EngineException or IOException or HttpRequestException)
            {
                failed = true;
                limitations.Add($"Não foi possível ler o mapa de dependentes de {target} agora: chame spock_impact antes de editá-lo.");
                blind.Add(new ReachBlindSpot(BlindSpotKinds.NotIndexed, $"O mapa de {target} não respondeu agora.", target));
                continue;
            }
            blind.AddRange(report.Reach.BlindSpots);
            if (!report.Indexed || report.Mode == ImpactModes.None || !report.Reach.Answered) continue;

            answered++;
            depth = Math.Max(depth, report.Reach.Depth);
            checkedDisk &= report.Reach.Stale.Checked;
            stale.AddRange(report.Reach.Stale.Files);
            engineCut += report.Reach.Cut.Omitted;
            dependentsBeyondLimit += Math.Max(0, report.Total - report.Dependents.Count);
            testsBeyondLimit += Math.Max(0, report.Reach.TestsTotal - report.Reach.Tests.Count);
            dependents.AddRange(report.Dependents.Select(item => Entry(item, target)));
            tests.AddRange(report.Reach.Tests.Select(item => Entry(item, target)));
        }

        if (answered == 0)
        {
            if (!failed) limitations.Add("O índice não tem o mapa dos arquivos da evidência: chame spock_impact antes de editá-los.");
            return new TaskImpact([], [], false, 0, new TaskImpactCut(0, 0, 0), new ReachStale(false, []), Cap(blind));
        }

        var shownDependents = Best(dependents).ToList();
        var shownTests = Best(tests).ToList();
        var cut = new TaskImpactCut(
            engineCut, dependentsBeyondLimit + Math.Max(0, shownDependents.Count - MaxDependents), testsBeyondLimit + Math.Max(0, shownTests.Count - MaxTests));
        return new TaskImpact(
            [.. shownDependents.Take(MaxDependents)], [.. shownTests.Take(MaxTests)], true, depth, cut,
            new ReachStale(checkedDisk, [.. stale.Distinct(StringComparer.Ordinal).Take(MaxStale)]), Cap(blind));
    }

    private static TaskDependent Entry(ImpactDependent item, string target) => new(
        item.Path, item.Kind, item.Lines.Count > 0 ? item.Lines[0].Line : null, target, item.Way?.Distance, item.Way?.Strength ?? ImpactStrength.Possible);

    // Um arquivo que dois alvos alcançam fica com o caminho mais curto e firme; a menção por texto (sem distância) vem depois de tudo que o mapa ligou.
    private static IEnumerable<TaskDependent> Best(IEnumerable<TaskDependent> items) => items
        .OrderBy(item => item.Distance ?? int.MaxValue).ThenBy(item => ImpactStrength.Order(item.Strength))
        .DistinctBy(item => item.Path, StringComparer.Ordinal);

    // Os mesmos pontos cegos se repetem a cada arquivo (aproximação, reflexão): cada um sai uma vez, e o que passar do teto vira uma contagem.
    private static IReadOnlyList<ReachBlindSpot> Cap(IEnumerable<ReachBlindSpot> spots)
    {
        var distinct = spots.DistinctBy(spot => (spot.Kind, spot.Detail, spot.Where)).ToList();
        if (distinct.Count <= MaxBlindSpots) return distinct;
        var kept = distinct.Take(MaxBlindSpots - 1).ToList();
        kept.Add(new ReachBlindSpot(BlindSpotKinds.More, $"Mais {distinct.Count - kept.Count} pontos cegos: chame spock_impact com depth e include tests para ver todos.", null));
        return kept;
    }
}
