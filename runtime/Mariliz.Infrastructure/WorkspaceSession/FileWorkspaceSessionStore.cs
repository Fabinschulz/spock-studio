using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.WorkspaceSession;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.WorkspaceSession;

/// <summary>
/// Um arquivo por conversa em <c>projects/{id}/sessions/{sessionId}.json</c> (ADR-0019); a conversa padrão é <c>workspace.json</c>.
/// Gravado inteiro; ilegível vai para <c>.corrupt-*</c> e a leitura seguinte começa vazia.
/// Sessões antigas sem <c>crumbs</c> ou <c>attachments</c> continuam válidas.
/// </summary>
public sealed class FileWorkspaceSessionStore(string dataRoot) : IWorkspaceSessionStore
{
    private readonly object _gate = new();

    public WorkspaceSessionDocument? Load(string projectId, string sessionId = WorkspaceSessionIds.Default)
    {
        if (!Ids.IsProjectId(projectId) || !WorkspaceSessionIds.IsValid(sessionId)) return null;
        lock (_gate)
            return LoadUnlocked(projectId, sessionId);
    }

    public IReadOnlyList<WorkspaceSessionDocument> List(string projectId)
    {
        if (!Ids.IsProjectId(projectId)) return [];
        lock (_gate)
        {
            var folder = FolderOf(projectId);
            if (!Directory.Exists(folder)) return [];
            var sessions = new List<WorkspaceSessionDocument>();
            // Só nomes de conversa válidos: .corrupt-* e temporários do AtomicFile ficam de fora.
            foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
            {
                var sessionId = Path.GetFileNameWithoutExtension(file);
                if (!WorkspaceSessionIds.IsValid(sessionId)) continue;
                if (LoadUnlocked(projectId, sessionId) is { } session) sessions.Add(session);
            }
            return sessions;
        }
    }

    public void Save(WorkspaceSessionDocument session)
    {
        if (!Ids.IsProjectId(session.ProjectId)) throw new InvalidOperationException("Id de projeto inválido.");
        if (!WorkspaceSessionIds.IsValid(session.SessionId)) throw new InvalidOperationException("Id de conversa inválido.");
        if (session.Contract != WorkspaceSessionContract.Version)
            throw new InvalidOperationException("Contrato de sessão inválido.");
        lock (_gate)
        {
            Directory.CreateDirectory(FolderOf(session.ProjectId));
            AtomicFile.Write(PathOf(session.ProjectId, session.SessionId), JsonSerializer.Serialize(Clone(session), IntegrationJson.Options));
        }
    }

    public bool Delete(string projectId, string sessionId)
    {
        if (!Ids.IsProjectId(projectId) || !WorkspaceSessionIds.IsValid(sessionId)) return false;
        lock (_gate)
        {
            var path = PathOf(projectId, sessionId);
            if (!File.Exists(path)) return false;
            File.Delete(path);
            return true;
        }
    }

    private WorkspaceSessionDocument? LoadUnlocked(string projectId, string sessionId) =>
        AtomicFile.ReadJson<WorkspaceSessionDocument>(PathOf(projectId, sessionId), IntegrationJson.Options,
            session => IsValid(session, projectId, sessionId));

    private static bool IsValid(WorkspaceSessionDocument session, string projectId, string sessionId) =>
        session.Contract == WorkspaceSessionContract.Version
        && session.ProjectId == projectId
        && session.SessionId == sessionId
        && session.Messages is not null
        && session.Version >= 0;

    private string FolderOf(string projectId) => Path.Combine(dataRoot, "projects", projectId, "sessions");

    private string PathOf(string projectId, string sessionId) => Path.Combine(FolderOf(projectId), sessionId + ".json");

    private static WorkspaceSessionDocument Clone(WorkspaceSessionDocument source) => new()
    {
        Contract = source.Contract,
        ProjectId = source.ProjectId,
        SessionId = source.SessionId,
        Title = source.Title,
        CreatedAt = source.CreatedAt,
        ArchivedAt = source.ArchivedAt,
        Version = source.Version,
        UpdatedAt = source.UpdatedAt,
        Messages = (source.Messages ?? []).Select(item => new WorkspaceSessionMessage
        {
            Id = item.Id,
            Role = item.Role,
            Text = item.Text,
            BootId = item.BootId,
            At = item.At,
            Attachments = (item.Attachments ?? []).Select(attachment => new WorkspaceSessionAttachmentRef
            {
                Id = attachment.Id,
                Name = attachment.Name,
                MediaType = attachment.MediaType,
                ByteLength = attachment.ByteLength
            }).ToList(),
            Tools = (item.Tools ?? []).Select(tool => new WorkspaceSessionToolUse
            {
                CapabilityId = tool.CapabilityId,
                Name = tool.Name,
                Status = tool.Status,
                Headline = tool.Headline,
                ErrorCode = tool.ErrorCode,
                Query = tool.Query
            }).ToList()
        }).ToList(),
        Crumbs = (source.Crumbs ?? []).Select(item => new WorkspaceSessionCrumb
        {
            Route = item.Route,
            Label = item.Label,
            BootId = item.BootId,
            At = item.At
        }).ToList()
    };
}
