using System.Text.RegularExpressions;
using Mariliz.Core.Text;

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
    /// <summary>Conversa dentro do projeto; arquivos antigos, sem o campo, são a conversa padrão.</summary>
    public string SessionId { get; set; } = WorkspaceSessionIds.Default;
    /// <summary>Nome dado pela pessoa; sem ele, a lista usa o primeiro pedido.</summary>
    public string? Title { get; set; }
    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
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
    /// <summary>O que o motor leu para a resposta do turno de conversa (ADR-0020). Vazio no turno do Boot (o registro dele já diz) e em mensagens antigas.</summary>
    public List<WorkspaceSessionToolUse> Tools { get; set; } = [];
}

/// <summary>
/// Uma leitura do turno, como ficou: a capacidade do catálogo, o estado e a manchete que o motor tirou do resultado. Sem o dado lido:
/// quem reabre a conversa vê de onde a resposta veio, e o dado atual continua na tela da capacidade.
/// </summary>
public sealed class WorkspaceSessionToolUse
{
    public string CapabilityId { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>completed, failed ou denied.</summary>
    public string Status { get; set; } = "";
    public string? Headline { get; set; }
    public string? ErrorCode { get; set; }
    /// <summary>O texto procurado, quando a leitura foi uma busca.</summary>
    public string? Query { get; set; }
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
    IReadOnlyList<WorkspaceSessionAttachmentDraft>? Attachments = null,
    IReadOnlyList<WorkspaceSessionToolUse>? Tools = null);

/// <summary>Metadados de anexo no append; o serviço gera o id.</summary>
public sealed record WorkspaceSessionAttachmentDraft(string Name, string? MediaType, long? ByteLength);

/// <summary>Rascunho de crumb; o serviço gera o carimbo.</summary>
public sealed record WorkspaceSessionCrumbDraft(string Route, string Label, string? BootId);

/// <summary>Linha da lista de conversas: o que a tela precisa sem trazer as mensagens.</summary>
public sealed record WorkspaceSessionSummary(
    string SessionId,
    string Title,
    bool Named,
    DateTimeOffset? CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ArchivedAt,
    int MessageCount);

public interface IWorkspaceSessionStore
{
    WorkspaceSessionDocument? Load(string projectId, string sessionId = WorkspaceSessionIds.Default);
    IReadOnlyList<WorkspaceSessionDocument> List(string projectId);
    void Save(WorkspaceSessionDocument session);
    bool Delete(string projectId, string sessionId);
}

/// <summary>
/// "workspace" é a conversa que já existia antes de haver várias (o arquivo <c>workspace.json</c>);
/// as novas levam <c>ses-</c> e 12 dígitos hexadecimais, que também nomeiam o arquivo.
/// </summary>
public static partial class WorkspaceSessionIds
{
    public const string Default = "workspace";
    public const string Prefix = "ses-";

    public static string New() => Ids.New(Prefix);

    public static bool IsValid(string? value) => value == Default || (value is not null && Pattern().IsMatch(value));

    [GeneratedRegex("^ses-[0-9a-f]{12}$")]
    private static partial Regex Pattern();
}

public static partial class WorkspaceSessionMessageIds
{
    public const string Prefix = "msg-";

    public static string New() => Ids.New(Prefix);

    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);

    [GeneratedRegex("^msg-[0-9a-f]{12}$")]
    private static partial Regex Pattern();
}

public static partial class WorkspaceSessionAttachmentIds
{
    public const string Prefix = "att-";

    public static string New() => Ids.New(Prefix);

    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);

    [GeneratedRegex("^att-[0-9a-f]{12}$")]
    private static partial Regex Pattern();
}
