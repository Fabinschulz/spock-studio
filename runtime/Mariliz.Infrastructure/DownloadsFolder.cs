using System.Runtime.InteropServices;
using Mariliz.Application.Execution;
using Mariliz.Application.Quality.Assessment.Package;

namespace Mariliz.Infrastructure;

// A pasta Downloads de quem usa o Spock. No Windows ela pode estar redirecionada (OneDrive, outro disco), então a pergunta vai ao sistema
// e não a "pasta pessoal + Downloads". No Linux vale o que a sessão da pessoa declara; no macOS, a pasta de sempre.
public sealed class DownloadsFolder : IDownloadsFolder
{
    private static readonly Guid WindowsDownloads = new("374DE290-123F-4565-9164-39C4925E467B");

    public string Resolve()
    {
        var path = Find();
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path))
            {
                Directory.CreateDirectory(path);
                return path;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        throw new EngineException(PackageErrors.DownloadsUnavailable, "Não achei a pasta Downloads deste computador para salvar o pacote.");
    }

    private static string? Find()
    {
        if (OperatingSystem.IsWindows()) return Windows() ?? Home("Downloads");
        if (OperatingSystem.IsLinux() && Linux() is { } declared) return declared;
        return Home("Downloads");
    }

    private static string? Windows()
    {
        var id = WindowsDownloads;
        if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var pointer) != 0) return null;
        try { return Marshal.PtrToStringUni(pointer); }
        finally { Marshal.FreeCoTaskMem(pointer); }
    }

    private static string? Linux()
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "user-dirs.dirs");
        if (!File.Exists(file)) return null;
        const string key = "XDG_DOWNLOAD_DIR=";
        var line = File.ReadLines(file).FirstOrDefault(candidate => candidate.StartsWith(key, StringComparison.Ordinal));
        var value = line?[key.Length..].Trim().Trim('"');
        return string.IsNullOrEmpty(value) ? null : value.Replace("$HOME", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.Ordinal);
    }

    private static string? Home(string child)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return string.IsNullOrEmpty(home) ? null : Path.Combine(home, child);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(ref Guid folderId, uint flags, IntPtr token, out IntPtr path);
}
