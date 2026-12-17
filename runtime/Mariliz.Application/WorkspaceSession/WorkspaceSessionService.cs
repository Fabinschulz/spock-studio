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
    public const int MaxToolsPerMessage = 16;
    public const int MaxToolText = 300;
    public const int MaxTitle = 80;
    public const int MaxQuery = 200;
    public const int MaxSessions = 500;
    public const string UntitledLabel = "Nova conversa";

    /// <summary>Lê uma conversa; a padrão começa vazia, uma criada que não existe mais é erro.</summary>
    public WorkspaceSessionDocument Read(string projectId, string? sessionId = null)
    {
        var id = RequireSession(projectId, sessionId);
        return NormalizeLoaded(Load(projectId, id));
    }

    /// <summary>Conversas do projeto, da mais recente para a mais antiga. A busca olha o título e o texto das mensagens.</summary>
    public IReadOnlyList<WorkspaceSessionSummary> List(string projectId, string? query = null, bool includeArchived = false)
    {
        RequireProject(projectId);
        var needle = CleanQuery(query);
        return store.List(projectId)
            .Select(NormalizeLoaded)
            .Where(session => session.Messages.Count > 0 || session.SessionId != WorkspaceSessionIds.Default)
            .Where(session => includeArchived || session.ArchivedAt is null)
            .Where(session => needle is null || Matches(session, needle))
            .OrderByDescending(session => session.UpdatedAt)
            .Select(Summarize)
            .ToList();
    }

    public WorkspaceSessionDocument Create(string projectId, string? title = null)
    {
        RequireProject(projectId);
        if (store.List(projectId).Count >= MaxSessions)
            throw new EngineException("SESSION_LIMIT", $"O projeto já tem {MaxSessions} conversas. Exclua as que não servem mais para abrir outra.");
        var session = Empty(projectId, WorkspaceSessionIds.New());
        session.Title = CleanTitle(title);
        store.Save(session);
        return session;
    }

    public WorkspaceSessionDocument Rename(string projectId, string? sessionId, string? title)
    {
        var id = RequireSession(projectId, sessionId);
        var session = NormalizeLoaded(Load(projectId, id));
        session.Title = CleanTitle(title);
        return Touch(session, bumpUpdatedAt: false);
    }

    /// <summary>Arquivar tira a conversa da lista sem apagar; desarquivar a traz de volta.</summary>
    public WorkspaceSessionDocument Archive(string projectId, string? sessionId, bool archived)
    {
        var id = RequireSession(projectId, sessionId);
        var session = NormalizeLoaded(Load(projectId, id));
        session.ArchivedAt = archived ? clock.UtcNow : null;
        return Touch(session, bumpUpdatedAt: false);
    }

    public bool Delete(string projectId, string? sessionId)
    {
        var id = RequireSession(projectId, sessionId);
        return store.Delete(projectId, id);
    }

    public WorkspaceSessionDocument Append(
        string projectId,
        IReadOnlyList<WorkspaceSessionAppendDraft> drafts,
        IReadOnlyList<WorkspaceSessionCrumbDraft>? crumbs = null,
        string? sessionId = null)
    {
        var id = RequireSession(projectId, sessionId);
        crumbs ??= [];
        if (drafts.Count == 0 && crumbs.Count == 0)
            throw new EngineException("SESSION_INVALID", "Informe ao menos uma mensagem ou um crumb.");
        if (drafts.Count > MaxAppendBatch)
            throw new EngineException("SESSION_INVALID", $"Dá para acrescentar no máximo {MaxAppendBatch} mensagens de uma vez.");
        if (crumbs.Count > MaxAppendBatch)
            throw new EngineException("SESSION_INVALID", $"Dá para acrescentar no máximo {MaxAppendBatch} crumbs de uma vez.");

        var session = NormalizeLoaded(Load(projectId, id));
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
        if (draft.Tools is { Count: > 0 } && (draft.Role != WorkspaceSessionRoles.Assistant || bootId is not null))
            throw new EngineException("SESSION_INVALID", "Só a resposta do turno de conversa carrega as leituras feitas.");

        return new WorkspaceSessionMessage
        {
            Id = WorkspaceSessionMessageIds.New(),
            Role = draft.Role,
            Text = text,
            BootId = bootId,
            At = at,
            Attachments = attachments,
            Tools = NormalizeTools(draft.Tools)
        };
    }

    // O que passar do teto fica de fora em silêncio: a lista é um registro do turno, e o turno já limita as leituras.
    private static List<WorkspaceSessionToolUse> NormalizeTools(IReadOnlyList<WorkspaceSessionToolUse>? tools) =>
        tools is null ? [] : [.. tools.Take(MaxToolsPerMessage).Select(tool => new WorkspaceSessionToolUse
        {
            CapabilityId = Cut(tool.CapabilityId, MaxLabel) ?? "",
            Name = Cut(tool.Name, MaxLabel) ?? "",
            Status = Cut(tool.Status, MaxLabel) ?? "",
            Headline = Cut(tool.Headline, MaxToolText),
            ErrorCode = Cut(tool.ErrorCode, MaxLabel),
            Query = Cut(tool.Query, MaxToolText)
        })];

    private static string? Cut(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var clean = SecretScanner.RedactLines(text.Trim());
        return clean.Length > max ? clean[..(max - 1)] + "…" : clean;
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

    private WorkspaceSessionDocument Touch(WorkspaceSessionDocument session, bool bumpUpdatedAt)
    {
        session.Version += 1;
        if (bumpUpdatedAt) session.UpdatedAt = clock.UtcNow;
        store.Save(session);
        return session;
    }

    private WorkspaceSessionDocument Load(string projectId, string sessionId)
    {
        if (store.Load(projectId, sessionId) is { } session) return session;
        if (sessionId == WorkspaceSessionIds.Default) return Empty(projectId, sessionId);
        throw new EngineException("SESSION_NOT_FOUND", "Essa conversa não existe mais.");
    }

    private string RequireSession(string projectId, string? sessionId)
    {
        RequireProject(projectId);
        var id = string.IsNullOrWhiteSpace(sessionId) ? WorkspaceSessionIds.Default : sessionId.Trim();
        if (!WorkspaceSessionIds.IsValid(id)) throw new EngineException("SESSION_INVALID", "Id de conversa inválido.");
        return id;
    }

    private static string? CleanTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;
        var trimmed = string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (trimmed.Length > MaxTitle)
            throw new EngineException("SESSION_INVALID", $"O nome da conversa passa de {MaxTitle} caracteres.");
        return SecretScanner.RedactLines(trimmed);
    }

    private static string? CleanQuery(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return null;
        var trimmed = query.Trim();
        return trimmed.Length > MaxQuery ? trimmed[..MaxQuery] : trimmed;
    }

    private static bool Matches(WorkspaceSessionDocument session, string needle) =>
        TitleOf(session).Contains(needle, StringComparison.CurrentCultureIgnoreCase)
        || session.Messages.Any(message => message.Text?.Contains(needle, StringComparison.CurrentCultureIgnoreCase) == true);

    // Sem nome dado, a conversa se chama pelo primeiro pedido, numa linha só.
    private static string TitleOf(WorkspaceSessionDocument session)
    {
        if (session.Title is { Length: > 0 } title) return title;
        var first = session.Messages.FirstOrDefault(message => message.Role == WorkspaceSessionRoles.User && !string.IsNullOrWhiteSpace(message.Text))?.Text;
        if (first is null) return UntitledLabel;
        var line = string.Join(' ', first.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length > MaxTitle ? line[..(MaxTitle - 1)] + "…" : line;
    }

    private static WorkspaceSessionSummary Summarize(WorkspaceSessionDocument session) => new(
        session.SessionId,
        TitleOf(session),
        session.Title is { Length: > 0 },
        session.CreatedAt,
        session.UpdatedAt,
        session.ArchivedAt,
        session.Messages.Count);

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
        {
            message.Attachments ??= [];
            message.Tools ??= [];
        }
        return session;
    }

    private WorkspaceSessionDocument Empty(string projectId, string sessionId) => new()
    {
        Contract = WorkspaceSessionContract.Version,
        ProjectId = projectId,
        SessionId = sessionId,
        CreatedAt = clock.UtcNow,
        Version = 0,
        UpdatedAt = clock.UtcNow,
        Messages = [],
        Crumbs = []
    };
}
