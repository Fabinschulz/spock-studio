using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.WorkspaceSession;

/// <summary>
/// Sessão conversacional do Workspace: lê e acrescenta mensagens correlacionadas a Boots por id.
/// Não despacha Boot nem LangGraph - a UI (ou o gateway) corre o Boot e depois grava o turno.
/// </summary>
public sealed class WorkspaceSessionService(WorkspaceAuthorizer workspace, IWorkspaceSessionStore store, IClock clock)
{
    public const int MaxText = BootService.MaxText;
    public const int MaxMessages = 100;
    public const int MaxAppendBatch = 8;

    public WorkspaceSessionDocument Read(string projectId)
    {
        RequireProject(projectId);
        return store.Load(projectId) ?? Empty(projectId);
    }

    public WorkspaceSessionDocument Append(string projectId, IReadOnlyList<WorkspaceSessionAppendDraft> drafts)
    {
        RequireProject(projectId);
        if (drafts.Count == 0) throw new EngineException("SESSION_INVALID", "Informe ao menos uma mensagem.");
        if (drafts.Count > MaxAppendBatch)
            throw new EngineException("SESSION_INVALID", $"Dá para acrescentar no máximo {MaxAppendBatch} mensagens de uma vez.");

        var session = store.Load(projectId) ?? Empty(projectId);
        var now = clock.UtcNow;
        foreach (var draft in drafts)
            session.Messages.Add(Normalize(draft, now));

        if (session.Messages.Count > MaxMessages)
            session.Messages = session.Messages.Skip(session.Messages.Count - MaxMessages).ToList();

        session.Version += 1;
        session.UpdatedAt = now;
        store.Save(session);
        return session;
    }

    private WorkspaceSessionMessage Normalize(WorkspaceSessionAppendDraft draft, DateTimeOffset at)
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

    private static string? CleanText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.Trim();
        if (trimmed.Length > MaxText)
            throw new EngineException("SESSION_INVALID", $"O texto passa de {MaxText} caracteres.");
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

    private WorkspaceSessionDocument Empty(string projectId) => new()
    {
        Contract = WorkspaceSessionContract.Version,
        ProjectId = projectId,
        Version = 0,
        UpdatedAt = clock.UtcNow,
        Messages = []
    };
}
