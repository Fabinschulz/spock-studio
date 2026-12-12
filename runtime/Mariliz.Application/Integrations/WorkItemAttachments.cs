using System.Text;
using System.Text.RegularExpressions;

namespace Mariliz.Application.Integrations;

public static class AttachmentStates
{
    /// <summary>Só se sabe os metadados: ninguém pediu para baixar ainda.</summary>
    public const string NotDownloaded = "not_downloaded";

    public const string Downloaded = "downloaded";

    /// <summary>A política ou o provedor recusou, e repetir não muda: o motivo vai no código.</summary>
    public const string Refused = "refused";

    /// <summary>Falha passageira (rede, limite do provedor): a próxima preparação tenta de novo.</summary>
    public const string Failed = "failed";
}

// Todo anexo que não chega tem um destes motivos. Nunca silêncio.
public static class AttachmentCodes
{
    public const string Forbidden = "ATTACHMENT_FORBIDDEN";
    public const string TooLarge = "ATTACHMENT_TOO_LARGE";
    public const string TypeNotAllowed = "ATTACHMENT_TYPE_NOT_ALLOWED";
    public const string NotFound = "ATTACHMENT_NOT_FOUND";
    public const string NotSupported = "ATTACHMENT_NOT_SUPPORTED";
    public const string LimitReached = "ATTACHMENT_LIMIT_REACHED";
    public const string InvalidId = "ATTACHMENT_ID_INVALID";
    public const string RedirectRefused = "ATTACHMENT_REDIRECT_REFUSED";
    public const string DownloadFailed = "ATTACHMENT_DOWNLOAD_FAILED";

    public static string Reason(string code, AttachmentLimits limits) => code switch
    {
        Forbidden => "A credencial desta conexão não tem permissão para baixar este anexo.",
        TooLarge => $"O anexo passa do limite de {Megabytes(limits.MaxBytes)} por arquivo.",
        TypeNotAllowed => "O tipo do arquivo não está entre os permitidos (imagem png, jpeg, gif ou webp; pdf; texto, markdown, json, csv ou log) ou o conteúdo não confere com o tipo.",
        NotFound => "O provedor não encontrou o anexo (ele pode ter sido apagado).",
        NotSupported => "Este acesso ao provedor não alcança o conteúdo dos anexos (o login com a conta só lê os metadados). Use um token de API para baixá-los.",
        LimitReached => $"O ticket já tem anexos demais: o Spock baixa no máximo {limits.MaxFiles} arquivos e {Megabytes(limits.MaxTotalBytes)} por ticket.",
        InvalidId => "O provedor informou um identificador de anexo fora do formato esperado.",
        RedirectRefused => "O provedor mandou baixar o anexo de um endereço que o Spock não aceita, e a credencial não é enviada a outros domínios.",
        DownloadFailed => "O provedor respondeu fora do esperado ao baixar o anexo.",
        _ => "Anexo não baixado."
    };

    private static string Megabytes(long bytes) => $"{bytes / (1024d * 1024d):0.#} MB";
}

/// <param name="MaxBytes">Por arquivo.</param>
/// <param name="MaxFiles">Quantos arquivos por ticket.</param>
/// <param name="MaxTotalBytes">Soma dos arquivos baixados de um ticket.</param>
public sealed record AttachmentLimits(long MaxBytes = 10L * 1024 * 1024, int MaxFiles = 20, long MaxTotalBytes = 50L * 1024 * 1024)
{
    public static readonly AttachmentLimits Default = new();
}

/// <param name="Code">Nulo quando baixado; senão o motivo da recusa ou da falha (<see cref="AttachmentCodes"/> ou um código de integração).</param>
/// <param name="LocalPath">Só quando baixado: o caminho completo do arquivo, na pasta de dados do Spock.</param>
public sealed record AttachmentRecord(
    string Id, string Name, string? MimeType, long Size, string State, string? Code, string? Reason, string? LocalPath, string? Sha256,
    DateTimeOffset UpdatedAt);

