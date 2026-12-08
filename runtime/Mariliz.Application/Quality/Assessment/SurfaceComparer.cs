using System.Text.RegularExpressions;

namespace Mariliz.Application.Quality.Assessment;

/// <summary>Cruza as telas que o código declara com as que a aplicação aberta mostrou. Compara caminho sem olhar a caixa.</summary>
public static class SurfaceComparer
{
    // Só o curinga sozinho: ele casaria com qualquer página vista e esconderia o que falta declarar.
    private static readonly HashSet<string> CatchAll = new(StringComparer.Ordinal) { "/*", "*" };

    public static SurfaceComparison? Compare(IReadOnlyList<SurfaceItem> items)
    {
        var declared = items
            .Where(item => item.Origin == SurfaceOrigins.Code && item.Kind is SurfaceKinds.Page or SurfaceKinds.Redirect && item is { Resolved: true, Path: not null })
            .Select(item => item.Path!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var seen = items
            .Where(item => item.Origin == SurfaceOrigins.Observed && item.Kind is SurfaceKinds.Page or SurfaceKinds.Redirect && item.Path is not null)
            .Select(item => item.Path!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (declared.Count == 0 || seen.Count == 0) return null;

        var fixedPaths = declared.Where(path => !HasParameter(path)).ToList();
        var patterns = declared.Where(path => HasParameter(path) && !CatchAll.Contains(path)).Select(path => (Path: path, Matcher: Matcher(path))).ToList();
        var seenSet = new HashSet<string>(seen, StringComparer.OrdinalIgnoreCase);
        var fixedSet = new HashSet<string>(fixedPaths, StringComparer.OrdinalIgnoreCase);

        var confirmed = fixedPaths.Where(seenSet.Contains)
            .Concat(patterns.Where(pattern => seen.Any(path => pattern.Matcher.IsMatch(path))).Select(pattern => pattern.Path));
        var declaredNotSeen = fixedPaths.Where(path => !seenSet.Contains(path));
        var seenNotDeclared = seen.Where(path => !fixedSet.Contains(path) && !patterns.Any(pattern => pattern.Matcher.IsMatch(path)));
        var notComparable = declared.Where(HasParameter)
            .Where(path => CatchAll.Contains(path) || !patterns.Any(pattern => pattern.Path == path && seen.Any(seenPath => pattern.Matcher.IsMatch(seenPath))));
        return new SurfaceComparison(Sorted(confirmed), Sorted(declaredNotSeen), Sorted(seenNotDeclared), Sorted(notComparable));
    }

    internal static bool HasParameter(string path) => path.Contains(':') || path.Contains('{') || path.Contains('*');

    private static IReadOnlyList<string> Sorted(IEnumerable<string> paths) => [.. paths.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    // :id, {id}, {id:int} e * viram "um segmento"; o resto é texto fixo.
    internal static Regex Matcher(string path)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(part =>
            part.StartsWith(':') || (part.StartsWith('{') && part.EndsWith('}')) || part == "*" ? "[^/]+" : Regex.Escape(part));
        return new Regex("^/" + string.Join("/", parts) + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
