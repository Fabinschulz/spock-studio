using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality.Assessment;

/// <param name="Changed">O que do mapa de código o diff tocou.</param>
/// <param name="Unmatchable">Itens que mudaram e cujo caminho o código monta em tempo de execução: nenhum cenário pode ser ligado a eles.</param>
/// <param name="Impact">Cada tela ou endpoint tocado, com a natureza do dado, a confiança, a fonte e os cenários ligados.</param>
/// <param name="Unknown">Os mesmos itens de <paramref name="Unmatchable"/>, um a um: a natureza deles é desconhecida e a pergunta fica para a pessoa.</param>
public sealed record RegressionSelection(
    IReadOnlyList<ChangedSurface> Changed, IReadOnlyList<ScenarioSuggestion> Rerun, IReadOnlyList<string> Untouched, IReadOnlyList<UncoveredSurface> Uncovered,
    int Unmatchable, IReadOnlyList<ImpactItem> Impact, IReadOnlyList<SurfaceRef> Unknown);

/// <summary>
/// Dado o diff do projeto e o mapa de telas e endpoints com a origem no código, diz quais cenários do plano vale rodar de novo e quais
/// telas mudaram sem cenário. É uma conta sobre texto e números: nenhum modelo, nenhuma execução e nada gravado.
/// Quanto à mudança, o item "possui" as linhas da sua declaração até a do próximo item do mesmo arquivo (no máximo
/// <see cref="MaxOwnedLines"/>): uma linha mudada ali é mudança no próprio item.
/// </summary>
public static class RegressionSelector
{
    public const int MaxOwnedLines = 80;
    public const int MaxBecause = 5;

    private static readonly HashSet<string> CatchAll = new(StringComparer.Ordinal) { "/*", "*" };

    internal sealed record Target(bool Endpoint, string Path, string? Method);

    /// <param name="LineAccurate">As linhas do diff são as mesmas do arquivo que o mapa leu. Só vale para as alterações locais.</param>
    public static RegressionSelection Select(IReadOnlyList<SurfaceItem> items, IReadOnlyList<ChangedFile> files, bool lineAccurate, AssessmentPlan? plan)
    {
        var code = items.Where(item => item.Origin == SurfaceOrigins.Code && item.File is not null).ToList();
        var changed = Changed(code, files, lineAccurate);

        var resolved = changed.Where(entry => entry.Item.Path is not null || entry.Item.Kind is SurfaceKinds.Layout).ToList();
        var unmatchable = changed.Count(entry => entry.Item.Path is null && IsScreenOrEndpoint(entry.Item.Kind) && RegressionReasons.IsDirect(entry.Reason));

        var rerun = new List<ScenarioSuggestion>();
        var untouched = new List<string>();
        var touchedByAny = new HashSet<ChangedSurface>();
        foreach (var scenario in plan?.Scenarios ?? [])
        {
            var targets = TargetsOf(scenario);
            var because = resolved.Where(entry => IsScreenOrEndpoint(entry.Item.Kind) && targets.Any(target => Matches(entry.Item, target))).ToList();
            if (because.Count == 0)
            {
                untouched.Add(scenario.Id);
                continue;
            }
            foreach (var entry in because) touchedByAny.Add(entry);
            var strength = because.Any(entry => RegressionReasons.IsDirect(entry.Reason)) ? RegressionStrengths.Direct : RegressionStrengths.Related;
            rerun.Add(new ScenarioSuggestion(scenario.Id, scenario.Title, strength,
                [.. because.OrderBy(entry => RegressionReasons.IsDirect(entry.Reason) ? 0 : 1).Take(MaxBecause)]));
        }

        // Direto antes de relacionado; dentro de cada grupo, a ordem do plano.
        var ordered = rerun.OrderBy(suggestion => suggestion.Strength == RegressionStrengths.Direct ? 0 : 1).ToList();
        var uncovered = resolved
            .Where(entry => entry.Item.Path is not null && IsScreenOrEndpoint(entry.Item.Kind) && RegressionReasons.IsDirect(entry.Reason) && !touchedByAny.Contains(entry))
            .Select(entry => new UncoveredSurface(entry.Item, entry.Reason))
            .ToList();

        var impact = resolved
            .Where(entry => IsScreenOrEndpoint(entry.Item.Kind))
            .Select(entry =>
            {
                var direct = RegressionReasons.IsDirect(entry.Reason);
                return new ImpactItem(
                    entry.Item, entry.Reason, entry.ChangedFile,
                    direct ? ImpactNatures.Fact : ImpactNatures.Inference,
                    direct ? ImpactConfidences.High : ImpactConfidences.Medium,
                    [entry.Reason == RegressionReasons.Declaration ? ImpactSources.DiffLines : ImpactSources.DiffFile, ImpactSources.RouteMap],
                    [.. rerun.Where(suggestion => suggestion.Because.Any(because => because.Item == entry.Item)).Select(suggestion => suggestion.ScenarioId)]);
            })
            .ToList();
        var unknown = changed
            .Where(entry => entry.Item.Path is null && IsScreenOrEndpoint(entry.Item.Kind) && RegressionReasons.IsDirect(entry.Reason))
            .Select(entry => entry.Item)
            .ToList();
        return new RegressionSelection(changed, ordered, untouched, uncovered, unmatchable, impact, unknown);
    }

