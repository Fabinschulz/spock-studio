using Mariliz.Application.Context;

namespace Mariliz.Application.Planning;

/// <summary>
/// Junta as respostas de impacto dos arquivos citados de um item numa leitura só: dependentes (sem os testes) e testes distintos, cada um com a menor distância
/// e a força mais firme em que apareceu, os pontos cegos sem repetição, o corte e o que mudou depois da indexação. Só junta; quem pergunta ao mapa é
/// <see cref="ProjectPlanningSignals"/> e quem pergunta o do passo do ciclo é o leitor de evidência, com as mesmas peças.
/// </summary>
public sealed class ImpactReading
{
    private const int MaxBlindSpots = 12;

    /// <summary>Dois saltos, como a revisão: o segundo círculo é o que uma mudança alcança sem ninguém ter mexido nele, e cabe no orçamento de tempo do impacto.</summary>
    public const int Depth = 2;

    /// <summary>Quantos dependentes e quantos testes cada item guarda; o que passa disso conta como corte.</summary>
    public const int Kept = 10;

    /// <summary>A pergunta ao mapa de quem planeja e de quem registra o impacto do passo: dependentes e testes à parte, até <see cref="Depth"/> saltos.</summary>
    public static ImpactQuery QueryFor(int limit) => new(limit, Depth, IncludeTests: true);

    private readonly Dictionary<string, PlanImpactFile> _dependents = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PlanImpactFile> _tests = new(StringComparer.Ordinal);
    private readonly List<PlanBlindSpot> _blindSpots = [];
    private readonly HashSet<string> _stale = new(StringComparer.Ordinal);
    private int _reached = 1;
    private int? _revision;
    private int _omitted;
    private bool _staleChecked = true;
    private int _answers;

    /// <summary>Quantos arquivos o mapa respondeu de fato (alvo achado no índice); zero é "o mapa não disse nada", e o ponto cego diz por quê.</summary>
    public int Answered => _answers;

    public void Add(ImpactReport report)
    {
        var reach = report.Reach;
        // Um alvo que o mapa não tem (sem índice, arquivo novo, motor mudo) não conta como resposta: o ponto cego dele vem na leitura, mas não é "o mapa disse".
        if (report.Indexed && report.Mode != ImpactModes.None && !reach.BlindSpots.Any(spot => spot.Kind == BlindSpotKinds.NotIndexed)) _answers++;
        _reached = Math.Max(_reached, reach.Depth);
        _revision ??= reach.GraphRevision;
        _staleChecked &= reach.Stale.Checked;
        foreach (var file in reach.Stale.Files) _stale.Add(file);
        _omitted += reach.Cut.Omitted + Math.Max(0, report.Total - report.Dependents.Count) + Math.Max(0, reach.TestsTotal - reach.Tests.Count);
        foreach (var dependent in report.Dependents.Where(dependent => dependent.Way is not null && dependent.Kind != ImpactKinds.Mention))
            Keep(_dependents, dependent);
        foreach (var test in reach.Tests.Where(test => test.Way is not null)) Keep(_tests, test);
        foreach (var spot in reach.BlindSpots) _blindSpots.Add(new PlanBlindSpot(spot.Kind, spot.Detail, spot.Where));
    }

    /// <summary>O mapa não respondeu para o arquivo: o motivo entra como ponto cego, não some.</summary>
    public void Silent(string target)
    {
        _staleChecked = false;
        _blindSpots.Add(new PlanBlindSpot(BlindSpotKinds.NotIndexed, "O mapa estrutural não respondeu para este arquivo: nada foi procurado nele.", target));
    }

    /// <param name="cited">Os arquivos que o item cita: eles são o ponto de partida, não "impactados".</param>
    /// <param name="keep">O teto de dependentes e de testes guardados; o que passa dele conta como corte.</param>
    public ItemImpact Build(IReadOnlyList<string> cited, int keep = Kept)
    {
        var dependents = Ordered(_dependents.Values.Where(file => !cited.Contains(file.Path, StringComparer.Ordinal)));
        var tests = Ordered(_tests.Values);
        var omitted = _omitted + Math.Max(0, dependents.Count - keep) + Math.Max(0, tests.Count - keep);
        var spots = _blindSpots.DistinctBy(spot => (spot.Kind, spot.Detail, spot.Where)).ToList();
        if (spots.Count > MaxBlindSpots)
        {
            var extra = spots.Count - (MaxBlindSpots - 1);
            spots = [.. spots.Take(MaxBlindSpots - 1), new PlanBlindSpot(BlindSpotKinds.More, $"Mais {extra} ponto(s) cego(s) do mapa que não cabem aqui.", null)];
        }
        return new ItemImpact(new PlanReach(_reached, _revision, omitted, _staleChecked, _stale.Count, [.. dependents.Take(keep)]), [.. tests.Take(keep)], spots);
    }

    private static void Keep(Dictionary<string, PlanImpactFile> into, ImpactDependent found)
    {
        var way = found.Way!;
        var next = new PlanImpactFile(found.Path, way.Distance, way.Strength);
        if (!into.TryGetValue(found.Path, out var known) || Comparer<(int, int)>.Default.Compare(Rank(next), Rank(known)) < 0) into[found.Path] = next;
    }

    private static (int, int) Rank(PlanImpactFile file) => (file.Distance, ImpactStrength.Order(file.Strength));

    private static List<PlanImpactFile> Ordered(IEnumerable<PlanImpactFile> files) =>
        [.. files.OrderBy(file => file.Distance).ThenBy(file => ImpactStrength.Order(file.Strength)).ThenBy(file => file.Path, StringComparer.Ordinal)];
}
