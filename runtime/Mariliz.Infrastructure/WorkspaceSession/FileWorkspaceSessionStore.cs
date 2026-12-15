using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.WorkspaceSession;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.WorkspaceSession;

/// <summary>
/// Um arquivo por projeto em <c>projects/{id}/sessions/workspace.json</c> (ADR-0019).
/// Gravado inteiro; ilegível vai para <c>.corrupt-*</c> e a leitura seguinte começa vazia.
/// Sessões antigas sem <c>crumbs</c> ou <c>attachments</c> continuam válidas.
/// </summary>
public sealed class FileWorkspaceSessionStore(string dataRoot) : IWorkspaceSessionStore
{
    private readonly object _gate = new();

    public WorkspaceSessionDocument? Load(string projectId)
    {
        if (!Ids.IsProjectId(projectId)) return null;
        lock (_gate)
            return AtomicFile.ReadJson<WorkspaceSessionDocument>(PathOf(projectId), IntegrationJson.Options, session => IsValid(session, projectId));
    }

    public void Save(WorkspaceSessionDocument session)
    {
        if (!Ids.IsProjectId(session.ProjectId)) throw new InvalidOperationException("Id de projeto inválido.");
        if (session.Contract != WorkspaceSessionContract.Version)
            throw new InvalidOperationException("Contrato de sessão inválido.");
        lock (_gate)
            AtomicFile.Write(PathOf(session.ProjectId), JsonSerializer.Serialize(Clone(session), IntegrationJson.Options));
    }

    private static bool IsValid(WorkspaceSessionDocument session, string projectId) =>
        session.Contract == WorkspaceSessionContract.Version
        && session.ProjectId == projectId
        && session.Messages is not null
        && session.Version >= 0;

    private string PathOf(string projectId)
    {
        var folder = Path.Combine(dataRoot, "projects", projectId, "sessions");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, "workspace.json");
    }

    private static WorkspaceSessionDocument Clone(WorkspaceSessionDocument source) => new()
    {
        Contract = source.Contract,
        ProjectId = source.ProjectId,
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
