using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.WorkspaceSession;

/// <summary>
/// Sessão conversacional do Workspace: lê e acrescenta mensagens e crumbs correlacionados a Boots por id.
/// Não despacha Boot nem LangGraph - a UI (ou o gateway) corre o Boot e depois grava o turno / a navegação.
/// </summary>
public sealed class WorkspaceSessionService(WorkspaceAuthorizer workspace, IWorkspaceSessionStore store, IClock clock)
{
    public const int MaxText = BootService.MaxText;
    // A resposta escrita pelo modelo na conversa (ADR-0020) passa do tamanho de um pedido.
    public const int MaxAssistantText = 8000;
    public const int MaxMessages = 100;
    public const int MaxCrumbs = 50;
    public const int MaxAppendBatch = 8;
    public const int MaxRoute = 200;
    public const int MaxLabel = 120;
    public const int MaxAttachmentsPerMessage = 8;
    public const int MaxAttachmentName = 200;
    public const int MaxMediaType = 120;
    public const long MaxAttachmentBytes = 50L * 1024 * 1024;

    public WorkspaceSessionDocument Read(string projectId)
    {
        RequireProject(projectId);
        return NormalizeLoaded(store.Load(projectId) ?? Empty(projectId));
    }

    public WorkspaceSessionDocument Append(
        string projectId,
        IReadOnlyList<WorkspaceSessionAppendDraft> drafts,
        IReadOnlyList<WorkspaceSessionCrumbDraft>? crumbs = null)
    {
        RequireProject(projectId);
        crumbs ??= [];
        if (drafts.Count == 0 && crumbs.Count == 0)
            throw new EngineException("SESSION_INVALID", "Informe ao menos uma mensagem ou um crumb.");
        if (drafts.Count > MaxAppendBatch)
            throw new EngineException("SESSION_INVALID", $"Dá para acrescentar no máximo {MaxAppendBatch} mensagens de uma vez.");
        if (crumbs.Count > MaxAppendBatch)
            throw new EngineException("SESSION_INVALID", $"Dá para acrescentar no máximo {MaxAppendBatch} crumbs de uma vez.");

        var session = NormalizeLoaded(store.Load(projectId) ?? Empty(projectId));
        var now = clock.UtcNow;
        foreach (var draft in drafts)
            session.Messages.Add(NormalizeMessage(draft, now));
        // A trilha é de telas, não de cliques: reabrir a mesma tela troca o atalho antigo pelo novo em vez de empilhar repetidos.
        foreach (var draft in crumbs)
        {
            var crumb = NormalizeCrumb(draft, now);
            session.Crumbs.RemoveAll(existing => existing.Route == crumb.Route && existing.Label == crumb.Label);
            session.Crumbs.Add(crumb);
        }

        if (session.Messages.Count > MaxMessages)
            session.Messages = session.Messages.Skip(session.Messages.Count - MaxMessages).ToList();
        if (session.Crumbs.Count > MaxCrumbs)
            session.Crumbs = session.Crumbs.Skip(session.Crumbs.Count - MaxCrumbs).ToList();

        session.Version += 1;
        session.UpdatedAt = now;
        store.Save(session);
        return session;
    }

    private WorkspaceSessionMessage NormalizeMessage(WorkspaceSessionAppendDraft draft, DateTimeOffset at)
    {
        if (!WorkspaceSessionRoles.IsKnown(draft.Role))
            throw new EngineException("SESSION_INVALID", "O papel da mensagem precisa ser user ou assistant.");

        var text = CleanText(draft.Text, draft.Role == WorkspaceSessionRoles.Assistant ? MaxAssistantText : MaxText);
        var bootId = CleanBootId(draft.BootId);
        var attachments = NormalizeAttachments(draft.Attachments);
        if (text is null && bootId is null && attachments.Count == 0)
            throw new EngineException("SESSION_INVALID", "Cada mensagem precisa de texto, bootId ou anexo.");

        if (draft.Role == WorkspaceSessionRoles.User && bootId is not null)
            throw new EngineException("SESSION_INVALID", "Mensagem do usuário não carrega bootId.");

        if (draft.Role == WorkspaceSessionRoles.Assistant && attachments.Count > 0)
            throw new EngineException("SESSION_INVALID", "Mensagem do assistente não carrega anexos.");

        return new WorkspaceSessionMessage
        {
            Id = WorkspaceSessionMessageIds.New(),
            Role = draft.Role,
            Text = text,
            BootId = bootId,
            At = at,
            Attachments = attachments
        };
    }

    private static List<WorkspaceSessionAttachmentRef> NormalizeAttachments(
        IReadOnlyList<WorkspaceSessionAttachmentDraft>? drafts)
    {
        if (drafts is null || drafts.Count == 0) return [];
        if (drafts.Count > MaxAttachmentsPerMessage)
            throw new EngineException("SESSION_INVALID", $"Cada mensagem aceita no máximo {MaxAttachmentsPerMessage} anexos.");

        var list = new List<WorkspaceSessionAttachmentRef>(drafts.Count);
        foreach (var draft in drafts)
            list.Add(NormalizeAttachment(draft));
        return list;
    }

