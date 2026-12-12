using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Integrations;

public static class TicketErrors
{
    public static EngineException ItemNotSynced() =>
        new("INTEGRATION_ITEM_NOT_SYNCED", "Este item ainda não foi sincronizado neste projeto. Sincronize a fonte e tente de novo.");

    public static EngineException DetailUnsupported() =>
        new("INTEGRATION_DETAIL_UNSUPPORTED", "Este provedor não oferece a leitura do ticket por inteiro.");
}

/// <param name="Attachments">Um registro por anexo do ticket: baixado, recusado (com o motivo), falhou ou ainda não baixado.</param>
public sealed record PreparedTicket(string Key, WorkItemDetail Detail, IReadOnlyList<AttachmentRecord> Attachments);

// Lê o ticket inteiro de um item já sincronizado (comentários completos, links externos, anexos) e baixa os anexos permitidos para a
// pasta de dados do Spock. Só leitura no provedor, e só quando a pessoa (ou a IDE, pelo motor) pede: a sincronização não baixa nada.
public sealed class WorkItemTicketService(
    ProjectIntegrationService projects,
    ConnectionService connections,
    ConnectorRegistry connectors,
    ISyncedDataStore data,
    SyncActivity activity,
    IClock clock,
    IAuditLog audit,
    IAttachmentStorage? storage = null,
    AttachmentLimits? limits = null)
{
    private readonly AttachmentLimits _limits = limits ?? AttachmentLimits.Default;

    public AttachmentLimits Limits => _limits;

    public async Task<PreparedTicket> PrepareAsync(string projectId, string integrationId, string key, bool downloadAttachments, CancellationToken ct)
    {
        var integration = projects.Require(projectId, integrationId);
        if (activity.IsRunning(integration.Id)) throw IntegrationErrors.SyncRunning();
        if (connectors.Require(integration.Provider) is not IWorkItemDetailConnector reader) throw TicketErrors.DetailUnsupported();

        var wanted = WorkItemLookupKey(key);
        var stored = data.Read(integration.ProjectId, integration.Id).Items.Values
            .FirstOrDefault(item => item.Item.Kind == DataKinds.Issues && string.Equals(item.Item.ExternalId, wanted, StringComparison.OrdinalIgnoreCase))
            ?? throw TicketErrors.ItemNotSynced();

        var access = await connections.AccessForAsync(connections.Require(integration.ConnectionId), ct);
        var detail = await reader.FetchWorkItemDetailAsync(access, integration.Scope, stored.Item.ExternalId, ct);

        var records = downloadAttachments
            ? await DownloadAsync(integration, stored.Item.ExternalId, detail, connectors.Require(integration.Provider) as IAttachmentConnector, access, ct)
            : Compose(integration.ProjectId, stored.Item.ExternalId, detail.Attachments);

        // Relê antes de gravar: a leitura demorou, e a gravação é do arquivo inteiro.
        var synced = data.Read(integration.ProjectId, integration.Id);
        if (synced.Items.Values.FirstOrDefault(item => item.Item.Kind == DataKinds.Issues && item.Item.ExternalId == stored.Item.ExternalId) is { } current)
        {
            synced.Upsert(current.Item with { Detail = detail }, clock.UtcNow);
            data.Write(integration.ProjectId, integration.Id, synced);
        }

        RecordAudit(integration, detail, records);
        return new PreparedTicket(stored.Item.ExternalId, detail, records);
    }

    /// <summary>Os anexos do ticket como a IDE os vê: o que o provedor listou, com o estado de cada um segundo o registro do disco.</summary>
    public IReadOnlyList<AttachmentRecord> Compose(string projectId, string key, IReadOnlyList<WorkItemAttachmentMeta>? metas)
    {
        if (metas is null) return [];
        var registry = Registry(projectId, key).ToDictionary(record => record.Id, StringComparer.Ordinal);
        return metas.Select(meta => registry.TryGetValue(meta.Id, out var record) && record.Size == meta.Size
            ? record
            : Pending(meta)).ToList();
    }

    private async Task<IReadOnlyList<AttachmentRecord>> DownloadAsync(
        ProjectIntegration integration, string key, WorkItemDetail detail, IAttachmentConnector? downloader, ConnectorAccess access, CancellationToken ct)
    {
        var metas = detail.Attachments ?? [];
        var previous = Registry(integration.ProjectId, key).ToDictionary(record => record.Id, StringComparer.Ordinal);
        var records = new List<AttachmentRecord>();
        var files = 0;
        long total = 0;
        string? stoppedBy = null;

        foreach (var meta in metas)
        {
            if (previous.TryGetValue(meta.Id, out var kept) && kept.State == AttachmentStates.Downloaded && kept.Size == meta.Size)
            {
                records.Add(kept);
                files++;
                total += kept.Size;
                continue;
            }

            if (stoppedBy is not null)
            {
                records.Add(Failed(meta, stoppedBy));
                continue;
            }

            var mime = AttachmentPolicy.ResolveMime(meta.Name, meta.MimeType);
            var early = Early(meta, mime, files, total);
            if (early is not null)
            {
                records.Add(Refused(meta, early));
                continue;
            }

            if (storage is null || downloader is null || !downloader.CanDownloadAttachments(access))
            {
                records.Add(Refused(meta, AttachmentCodes.NotSupported));
                continue;
            }

            AttachmentDownload result;
            try
            {
                result = await downloader.DownloadAttachmentAsync(access, meta.Id, _limits.MaxBytes, ct);
            }
            catch (EngineException ex) when (ex.Code is IntegrationErrors.AuthFailedCode or IntegrationErrors.ReauthRequiredCode or "INTEGRATION_RATE_LIMITED" or "INTEGRATION_UNAVAILABLE")
            {
                // Vale para todos os demais anexos: para de chamar o provedor e deixa a próxima preparação tentar de novo.
                stoppedBy = ex.Code;
                records.Add(Failed(meta, ex.Code));
                continue;
            }

            if (result.Content is not { } content)
            {
                records.Add(Refused(meta, result.RefusalCode ?? AttachmentCodes.DownloadFailed));
                continue;
            }

            if (content.LongLength > _limits.MaxBytes)
            {
                records.Add(Refused(meta, AttachmentCodes.TooLarge));
                continue;
            }

            if (!AttachmentPolicy.ContentMatches(mime!, content))
            {
                records.Add(Refused(meta, AttachmentCodes.TypeNotAllowed));
                continue;
            }

            var path = storage.Save(integration.ProjectId, key, AttachmentPolicy.StoredName(meta.Id, meta.Name), content);
            files++;
            total += content.LongLength;
            records.Add(new AttachmentRecord(
                meta.Id, meta.Name, mime, content.LongLength, AttachmentStates.Downloaded, null, null, path,
                Convert.ToHexStringLower(SHA256.HashData(content)), clock.UtcNow));
        }

        storage?.Write(integration.ProjectId, key, records);
        return records;
    }

    // As recusas que se decidem só pelos metadados, antes de gastar uma chamada.
    private string? Early(WorkItemAttachmentMeta meta, string? mime, int files, long total)
    {
        if (!AttachmentPolicy.IsValidId(meta.Id)) return AttachmentCodes.InvalidId;
        if (mime is null) return AttachmentCodes.TypeNotAllowed;
        if (meta.Size > _limits.MaxBytes) return AttachmentCodes.TooLarge;
        if (files >= _limits.MaxFiles || total + meta.Size > _limits.MaxTotalBytes) return AttachmentCodes.LimitReached;
        return null;
    }

    private IReadOnlyList<AttachmentRecord> Registry(string projectId, string key) => storage?.Read(projectId, key) ?? [];

    private AttachmentRecord Pending(WorkItemAttachmentMeta meta) =>
        new(meta.Id, meta.Name, meta.MimeType, meta.Size, AttachmentStates.NotDownloaded, null, null, null, null, clock.UtcNow);

    private AttachmentRecord Refused(WorkItemAttachmentMeta meta, string code) =>
        new(meta.Id, meta.Name, meta.MimeType, meta.Size, AttachmentStates.Refused, code, AttachmentCodes.Reason(code, _limits), null, null, clock.UtcNow);

    // O texto do motivo de uma falha passageira é o do código de integração, sem nada vindo do provedor.
    private AttachmentRecord Failed(WorkItemAttachmentMeta meta, string code) =>
        new(meta.Id, meta.Name, meta.MimeType, meta.Size, AttachmentStates.Failed, code, "O provedor não respondeu a tempo ou recusou a credencial; a próxima preparação tenta de novo.", null, null, clock.UtcNow);

    private static string WorkItemLookupKey(string key) => (key ?? "").Trim().TrimStart('#');

    // Só contagens: nem a chave, nem o título, nem o nome de arquivo, nem endereço nenhum entra na trilha.
    private void RecordAudit(ProjectIntegration integration, WorkItemDetail detail, IReadOnlyList<AttachmentRecord> records) =>
        audit.Record(AuditActions.IntegrationWorkItemPrepared, new JsonObject
        {
            ["projectId"] = integration.ProjectId,
            ["integrationId"] = integration.Id,
            ["comments"] = detail.Comments?.Count ?? 0,
            ["subtasks"] = detail.Subtasks?.Count ?? 0,
            ["links"] = detail.Links?.Count ?? 0,
            ["remoteLinks"] = detail.RemoteLinks?.Count ?? 0,
            ["attachments"] = records.Count,
            ["downloaded"] = records.Count(record => record.State == AttachmentStates.Downloaded),
            ["refused"] = records.Count(record => record.State is AttachmentStates.Refused or AttachmentStates.Failed)
        });
}
