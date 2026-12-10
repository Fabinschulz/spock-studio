using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Mariliz.Infrastructure;

/// <summary>
/// O motor de IA usa sintaxe do Python 3.14 (<c>except A, B:</c> sem parênteses). Um 3.12 no PATH não o abre: morre com
/// <c>SyntaxError</c> e, sem esta conferência, o aplicativo só dizia que o runtime "não respondeu". Vale só para o interpretador
/// achado no PATH, que é um palpite; o que a pessoa apontou (<c>MARILIZ_PYTHON</c>) ou o que veio no instalador é usado como está.
/// </summary>
internal static partial class PythonVersionGate
{
    public static readonly Version Minimum = new(3, 14);

    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(5);
    private static readonly string[] VersionArguments = ["-c", "import sys; print(sys.version_info.major, sys.version_info.minor)"];

    /// <summary>Roda o programa e devolve o que ele escreveu; nulo quando não existe, não termina a tempo ou sai com erro.</summary>
    internal delegate Task<string?> Runner(string program, string[] arguments, CancellationToken ct);

    /// <param name="Usable">Os que servem, na ordem em que devem ser tentados.</param>
    /// <param name="Rejected">O que foi achado e não serve, com a versão lida (nula quando o interpretador nem respondeu).</param>
    internal sealed record Choice(IReadOnlyList<string> Usable, IReadOnlyList<(string Path, Version? Version)> Rejected)
    {
        public string Explain()
        {
            var versions = Rejected.Select(item => item.Version).OfType<Version>().Select(version => $"{version.Major}.{version.Minor}")
                .Distinct(StringComparer.Ordinal).ToList();
            var found = versions.Count > 0 ? $"só achou o Python {string.Join(" e ", versions)}" : "não achou um Python que execute";
            return $"O Spock precisa do Python {Minimum.Major}.{Minimum.Minor} ou mais novo e {found}. " +
                   $"Instale o {Minimum.Major}.{Minimum.Minor} ou aponte MARILIZ_PYTHON para ele.";
        }
    }

    public static Task<Choice> ChooseAsync(IReadOnlyList<string> found, CancellationToken ct) => ChooseAsync(found, RunAsync, ct);

    internal static async Task<Choice> ChooseAsync(IReadOnlyList<string> found, Runner run, CancellationToken ct)
    {
        var usable = new List<string>();
        var rejected = new List<(string Path, Version? Version)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        async Task TryAsync(string python)
        {
            if (!seen.Add(python)) return;
            var version = ParseVersion(await run(python, VersionArguments, ct));
            if (version is not null && version >= Minimum) usable.Add(python);
            else rejected.Add((python, version));
        }

        foreach (var python in found) await TryAsync(python);

        // No Windows o `py` abre o padrão da máquina (o 3.12), mas lista os outros instalados, inclusive os do uv.
        if (usable.Count == 0 && OperatingSystem.IsWindows())
        {
            foreach (var launcher in found.Where(IsLauncher))
            {
                var listed = await run(launcher, ["-0p"], ct);
                if (listed is null) continue;
                foreach (var python in ParseLauncherList(listed)) await TryAsync(python);
            }
        }

        return new Choice(usable, rejected);
    }

    private static bool IsLauncher(string path) => Path.GetFileNameWithoutExtension(path).Equals("py", StringComparison.OrdinalIgnoreCase);

    private static Version? ParseVersion(string? output)
    {
        var parts = output?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts is { Length: 2 } && int.TryParse(parts[0], out var major) && int.TryParse(parts[1], out var minor) ? new Version(major, minor) : null;
    }

    // Cada linha é "-V:3.12 *        C:\...\python.exe" (o asterisco marca o padrão); só o caminho interessa.
    internal static IReadOnlyList<string> ParseLauncherList(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => LauncherLine().Match(line))
            .Where(match => match.Success)
            .Select(match => match.Groups["path"].Value.Trim())
            .ToList();

    [GeneratedRegex(@"^-(?:V:|\d)\S*\s+\*?\s*(?<path>\S.*\.exe)$", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LauncherLine();

    private static async Task<string?> RunAsync(string program, string[] arguments, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(program)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments) psi.ArgumentList.Add(argument);
        // Todo filho do motor sai sem as variáveis com cara de segredo, mesmo este, que só imprime a versão.
        ChildEnvironment.Apply(psi.Environment, inheritedSecrets: null, explicitValues: null);

        Process process;
        try { process = Process.Start(psi) ?? throw new InvalidOperationException(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return null;
        }

        using (process)
        {
            try { process.StandardInput.Close(); }
            catch (IOException) { }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(RunTimeout);
            // O erro é esvaziado para o filho não travar num pipe cheio; o conteúdo não interessa.
            var drained = process.StandardError.ReadToEndAsync(CancellationToken.None);
            var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
                await Task.WhenAll(output, drained);
                return process.ExitCode == 0 ? output.Result.Trim() : null;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                return null;
            }
        }
    }
}