    private static WorkspaceSessionAttachmentRef NormalizeAttachment(WorkspaceSessionAttachmentDraft draft)
    {
        var name = CleanAttachmentName(draft.Name);
        var mediaType = CleanMediaType(draft.MediaType);
        var bytes = CleanByteLength(draft.ByteLength);
        return new WorkspaceSessionAttachmentRef
        {
            Id = WorkspaceSessionAttachmentIds.New(),
            Name = name,
            MediaType = mediaType,
            ByteLength = bytes
        };
    }

    private static string CleanAttachmentName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new EngineException("SESSION_INVALID", "Cada anexo precisa de um nome.");
        var trimmed = name.Trim();
        if (trimmed.Length > MaxAttachmentName)
            throw new EngineException("SESSION_INVALID", $"O nome do anexo passa de {MaxAttachmentName} caracteres.");
        if (trimmed.Contains('/') || trimmed.Contains('\\') || trimmed is "." or "..")
            throw new EngineException("SESSION_INVALID", "O nome do anexo não pode ser um caminho.");
        return SecretScanner.RedactLines(trimmed);
    }

    private static string? CleanMediaType(string? mediaType)
    {
        if (string.IsNullOrWhiteSpace(mediaType)) return null;
        var trimmed = mediaType.Trim();
        if (trimmed.Length > MaxMediaType)
            throw new EngineException("SESSION_INVALID", $"O tipo do anexo passa de {MaxMediaType} caracteres.");
        return trimmed;
    }

    private static long? CleanByteLength(long? byteLength)
    {
        if (byteLength is null) return null;
        if (byteLength < 0)
            throw new EngineException("SESSION_INVALID", "O tamanho do anexo não pode ser negativo.");
        if (byteLength > MaxAttachmentBytes)
            throw new EngineException("SESSION_INVALID", $"O anexo passa de {MaxAttachmentBytes} bytes.");
        return byteLength;
    }

    private WorkspaceSessionCrumb NormalizeCrumb(WorkspaceSessionCrumbDraft draft, DateTimeOffset at)
    {
        var route = CleanRoute(draft.Route);
        var label = CleanLabel(draft.Label);
        var bootId = CleanBootId(draft.BootId);
        return new WorkspaceSessionCrumb
        {
            Route = route,
            Label = label,
            BootId = bootId,
            At = at
        };
    }

    private static string? CleanText(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.Trim();
        if (trimmed.Length > max)
            throw new EngineException("SESSION_INVALID", $"O texto passa de {max} caracteres.");
        return SecretScanner.RedactLines(trimmed);
    }

    private static string CleanRoute(string? route)
    {
        if (string.IsNullOrWhiteSpace(route))
            throw new EngineException("SESSION_INVALID", "Cada crumb precisa de uma rota.");
        var trimmed = route.Trim();
        if (trimmed.Length > MaxRoute)
            throw new EngineException("SESSION_INVALID", $"A rota passa de {MaxRoute} caracteres.");
        if (trimmed[0] != '/')
            throw new EngineException("SESSION_INVALID", "A rota do crumb precisa começar com /.");
        if (trimmed.Contains('?', StringComparison.Ordinal) || trimmed.Contains('#', StringComparison.Ordinal))
            throw new EngineException("SESSION_INVALID", "A rota do crumb não leva query nem fragmento.");
        return trimmed;
    }

    private static string CleanLabel(string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
            throw new EngineException("SESSION_INVALID", "Cada crumb precisa de um rótulo.");
        var trimmed = label.Trim();
        if (trimmed.Length > MaxLabel)
            throw new EngineException("SESSION_INVALID", $"O rótulo passa de {MaxLabel} caracteres.");
        return SecretScanner.RedactLines(trimmed);
    }

    private static string? CleanBootId(string? bootId)
    {
        if (string.IsNullOrWhiteSpace(bootId)) return null;
        var trimmed = bootId.Trim();
        if (!BootIds.IsValid(trimmed))
            throw new EngineException("SESSION_INVALID", "bootId inválido.");
        return trimmed;
    }

    private void RequireProject(string projectId)
    {
        if (!Ids.IsProjectId(projectId)) throw new EngineException("SESSION_INVALID", "Id de projeto inválido.");
        workspace.RequireRoot(projectId);
    }

    // Sessões gravadas antes da deduplicação do Append ainda trazem o mesmo atalho várias vezes: fica o mais recente, na ordem de uso.
    private static List<WorkspaceSessionCrumb> DistinctByScreen(List<WorkspaceSessionCrumb> crumbs)
    {
        var latest = new List<WorkspaceSessionCrumb>(crumbs.Count);
        foreach (var crumb in crumbs)
        {
            latest.RemoveAll(existing => existing.Route == crumb.Route && existing.Label == crumb.Label);
            latest.Add(crumb);
        }
        return latest;
    }

    private static WorkspaceSessionDocument NormalizeLoaded(WorkspaceSessionDocument session)
    {
        session.Messages ??= [];
        session.Crumbs = DistinctByScreen(session.Crumbs ?? []);
        foreach (var message in session.Messages)
            message.Attachments ??= [];
        return session;
    }

    private WorkspaceSessionDocument Empty(string projectId) => new()
    {
        Contract = WorkspaceSessionContract.Version,
        ProjectId = projectId,
        Version = 0,
        UpdatedAt = clock.UtcNow,
        Messages = [],
        Crumbs = []
    };
}
