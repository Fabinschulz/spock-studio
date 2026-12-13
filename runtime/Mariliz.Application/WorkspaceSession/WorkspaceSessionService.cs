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
    public const int MaxMessages = 100;
    public const int MaxCrumbs = 50;
    public const int MaxAppendBatch = 8;
    public const int MaxRoute = 200;
    public const int MaxLabel = 120;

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
        foreach (var draft in crumbs)
            session.Crumbs.Add(NormalizeCrumb(draft, now));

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

        var text = CleanText(draft.Text);
        var bootId = CleanBootId(draft.BootId);
        if (text is null && bootId is null)
            throw new EngineException("SESSION_INVALID", "Cada mensagem precisa de texto ou de um bootId.");

        if (draft.Role == WorkspaceSessionRoles.User && bootId is not null)
            throw new EngineException("SESSION_INVALID", "Mensagem do usuário não carrega bootId.");

        return new WorkspaceSessionMessage
        {
            Id = WorkspaceSessionMessageIds.New(),
            Role = draft.Role,
            Text = text,
            BootId = bootId,
            At = at
        };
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

    private static string? CleanText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.Trim();
        if (trimmed.Length > MaxText)
            throw new EngineException("SESSION_INVALID", $"O texto passa de {MaxText} caracteres.");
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

    private static WorkspaceSessionDocument NormalizeLoaded(WorkspaceSessionDocument session)
    {
        session.Messages ??= [];
        session.Crumbs ??= [];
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
