using System.Text.RegularExpressions;

namespace Mariliz.Application.WorkspaceSession;

/// <summary>Contrato do arquivo de sessão conversacional do Workspace (ADR-0019).</summary>
public static class WorkspaceSessionContract
{
    public const string Version = "workspace.session.v1";
}

public static class WorkspaceSessionRoles
{
    public const string User = "user";
    public const string Assistant = "assistant";

    public static bool IsKnown(string? role) =>
        role is User or Assistant;
}

/// <summary>Histórico conversacional de um projeto - distinto de Boot e do lock do Harness.</summary>
public sealed class WorkspaceSessionDocument
{
    public string Contract { get; set; } = WorkspaceSessionContract.Version;
    public string ProjectId { get; set; } = "";
    public int Version { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<WorkspaceSessionMessage> Messages { get; set; } = [];
    /// <summary>Telas abertas a partir do Boot nesta conversa; ausente em sessões antigas.</summary>
    public List<WorkspaceSessionCrumb> Crumbs { get; set; } = [];
}

public sealed class WorkspaceSessionMessage
{
    public string Id { get; set; } = "";
    public string Role { get; set; } = "";
    public string? Text { get; set; }
    public string? BootId { get; set; }
    public DateTimeOffset At { get; set; }
    /// <summary>Metadados de anexos; sem bytes. Ausente em mensagens antigas.</summary>
    public List<WorkspaceSessionAttachmentRef> Attachments { get; set; } = [];
}

/// <summary>Referência honesta a um arquivo escolhido na conversa (sem conteúdo).</summary>
public sealed class WorkspaceSessionAttachmentRef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? MediaType { get; set; }
    public long? ByteLength { get; set; }
}

/// <summary>Trilha de navegação correlacionada a um Boot (rota + rótulo).</summary>
public sealed class WorkspaceSessionCrumb
{
    public string Route { get; set; } = "";
    public string Label { get; set; } = "";
    public DateTimeOffset At { get; set; }
    public string? BootId { get; set; }
}

/// <summary>Rascunho de mensagem a acrescentar; o serviço gera id e carimbo.</summary>
public sealed record WorkspaceSessionAppendDraft(
    string Role,
    string? Text,
    string? BootId,
    IReadOnlyList<WorkspaceSessionAttachmentDraft>? Attachments = null);

/// <summary>Metadados de anexo no append; o serviço gera o id.</summary>
public sealed record WorkspaceSessionAttachmentDraft(string Name, string? MediaType, long? ByteLength);

/// <summary>Rascunho de crumb; o serviço gera o carimbo.</summary>
public sealed record WorkspaceSessionCrumbDraft(string Route, string Label, string? BootId);

public interface IWorkspaceSessionStore
{
    WorkspaceSessionDocument? Load(string projectId);
    void Save(WorkspaceSessionDocument session);
}

public static partial class WorkspaceSessionMessageIds
{
    public const string Prefix = "msg-";

    public static string New() => Prefix + Guid.NewGuid().ToString("N")[..12];

    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);

    [GeneratedRegex("^msg-[0-9a-f]{12}$")]
    private static partial Regex Pattern();
}

public static partial class WorkspaceSessionAttachmentIds
{
    public const string Prefix = "att-";

    public static string New() => Prefix + Guid.NewGuid().ToString("N")[..12];

    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);

    [GeneratedRegex("^att-[0-9a-f]{12}$")]
    private static partial Regex Pattern();
}