// Decide o que se baixa e como o arquivo se chama no disco. Puro: sem rede nem disco.
public static partial class AttachmentPolicy
{
    private static readonly Dictionary<string, string> MimeByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".gif"] = "image/gif", [".webp"] = "image/webp",
        [".pdf"] = "application/pdf",
        [".txt"] = "text/plain", [".log"] = "text/plain", [".md"] = "text/markdown", [".markdown"] = "text/markdown",
        [".csv"] = "text/csv", [".json"] = "application/json"
    };

    private static readonly HashSet<string> AllowedMime = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/png", "image/jpeg", "image/gif", "image/webp", "application/pdf", "text/plain", "text/markdown", "text/csv", "application/json"
    };

    // Quando o provedor não sabe o tipo, vale a extensão.
    private static readonly HashSet<string> Unknown = new(StringComparer.OrdinalIgnoreCase) { "", "application/octet-stream", "binary/octet-stream" };

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public const int MaxNameChars = 100;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>O tipo que vale para o arquivo, ou nulo se ele não é permitido. O tipo declarado e a extensão precisam concordar.</summary>
    public static string? ResolveMime(string name, string? declared)
    {
        var mime = Normalize(declared);
        var extension = Path.GetExtension(name ?? "");
        var byExtension = MimeByExtension.GetValueOrDefault(extension);

        if (Unknown.Contains(mime)) return byExtension;
        if (!AllowedMime.Contains(mime)) return null;
        // Sem extensão não há o que contradizer; com extensão, ela precisa ser da mesma família do tipo declarado.
        if (extension.Length == 0) return mime;
        return byExtension is not null && Family(byExtension) == Family(mime) ? mime : null;
    }

    /// <summary>Confere os primeiros bytes com o tipo: um arquivo que se diz imagem e não é não passa.</summary>
    public static bool ContentMatches(string mime, ReadOnlySpan<byte> content) => mime switch
    {
        "image/png" => content.StartsWith(PngSignature),
        "image/jpeg" => content.Length >= 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF,
        "image/gif" => content.StartsWith("GIF87a"u8) || content.StartsWith("GIF89a"u8),
        "image/webp" => content.Length >= 12 && content[..4].SequenceEqual("RIFF"u8) && content.Slice(8, 4).SequenceEqual("WEBP"u8),
        "application/pdf" => content[..Math.Min(content.Length, 1024)].IndexOf("%PDF-"u8) >= 0,
        _ => !content[..Math.Min(content.Length, 8192)].Contains((byte)0)
    };

    /// <summary>O nome no disco: o id do anexo na frente (únicos e sem colisão entre dois «print.png») e o nome sem caminho, sem caractere proibido e com teto.</summary>
    public static string StoredName(string id, string name) => $"{id}__{SafeName(name)}";

    public static bool IsValidId(string? id) => id is not null && IdPattern().IsMatch(id);

    internal static string SafeName(string? name)
    {
        // Só o último trecho: "..\..\x.png" e "a/b/c.png" viram "x.png" e "c.png".
        var leaf = (name ?? "").Replace('\\', '/');
        leaf = leaf[(leaf.LastIndexOf('/') + 1)..];

        var clean = new StringBuilder();
        foreach (var c in leaf)
            clean.Append(char.IsControl(c) || "<>:\"|?*".Contains(c) ? '_' : c);

        var text = clean.ToString().Trim().TrimEnd('.', ' ');
        var extension = Path.GetExtension(text);
        var stem = text[..^extension.Length].TrimEnd('.', ' ');
        if (stem.Length == 0 || Reserved.Contains(stem)) stem = "anexo" + (stem.Length == 0 ? "" : "_" + stem);
        if (extension.Length > 12) extension = extension[..12];
        if (stem.Length + extension.Length > MaxNameChars) stem = stem[..(MaxNameChars - extension.Length)];
        return stem + extension;
    }

    private static string Normalize(string? mime) =>
        (mime ?? "").Split(';')[0].Trim().ToLowerInvariant();

    private static string Family(string mime) => mime.StartsWith("image/", StringComparison.Ordinal) ? "image" : mime == "application/pdf" ? "pdf" : "text";

    [GeneratedRegex("^[A-Za-z0-9_-]{1,40}$")]
    private static partial Regex IdPattern();
}
