using Mariliz.Application.Execution;
using Mariliz.Application.WorkspaceSession;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Boot;

public sealed record BootAttachmentDraft(string Name, string? MediaType, long? ByteLength);

/// <summary>Metadados de anexo no pedido do Boot; sem bytes.</summary>
public sealed class BootRequestAttachmentRef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? MediaType { get; set; }
    public long? ByteLength { get; set; }
}

public static class BootRequestAttachments
{
    public const int MaxPerRequest = 8;
    public const int MaxName = 200;
    public const int MaxMediaType = 120;
    public const long MaxBytes = 50L * 1024 * 1024;

    public static List<BootRequestAttachmentRef> Normalize(IReadOnlyList<BootAttachmentDraft>? drafts)
    {
        if (drafts is null || drafts.Count == 0) return [];
        if (drafts.Count > MaxPerRequest)
            throw new EngineException("BOOT_INVALID", $"O pedido aceita no máximo {MaxPerRequest} anexos.");

        var list = new List<BootRequestAttachmentRef>(drafts.Count);
        foreach (var draft in drafts)
            list.Add(NormalizeOne(draft));
        return list;
    }

    private static BootRequestAttachmentRef NormalizeOne(BootAttachmentDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.Name))
            throw new EngineException("BOOT_INVALID", "Cada anexo precisa de um nome.");
        var name = draft.Name.Trim();
        if (name.Length > MaxName)
            throw new EngineException("BOOT_INVALID", $"O nome do anexo passa de {MaxName} caracteres.");
        if (name.Contains('/') || name.Contains('\\') || name is "." or "..")
            throw new EngineException("BOOT_INVALID", "O nome do anexo não pode ser um caminho.");

        string? mediaType = null;
        if (!string.IsNullOrWhiteSpace(draft.MediaType))
        {
            mediaType = draft.MediaType.Trim();
            if (mediaType.Length > MaxMediaType)
                throw new EngineException("BOOT_INVALID", $"O tipo do anexo passa de {MaxMediaType} caracteres.");
        }

        long? bytes = null;
        if (draft.ByteLength is not null)
        {
            if (draft.ByteLength < 0)
                throw new EngineException("BOOT_INVALID", "O tamanho do anexo não pode ser negativo.");
            if (draft.ByteLength > MaxBytes)
                throw new EngineException("BOOT_INVALID", $"O anexo passa de {MaxBytes} bytes.");
            bytes = draft.ByteLength;
        }

        return new BootRequestAttachmentRef
        {
            Id = WorkspaceSessionAttachmentIds.New(),
            Name = SecretScanner.RedactLines(name),
            MediaType = mediaType,
            ByteLength = bytes
        };
    }
}

public static class BootHarnessStates
{
    public const string Unknown = "unknown";
    public const string Absent = "absent";
    public const string Applied = "applied";
    public const string Drift = "drift";
}