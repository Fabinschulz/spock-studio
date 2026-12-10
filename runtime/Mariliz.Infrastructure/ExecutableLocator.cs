using Mariliz.Application.Ports;

namespace Mariliz.Infrastructure;

public sealed class ExecutableLocator(IReadOnlyList<string> directories, IReadOnlyList<string> extensions) : IExecutableLocator
{
    // No Windows, `claude` sem extensão é o script de shell que o npm gera ao lado do .cmd, e ele não executa.
    private static readonly string[] WindowsExtensions = [".exe", ".cmd", ".bat"];

    public static ExecutableLocator FromEnvironment() =>
        new(SearchDirectories(), OperatingSystem.IsWindows() ? WindowsExtensions : [""]);

    public string? Find(string name)
    {
        foreach (var directory in directories)
        {
            foreach (var extension in extensions)
            {
                var candidate = Path.Combine(directory, name + extension);
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    // Um aplicativo aberto pelo ícone herda um PATH menor que o do terminal, então as pastas onde as CLIs costumam ficar entram também.
    private static List<string> SearchDirectories()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var fromPath = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => entry.Trim().Trim('"'));

        string[] usual =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm"),
            Path.Combine(home, ".local", "bin"),
            Path.Combine(home, ".npm-global", "bin"),
            Path.Combine(home, ".bun", "bin"),
            Path.Combine(home, ".volta", "bin"),
            "/usr/local/bin",
            "/opt/homebrew/bin"
        ];

        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var bundled = OperatingSystem.IsWindows()
            ? BundledClaudeCodeDirectories(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))
            : [];
        return fromPath.Concat(usual).Concat(bundled).Where(directory => directory.Length > 0).Distinct(comparer).ToList();
    }

    // O app do Claude traz o próprio Claude Code e não o põe no PATH: quem usa só o app não tem `claude` no terminal, mas tem esta cópia.
    // Fica por último para que uma instalação da própria pessoa, no PATH, sempre vença. Cada versão do app deixa uma pasta; vale a mais nova.
    internal static List<string> BundledClaudeCodeDirectories(string localAppData)
    {
        var root = Path.Combine(localAppData, "Claude-Data");
        if (!Directory.Exists(root)) return [];

        try
        {
            return Directory.EnumerateDirectories(root)
                .Select(package => Path.Combine(package, "claude-code"))
                .Where(Directory.Exists)
                .SelectMany(Directory.EnumerateDirectories)
                .Select(version => (Version: ParseVersion(Path.GetFileName(version)), Path: version))
                .OrderByDescending(item => item.Version)
                .SelectMany(item => Directory.EnumerateDirectories(item.Path))
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static Version ParseVersion(string name) => Version.TryParse(name, out var version) ? version : new Version(0, 0);
}
