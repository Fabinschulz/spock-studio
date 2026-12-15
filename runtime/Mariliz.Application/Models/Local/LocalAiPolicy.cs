namespace Mariliz.Application.Models.Local;

public static class LocalAiProfiles
{
    public const string Automatico = "automatico";
    public const string Economico = "economico";
    public const string Equilibrado = "equilibrado";
    public const string Desempenho = "desempenho";

    public static IReadOnlyList<LocalAiProfile> All { get; } =
    [
        new(Automatico, "Automático", 30),
        new(Economico, "Econômico", 0),
        new(Equilibrado, "Equilibrado", 60),
        new(Desempenho, "Desempenho", 300)
    ];

    public static LocalAiProfile Default => All[0];

    public static LocalAiProfile Find(string? id) =>
        All.FirstOrDefault(profile => string.Equals(profile.Id, id, StringComparison.Ordinal)) ?? Default;
}

public sealed record LocalAiProfile(string Id, string Label, int IdleSeconds);

public sealed record LocalAiProfileOption(string Id, string Label, int IdleSeconds);

// Uma chamada local (lease): sem texto de prompt/resposta (RF-009 / RNF).
public sealed record LocalAiMetricRecord(
    string Id,
    string At,
    string Model,
    string Profile,
    bool Warm,
    long QueueMs,
    long LoadMs,
    long? UnloadMs,
    bool Ok,
    string? Code);

public sealed record LocalAiState(
    string Profile,
    string Label,
    int IdleSeconds,
    IReadOnlyList<LocalAiProfileOption> Profiles,
    IReadOnlyList<LocalAiMetricRecord> Metrics);
