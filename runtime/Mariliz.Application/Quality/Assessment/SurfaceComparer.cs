using System.Text.RegularExpressions;

namespace Mariliz.Application.Quality.Assessment;

/// <summary>Cruza as telas que o código declara com as que a aplicação aberta mostrou. Compara caminho sem olhar a caixa.</summary>
public static class SurfaceComparer
{
    // Só o curinga sozinho (o do Next.js é o segmento [...tudo] ou [[...tudo]] na raiz): ele casaria com qualquer página vista e esconderia o que falta declarar.
    private static readonly Regex CatchAll = new(@"^/?(?:\*|\[\[?\.\.\.[^\]/]+\]\]?)$", RegexOptions.CultureInvariant);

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
        var patterns = declared.Where(path => HasParameter(path) && !CatchAll.IsMatch(path)).Select(path => (Path: path, Matcher: Matcher(path))).ToList();
        var seenSet = new HashSet<string>(seen, StringComparer.OrdinalIgnoreCase);
        var fixedSet = new HashSet<string>(fixedPaths, StringComparer.OrdinalIgnoreCase);

        var confirmed = fixedPaths.Where(seenSet.Contains)
            .Concat(patterns.Where(pattern => seen.Any(path => pattern.Matcher.IsMatch(path))).Select(pattern => pattern.Path));
        var declaredNotSeen = fixedPaths.Where(path => !seenSet.Contains(path));
        var seenNotDeclared = seen.Where(path => !fixedSet.Contains(path) && !patterns.Any(pattern => pattern.Matcher.IsMatch(path)));
        var notComparable = declared.Where(HasParameter)
            .Where(path => CatchAll.IsMatch(path) || !patterns.Any(pattern => pattern.Path == path && seen.Any(seenPath => pattern.Matcher.IsMatch(seenPath))));
        return new SurfaceComparison(Sorted(confirmed), Sorted(declaredNotSeen), Sorted(seenNotDeclared), Sorted(notComparable));
    }

    internal static bool HasParameter(string path) => path.Contains(':') || path.Contains('{') || path.Contains('*') || path.Contains('[');

    private static IReadOnlyList<string> Sorted(IEnumerable<string> paths) => [.. paths.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    // :id, {id}, {id:int}, [id] e * viram "um segmento"; [...resto] (Next.js) é um ou mais, [[...resto]] é zero ou mais; o resto é texto fixo.
    internal static Regex Matcher(string path)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(part =>
            part.StartsWith("[[...", StringComparison.Ordinal) && part.EndsWith("]]", StringComparison.Ordinal) ? "(?:/.*)?"
            : part.StartsWith("[...", StringComparison.Ordinal) && part.EndsWith(']') ? "/.+"
            : part.StartsWith(':') || (part.StartsWith('{') && part.EndsWith('}')) || (part.StartsWith('[') && part.EndsWith(']')) || part == "*" ? "/[^/]+"
            : "/" + Regex.Escape(part)).ToList();
        return new Regex("^" + (parts.Count == 0 ? "/" : string.Concat(parts)) + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
