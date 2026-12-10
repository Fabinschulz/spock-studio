namespace Mariliz.Infrastructure;

/// <summary>
/// Onde o instalador coloca o interpretador: o python-build-standalone 3.14.10 podado no Windows (≤ 40 MB; 34,4 MB medido em
/// 2026-11-20), no macOS (≤ 30 MB) e no Linux (≤ 45 MB). O embeddable do python.org não existe para releases só de segurança.
/// As dependências da inteligência ficam em <c>intelligence/packages</c>, fora do interpretador (ADR-0001).
/// Um interpretador maior que o orçamento é uma instalação completa, não o runtime do produto.
/// </summary>
public static class PythonRuntimeLayout
{
    public const long PackagedInterpreterBudgetBytes = 40L * 1024 * 1024;

    /// <param name="Searched">Os interpretadores vieram da busca no PATH, não de uma escolha (override, variável ou instalador).</param>
    public sealed record Resolution(IReadOnlyList<string> Paths, bool Searched);

    public static IEnumerable<string> Candidates(string baseDirectory, string? overridePath, string? packagedPath, string? pathVariable) =>
        Resolve(baseDirectory, overridePath, packagedPath, pathVariable).Paths;

    public static Resolution Resolve(string baseDirectory, string? overridePath, string? packagedPath, string? pathVariable)
    {
        if (!string.IsNullOrWhiteSpace(overridePath)) return new Resolution([overridePath], Searched: false);
        if (IsFile(packagedPath)) return new Resolution([packagedPath!], Searched: false);

        var bundled = Path.Combine(baseDirectory, "python", OperatingSystem.IsWindows() ? "python.exe" : Path.Combine("bin", "python3"));
        if (File.Exists(bundled)) return new Resolution([bundled], Searched: false);

        return new Resolution(SearchPath(pathVariable).ToList(), Searched: true);
    }

    private static bool IsFile(string? path)
    {
        try { return !string.IsNullOrWhiteSpace(path) && File.Exists(path); }
        catch (ArgumentException) { return false; }
        catch (IOException) { return false; }
    }

    private static IEnumerable<string> SearchPath(string? pathVariable)
    {
        var names = OperatingSystem.IsWindows() ? new[] { "py", "python3", "python" } : new[] { "python3", "python" };
        var extensions = OperatingSystem.IsWindows() ? new[] { ".exe", ".cmd", "" } : new[] { "" };
        var dirs = (pathVariable ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            string? found = null;
            foreach (var dir in dirs)
            {
                foreach (var ext in extensions)
                {
                    string candidate;
                    try { candidate = Path.Combine(dir.Trim().Trim('"'), name + ext); }
                    catch (ArgumentException) { continue; }
                    if (!File.Exists(candidate)) continue;
                    found = candidate;
                    break;
                }
                if (found is not null) break;
            }
            if (found is not null && seen.Add(found)) yield return found;
        }
    }
}