    private static bool IsScreenOrEndpoint(string kind) => kind is SurfaceKinds.Page or SurfaceKinds.Redirect or SurfaceKinds.Endpoint;

    private static List<ChangedSurface> Changed(IReadOnlyList<SurfaceItem> code, IReadOnlyList<ChangedFile> files, bool lineAccurate)
    {
        var found = new Dictionary<string, ChangedSurface>(StringComparer.Ordinal);
        var byFile = code.GroupBy(item => Normalize(item.File!), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.OrderBy(item => item.Line).ToList(), StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            var path = Normalize(file.Path);
            if (byFile.TryGetValue(path, out var declared))
            {
                var deleted = file.Status == FileStatuses.Deleted;
                var lines = deleted ? [] : ChangedLines(file);
                var hits = new bool[declared.Count];
                for (var i = 0; i < declared.Count; i++)
                {
                    var first = declared[i].Line;
                    var last = Math.Min(i + 1 < declared.Count ? declared[i + 1].Line - 1 : int.MaxValue, first + MaxOwnedLines - 1);
                    hits[i] = lineAccurate && lines.Any(line => line >= first && line <= last);
                }
                // A mudança que cai dentro de um item é desse item. A que não cai em nenhum (importações, cabeçalho, código comum do
                // arquivo) pode afetar todos eles: só então o arquivo inteiro vira "relacionado".
                var shared = !hits.Any(hit => hit);
                for (var i = 0; i < declared.Count; i++)
                {
                    if (deleted) Add(found, declared[i], RegressionReasons.Removed, path);
                    else if (hits[i]) Add(found, declared[i], RegressionReasons.Declaration, path);
                    else if (shared) Add(found, declared[i], RegressionReasons.File, path);
                }
            }
            foreach (var item in code.Where(item => item.Module is not null && string.Equals(Normalize(item.Module!), path, StringComparison.OrdinalIgnoreCase)))
                Add(found, item, RegressionReasons.Component, path);
        }

        // Uma moldura que mudou no próprio código afeta as telas debaixo dela. Moldura que só teve o arquivo tocado fora dela não.
        foreach (var layout in found.Values.Where(entry => entry.Item.Kind == SurfaceKinds.Layout && RegressionReasons.IsDirect(entry.Reason)).ToList())
        {
            foreach (var page in code.Where(item => item.Kind == SurfaceKinds.Page && Under(layout, item)))
                Add(found, page, RegressionReasons.Layout, layout.ChangedFile);
        }

        return [.. found.Values.OrderBy(entry => entry.Item.File, StringComparer.Ordinal).ThenBy(entry => entry.Item.Line).ThenBy(entry => entry.Item.Method, StringComparer.Ordinal)];
    }

