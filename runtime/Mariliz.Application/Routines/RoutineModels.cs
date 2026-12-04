using System.Text.Json.Nodes;

namespace Mariliz.Application.Routines;

/// <summary>Gatilhos da rotina. Intervalo e evento só disparam com o aplicativo aberto.</summary>
public static class RoutineTriggers
{
    public const string Manual = "manual";
    public const string Interval = "interval";
    public const string Event = "event";

    public static readonly IReadOnlyList<string> All = [Manual, Interval, Event];
}

/// <summary>Eventos internos que podem disparar uma rotina.</summary>
public static class RoutineEventKinds
{
    public const string SyncFinished = "sync.finished";
    public const string DriftFound = "iac.drift.found";
    public const string RunFailed = "run.failed";
    public const string RunCompleted = "run.completed";

    public static readonly IReadOnlyList<string> All = [SyncFinished, DriftFound, RunFailed, RunCompleted];
}

/// <summary>O que fazer quando um passo falha.</summary>
public static class RoutineFailurePolicies
{
    public const string Stop = "stop";
    public const string Continue = "continue";
    public const string Retry = "retry";

    public static readonly IReadOnlyList<string> All = [Stop, Continue, Retry];
    public const int MaxRetryLimit = 2;
}

/// <summary>Um passo da rotina: capacidade do Boot executável de forma direta e só de leitura ou preparação.</summary>
public sealed class RoutineStep
{
    public string Id { get; set; } = "";
    public string CapabilityId { get; set; } = "";
    public JsonObject Input { get; set; } = new();
    public string OnFailure { get; set; } = RoutineFailurePolicies.Stop;
    public int RetryLimit { get; set; }
}

/// <summary>Definição persistida de uma rotina reutilizável do projeto.</summary>
public sealed class RoutineDefinition
{
    public string Id { get; set; } = "";
    public string ProjectId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Trigger { get; set; } = RoutineTriggers.Manual;
    public int? IntervalHours { get; set; }
    public string? EventKind { get; set; }
    public bool Enabled { get; set; } = true;
    public int Version { get; set; } = 1;
    public List<RoutineStep> Steps { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? LastTriggeredAt { get; set; }
}

/// <summary>Modelo pronto para a pessoa revisar e salvar como rotina.</summary>
public sealed record RoutineTemplate(string Id, string Name, string Description, IReadOnlyList<RoutineStep> Steps);

/// <summary>Capacidade que pode virar passo de rotina nesta entrega.</summary>
public sealed record RoutineStepOption(
    string CapabilityId,
    string Name,
    string Description,
    string Domain,
    string Method,
    string Operation);

public interface IRoutineStore
{
    IReadOnlyList<RoutineDefinition> List(string projectId);

    IReadOnlyList<RoutineDefinition> All();

    RoutineDefinition? Find(string projectId, string routineId);

    void Save(RoutineDefinition routine);

    void Remove(string projectId, string routineId);
}
