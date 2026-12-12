namespace Mariliz.Application.Integrations;

// Capacidade opcional de um conector: ler o ticket inteiro de um item (comentários completos, links externos, anexos). Só leitura.
public interface IWorkItemDetailConnector
{
    // Falha com EngineException tipada (credencial, limite, indisponível, item inexistente); o chamador decide o que fazer com cada uma.
    Task<WorkItemDetail> FetchWorkItemDetailAsync(ConnectorAccess access, DataScope scope, string key, CancellationToken ct);
}

// Capacidade opcional: baixar o conteúdo de um anexo com a credencial da conexão. Só GET; a credencial nunca vai a outro domínio.
public interface IAttachmentConnector
{
    /// <summary>Falso quando este acesso não alcança o conteúdo dos anexos (o login com a conta, por exemplo).</summary>
    bool CanDownloadAttachments(ConnectorAccess access);

    // Recusa esperada (permissão, tamanho, anexo apagado) volta no resultado; credencial, limite e indisponibilidade sobem como EngineException.
    Task<AttachmentDownload> DownloadAttachmentAsync(ConnectorAccess access, string attachmentId, long maxBytes, CancellationToken ct);
}

/// <param name="Content">Nulo quando houve recusa; então <paramref name="RefusalCode"/> diz por quê.</param>
public sealed record AttachmentDownload(byte[]? Content, string? RefusalCode = null)
{
    public static AttachmentDownload Of(byte[] content) => new(content);

    public static AttachmentDownload Refused(string code) => new(null, code);
}
