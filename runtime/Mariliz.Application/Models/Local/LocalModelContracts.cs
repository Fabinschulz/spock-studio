namespace Mariliz.Application.Models.Local;

/// <param name="Installed">Os nomes que o motor diz ter; vazio com <paramref name="Reachable"/> falso.</param>
public sealed record LocalEngineProbe(bool Reachable, IReadOnlyList<string> Installed);

public sealed record LocalPullProgress(string Status, long Completed, long Total);

// Um motor local de modelos. Falar com o motor é a única responsabilidade: quem decide o que baixar e quando é o LocalModelService.
public interface ILocalModelEngine
{
    LocalEngineSpec Spec { get; }

    // Nunca lança por motor desligado: "não responde" é uma resposta, é o que a tela mostra.
    Task<LocalEngineProbe> ProbeAsync(CancellationToken ct);

    Task PullAsync(string modelRef, IProgress<LocalPullProgress> progress, CancellationToken ct);

    Task RemoveAsync(string modelRef, CancellationToken ct);
}

public sealed record LocalHardware(long TotalMemoryBytes, long FreeDiskBytes);

public interface ILocalHardwareProbe
{
    LocalHardware Read();
}

// O modelo local que o Spock usa nas conversas, por nome do catálogo. Um só: a escolha por finalidade já existe nas preferências de modelo.
public interface ILocalModelSelection
{
    string? Read();

    void Write(string modelRef);

    void Clear();
}

public static class LocalModelStates
{
    public const string Available = "available";
    public const string Downloading = "downloading";
    public const string Installed = "installed";
    public const string Active = "active";
}

public static class LocalFits
{
    public const string Fits = "fits";
    public const string Tight = "tight";
    public const string TooLarge = "too-large";
    public const string Unknown = "unknown";
}

public sealed record LocalEngineState(string Id, string Name, bool Available, string DownloadUrl);

public sealed record LocalPullState(long Completed, long Total, string Status);

/// <param name="Pull">O download em andamento; nulo fora dele.</param>
/// <param name="Error">Por que o último download falhou, até a próxima tentativa.</param>
public sealed record LocalModelState(
    string Ref,
    string Name,
    string Category,
    string Description,
    long SizeBytes,
    int RamGb,
    string Fit,
    bool Recommended,
    string State,
    LocalPullState? Pull,
    string? Error);

/// <param name="TotalMemoryBytes">Zero quando a leitura da máquina falhou: a tela então não recomenda nada.</param>
/// <param name="Active">O modelo que o Spock usa nas conversas, quando há um.</param>
public sealed record LocalModelsStatus(
    long TotalMemoryBytes,
    long FreeDiskBytes,
    LocalEngineState Engine,
    IReadOnlyList<LocalModelState> Models,
    string? Active);
