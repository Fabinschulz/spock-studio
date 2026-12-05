using Mariliz.Application.Models.Local;

namespace Mariliz.Infrastructure.Local;

// Memória total e espaço livre onde o Ollama guarda os modelos. Falhar em ler não derruba a tela: o zero diz "não sei", e quem decide
// (LocalFitPolicy) então não recomenda nem recusa nada.
public sealed class SystemHardwareProbe : ILocalHardwareProbe
{
    public LocalHardware Read() => new(TotalMemory(), FreeDisk());

    private static long TotalMemory() => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;

    private static long FreeDisk()
    {
        try
        {
            var root = Path.GetPathRoot(ModelsFolder());
            return string.IsNullOrEmpty(root) ? 0 : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    // OLLAMA_MODELS muda a pasta (e o disco) dos modelos; sem ele, o Ollama usa a pasta do usuário.
    private static string ModelsFolder() =>
        Environment.GetEnvironmentVariable("OLLAMA_MODELS") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ollama", "models");
}
