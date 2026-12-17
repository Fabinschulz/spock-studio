using Mariliz.Application.Boot;

namespace Mariliz.Application.WorkspaceSession;

/// <summary>
/// Grava na conversa do projeto o turno de um Boot que terminou (ADR-0019): a pergunta da pessoa e a manchete da resposta, ligada ao
/// Boot pelo id. É do motor, não da tela: o turno entra mesmo que a tela tenha fechado, e a retomada de um pedido interrompido por
/// queda grava o que a queda não gravou. O mesmo Boot nunca entra duas vezes na mesma conversa.
/// </summary>
public sealed class BootTurnRecorder(WorkspaceSessionService sessions) : IBootTurnRecorder
{
    public void Record(BootRecord record)
    {
        if (record.ProjectId is not { } projectId || record.SessionId is not { } sessionId) return;
        var session = sessions.Read(projectId, sessionId);
        if (session.Messages.Any(message => message.BootId == record.Id)) return;

        var drafts = new List<WorkspaceSessionAppendDraft>(2);
        if (!record.ContinuesTurn && !AlreadyAsked(session, record))
        {
            // Sem pergunta da pessoa (a retomada de um preparo de projeto, por exemplo) não há turno de conversa a gravar.
            if (Question(record) is not { } question) return;
            drafts.Add(question);
        }
        drafts.Add(new WorkspaceSessionAppendDraft(WorkspaceSessionRoles.Assistant, record.Result?.Headline, record.Id));
        sessions.Append(projectId, drafts, null, sessionId);
    }

    // A retomada responde à pergunta que o Boot interrompido já deixou na conversa; repeti-la empilharia a mesma frase duas vezes.
    private static bool AlreadyAsked(WorkspaceSessionDocument session, BootRecord record) =>
        record.RecoversBootId is { } original && session.Messages.Any(message => message.BootId == original);

    // O texto do registro já saiu sem a linha com cara de segredo; o que a sessão guarda é o que o registro do Boot guarda.
    private static WorkspaceSessionAppendDraft? Question(BootRecord record)
    {
        var attachments = record.RequestAttachments
            .Select(attachment => new WorkspaceSessionAttachmentDraft(attachment.Name, attachment.MediaType, attachment.ByteLength))
            .ToList();
        return string.IsNullOrWhiteSpace(record.Request) && attachments.Count == 0
            ? null
            : new WorkspaceSessionAppendDraft(WorkspaceSessionRoles.User, record.Request, null, attachments.Count > 0 ? attachments : null);
    }
}
