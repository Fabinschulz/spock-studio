namespace Mariliz.Infrastructure.Local;

// Localiza o llama-server empacotado (Windows x64 Vulkan). Sem binário = motor embutido indisponível.
public static class LlamaBinary
{
    public static string? FindServer(string? overrideRoot = null)
    {
        foreach (var candidate in CandidatePaths(overrideRoot))
            if (File.Exists(candidate)) return candidate;
        return null;
    }

    public static bool Available(string? overrideRoot = null) => FindServer(overrideRoot) is not null;

    private static IEnumerable<string> CandidatePaths(string? overrideRoot)
    {
        if (overrideRoot is { Length: > 0 })
            yield return Path.Combine(overrideRoot, "llama-server.exe");

        var baseDir = AppContext.BaseDirectory;
        yield return Path.Combine(baseDir, "native", "llama-win-x64", "llama-server.exe");
        yield return Path.Combine(baseDir, "llama-win-x64", "llama-server.exe");

        // Dev: runtime/../native ou repo root native/
        var dir = new DirectoryInfo(baseDir);
        for (var i = 0; i < 6 && dir is not null; i++, dir = dir.Parent)
        {
            yield return Path.Combine(dir.FullName, "native", "llama-win-x64", "llama-server.exe");
            yield return Path.Combine(dir.FullName, "runtime", "native", "llama-win-x64", "llama-server.exe");
        }
    }
}
