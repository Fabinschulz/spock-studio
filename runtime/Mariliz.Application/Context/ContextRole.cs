namespace Mariliz.Application.Context;

public static class ContextRoles
{
    public const string ImplementerName = "implementer";
    public const string PlannerName = "planner";
    public const string ReviewerName = "reviewer";

    public static readonly IReadOnlyList<string> Names = [ImplementerName, PlannerName, ReviewerName];

    // As seções que o papel NÃO recebe. O que não está aqui entra; assim uma seção nova de uma intenção chega a todos até alguém decidir o contrário.
    private static readonly IReadOnlyDictionary<ContextRole, IReadOnlySet<string>> Excluded = new Dictionary<ContextRole, IReadOnlySet<string>>
    {
        [ContextRole.Implementer] = new HashSet<string>(StringComparer.Ordinal),
        [ContextRole.Planner] = new HashSet<string>(StringComparer.Ordinal) { "history", "releases", "commands", "harness" },
        [ContextRole.Reviewer] = new HashSet<string>(StringComparer.Ordinal) { "evidence", "history", "shared" }
    };

    public static bool Receives(ContextRole role, string section) => !Excluded[role].Contains(section);

    public static IReadOnlyCollection<string> WithheldFrom(ContextRole role) => Excluded[role].Order(StringComparer.Ordinal).ToList();

    public static string NameOf(ContextRole role) => role switch
    {
        ContextRole.Planner => PlannerName,
        ContextRole.Reviewer => ReviewerName,
        _ => ImplementerName
    };

    /// <summary>Nulo quando o nome não é de um papel (quem chama recusa o pedido); o texto vazio ou ausente vale o padrão.</summary>
    public static ContextRole? Parse(string? name) => name switch
    {
        null or "" or ImplementerName => ContextRole.Implementer,
        PlannerName => ContextRole.Planner,
        ReviewerName => ContextRole.Reviewer,
        _ => null
    };
}

/// <summary>A que corrida e a que tarefa a entrega pertence; só rótulo do registro, não muda o pacote.</summary>
public sealed record ContextTaskRef(string? RunId, string? TaskKey)
{
    public const int MaxRunId = 80;
    public const int MaxTaskKey = 60;

    public static ContextTaskRef? Of(string? runId, string? taskKey)
    {
        var run = Clean(runId, MaxRunId);
        var key = Clean(taskKey, MaxTaskKey);
        return run is null && key is null ? null : new ContextTaskRef(run, key);
    }

    private static string? Clean(string? text, int max)
    {
        var flat = string.Concat((text ?? "").Where(c => !char.IsControl(c))).Trim();
        return flat.Length == 0 ? null : flat.Length > max ? flat[..max] : flat;
    }
}