    private static void Add(Dictionary<string, ChangedSurface> found, SurfaceItem item, string reason, string changedFile)
    {
        var key = $"{item.File}\0{item.Line}\0{item.Kind}\0{item.Path}\0{item.Method}";
        var entry = new ChangedSurface(new SurfaceRef(item.Kind, item.Path, item.Method, item.File!, item.Line), reason, changedFile);
        // O motivo mais forte vale: "direct" ganha de "related".
        if (!found.TryGetValue(key, out var current) || (!RegressionReasons.IsDirect(current.Reason) && RegressionReasons.IsDirect(reason)))
            found[key] = entry;
    }

    // O mapa não guarda onde a moldura termina: vale a tela que o mesmo arquivo declara depois dela e que fica sob o caminho dela.
    // Uma tela irmã declarada depois também entra (relacionada, não direta).
    private static bool Under(ChangedSurface layout, SurfaceItem page)
    {
        if (page.Path is null || page.Line <= layout.Item.Line
            || !string.Equals(Normalize(layout.Item.File), Normalize(page.File!), StringComparison.OrdinalIgnoreCase)) return false;
        if (layout.Item.Path is null) return true;
        var scope = layout.Item.Path.TrimEnd('/');
        return scope.Length == 0 || page.Path.Equals(scope, StringComparison.OrdinalIgnoreCase) || page.Path.StartsWith(scope + "/", StringComparison.OrdinalIgnoreCase);
    }

    // As linhas do arquivo novo que o diff tocou. Uma linha apagada marca a que passou a ocupar o lugar dela.
    private static HashSet<int> ChangedLines(ChangedFile file)
    {
        var lines = new HashSet<int>();
        foreach (var hunk in file.Hunks)
        {
            var cursor = hunk.NewStart;
            foreach (var line in hunk.Lines)
            {
                switch (line.Kind)
                {
                    case '+':
                        lines.Add(line.NewNumber ?? cursor);
                        cursor = (line.NewNumber ?? cursor) + 1;
                        break;
                    case '-':
                        lines.Add(cursor);
                        break;
                    default:
                        cursor = (line.NewNumber ?? cursor) + 1;
                        break;
                }
            }
        }
        return lines;
    }

    // O que o cenário percorre: as telas que abre e as que espera, as chamadas que espera ou faz e as escritas que declara.
    internal static List<Target> TargetsOf(PlanScenario scenario)
    {
        var targets = new List<Target>();
        foreach (var step in scenario.Steps)
        {
            if (step.Path is null) continue;
            var path = Normalize(step.Path.Split('?', '#')[0]);
            switch (step.Kind)
            {
                case StepKinds.Open or StepKinds.WaitUrl:
                    targets.Add(new Target(false, path, null));
                    break;
                case StepKinds.WaitResponse or StepKinds.Request:
                    targets.Add(new Target(true, path, (step.Method ?? "GET").ToUpperInvariant()));
                    break;
            }
        }
        foreach (var write in scenario.Writes ?? [])
            targets.Add(new Target(true, Normalize(write.Path.Split('?', '#')[0]), write.Method.ToUpperInvariant()));
        return targets;
    }

    internal static bool Matches(SurfaceRef item, Target target)
    {
        if (item.Path is null || CatchAll.Contains(item.Path)) return false;
        if ((item.Kind == SurfaceKinds.Endpoint) != target.Endpoint) return false;
        if (target.Endpoint && item.Method is not null && !item.Method.Equals(target.Method, StringComparison.OrdinalIgnoreCase)) return false;
        var path = Normalize(item.Path);
        return SurfaceComparer.HasParameter(path)
            ? SurfaceComparer.Matcher(path).IsMatch(target.Path)
            : path.Equals(target.Path, StringComparison.OrdinalIgnoreCase);
    }

    // Barras do Windows viram barras e a barra final sai: duas formas do mesmo endereço são um endereço só.
    private static string Normalize(string path)
    {
        var cleaned = path.Replace('\\', '/');
        return cleaned.Length > 1 ? cleaned.TrimEnd('/') is { Length: > 0 } trimmed ? trimmed : "/" : cleaned;
    }
}
