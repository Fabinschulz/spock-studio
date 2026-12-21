using System.Text.RegularExpressions;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Context;

/// <summary>
/// Quais arquivos do projeto a resposta pode citar: os que passam, agora, pelas regras de conhecimento (fora do <c>.gitignore</c>, sem segredo, existentes).
/// Todo caminho que sai da ferramenta (dependente, passo do caminho, candidato, ponto cego, arquivo velho) passa por aqui; o resto é omitido.
/// </summary>
internal sealed class ImpactVisibility
{
    private readonly Dictionary<string, string?> _allowed;

    private ImpactVisibility(Dictionary<string, string?> allowed) => _allowed = allowed;

    /// <param name="seeds">Os arquivos que declaram o alvo: já foram avaliados ao resolver o alvo.</param>
    public static ImpactVisibility Read(IProjectFiles disk, ReachResult reach, IReadOnlyCollection<string> seeds)
    {
        var wanted = reach.Affected.SelectMany(item => item.Path.Concat(item.Candidates)).Concat(reach.Affected.Select(item => item.File))
            .Concat(reach.Stale.Files).Concat(reach.BlindSpots.Where(IsAboutFile).Select(spot => spot.Where!))
            .Where(path => !seeds.Contains(path)).Distinct(StringComparer.Ordinal);
        var allowed = KnowledgeSources.EvaluatePaths(disk, wanted).Where(item => item.Reason == KnowledgeSources.Exclusion.None)
            .ToDictionary(item => item.Path, item => item.Text, StringComparer.Ordinal);
        foreach (var seed in seeds) allowed.TryAdd(seed, null);
        return new ImpactVisibility(allowed);
    }

    public static bool IsAboutFile(ReachBlindSpot spot) => spot.Where is { Length: > 0 } && BlindSpotKinds.PerFile.Contains(spot.Kind);

    public bool Allows(string path) => _allowed.ContainsKey(path);

    /// <summary>O texto do arquivo no disco agora, como a avaliação o leu; nulo para uma semente (não é lida aqui).</summary>
    public string? TextOf(string path) => _allowed.GetValueOrDefault(path);
}

/// <param name="Dependents">Os primeiros do limite, na ordem da resposta (sem os testes, quando eles saem à parte).</param>
/// <param name="Tests">Só com <see cref="ImpactQuery.IncludeTests"/>.</param>
/// <param name="Total">Quantos dependentes distintos o mapa trouxe, antes do limite.</param>
/// <param name="Withheld">Os que saíram das regras de conhecimento (ou têm um arquivo assim no caminho) e não podem ser mostrados.</param>
/// <param name="Related">Todo arquivo que o mapa alcançou, inclusive os retidos: a busca por menção não os repete.</param>
internal sealed record ImpactSelection(
    IReadOnlyList<ImpactDependent> Dependents, IReadOnlyList<ImpactDependent> Tests, int Total, int TestsTotal, int Withheld, IReadOnlySet<string> Related)
{
    public static readonly ImpactSelection Empty = new([], [], 0, 0, 0, new HashSet<string>(StringComparer.Ordinal));
}

/// <summary>
/// Da travessia do motor aos arquivos que a resposta mostra: tira o que as regras de conhecimento não deixam citar, ordena (a de sempre num salto; do
/// mais perto e firme ao mais longe e fraco a partir de dois, para o corte de texto tirar primeiro o mais fraco) e lê as linhas do disco. Função
/// sobre o resultado do motor: não pergunta nada a ninguém.
/// </summary>
internal static class ImpactDependents
{
    /// <param name="scan">A palavra que procura as linhas dos dependentes diretos (o nome do alvo); nulo é sem linha.</param>
    public static ImpactSelection Select(ReachResult reach, ImpactVisibility visible, ImpactQuery query, Regex? scan) => Select(reach, visible, query, _ => scan);

    /// <param name="scanOf">A palavra de cada semente, pelo arquivo dela: quem tem vários alvos (um diff) procura em cada dependente o nome da semente de onde ele veio.</param>
    public static ImpactSelection Select(ReachResult reach, ImpactVisibility visible, ImpactQuery query, Func<string, Regex?> scanOf)
    {
        var related = reach.Affected.Select(item => item.File).ToHashSet(StringComparer.Ordinal);
        var eligible = reach.Affected.Where(item => item.Path.All(visible.Allows)).ToList();
        var withheld = reach.Affected.Count - eligible.Count;
        var tests = query.IncludeTests ? Order(eligible.Where(item => item.Kind == MapKinds.Tests), query) : [];
        var others = Order(query.IncludeTests ? eligible.Where(item => item.Kind != MapKinds.Tests) : eligible, query);
        var stale = reach.Stale.Files.ToHashSet(StringComparer.Ordinal);
        return new ImpactSelection(
            [.. others.Take(query.Limit).Select(item => Dependent(item, visible, scanOf, stale))],
            [.. tests.Take(query.Limit).Select(item => Dependent(item, visible, scanOf, stale))],
            others.Count, tests.Count, withheld, related);
    }

    private static List<ReachAffected> Order(IEnumerable<ReachAffected> items, ImpactQuery query)
    {
        var ordered = query.Depth > 1
            ? items.OrderBy(item => item.Distance).ThenBy(item => ImpactStrength.Order(item.Strength)).ThenBy(item => Rank(item.Kind))
            : items.OrderBy(item => Rank(item.Kind));
        return [.. ordered.ThenBy(item => item.File, StringComparer.Ordinal)];
    }

    private static ImpactDependent Dependent(ReachAffected item, ImpactVisibility visible, Func<string, Regex?> scanOf, IReadOnlySet<string> stale)
    {
        var text = visible.TextOf(item.File);
        var scan = scanOf(item.Path.Count > 0 ? item.Path[0] : "");
        // Um dependente direto mostra onde o nome aparece, como sempre; um transitivo não tem o nome do alvo, então mostra onde o extrator viu a relação
        // dele com o passo anterior, e só se o arquivo ainda é o que o índice leu.
        var lines = item.Distance == 1
            ? scan is null ? [] : ImpactLines.Matching(text, scan)
            : item.Evidence.LastOrDefault(evidence => evidence.File == item.File) is { } seen && !stale.Contains(item.File) ? ImpactLines.Range(text, seen.StartLine, seen.EndLine) : [];
        var way = new ImpactWay(item.Distance, item.Strength, item.PathConfidence, item.Path, item.Evidence, [.. item.Candidates.Where(visible.Allows)], item.CandidatesTotal);
        return new ImpactDependent(item.File, item.Kind, lines, way);
    }

    private static int Rank(string kind) => kind switch { MapKinds.Uses => 0, MapKinds.Imports => 1, MapKinds.Tests => 2, _ => 3 };
}
