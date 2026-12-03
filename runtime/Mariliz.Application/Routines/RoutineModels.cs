using System.Text.Json.Nodes;

namespace Mariliz.Application.Routines;

/// <summary>Gatilho da rotina. Na primeira entrega só existe execução manual; outros tipos entram depois.</summary>
public static class RoutineTriggers
{
    public const string Manual = "manual";

    public static readonly IReadOnlyList<string> All = [Manual];
}

/// <summary>Um passo da rotina: capacidade do Boot executável de forma direta e só de leitura ou preparação.</summary>
public sealed class RoutineStep
{
    public string Id { get; set; } = "";
    public string CapabilityId { get; set; } = "";
    public JsonObject Input { get; set; } = new();
}

/// <summary>Definição persistida de uma rotina reutilizável do projeto.</summary>
public sealed class RoutineDefinition
{
    public string Id { get; set; } = "";
    public string ProjectId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Trigger { get; set; } = RoutineTriggers.Manual;
    public bool Enabled { get; set; } = true;
    public int Version { get; set; } = 1;
    public List<RoutineStep> Steps { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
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

    RoutineDefinition? Find(string projectId, string routineId);

    void Save(RoutineDefinition routine);

    void Remove(string projectId, string routineId);
}
