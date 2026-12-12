namespace Mariliz.Application.Integrations;

// O que o ticket tem além do resumo: conversa, subtarefas, componentes, vínculos, links externos e anexos. Só fatos do provedor, e
// aditivo: um campo nulo quer dizer "não foi lido" (item sincronizado antes, ou o acesso não entrega); lista vazia, "lido e não há".
// Texto de terceiros (comentários, títulos, nomes de arquivo) entra com teto e nunca alimenta o índice de conhecimento nem os números.
/// <param name="Comments">Os mais recentes, em ordem cronológica, até <see cref="MaxComments"/>.</param>
/// <param name="CommentsTotal">O total que o provedor informou; maior que a lista quando o teto cortou.</param>
/// <param name="Links">Todos os vínculos entre itens, com o tipo e a direção (não só os bloqueios).</param>
/// <param name="RemoteLinks">Links para fora do provedor (documento, pull request, página). Só vêm de uma chamada própria por item.</param>
/// <param name="Attachments">Só os metadados: o conteúdo é baixado à parte, com limite e verificação de tipo.</param>
/// <param name="Sources">Para cada parte, de onde veio (campo ou endpoint), para quem lê conferir.</param>
/// <param name="Gaps">Para cada parte que não foi lida, o motivo em código (por exemplo FORBIDDEN ou OAUTH_NOT_SUPPORTED).</param>
public sealed record WorkItemDetail(
    IReadOnlyList<WorkItemComment>? Comments = null,
    int? CommentsTotal = null,
    IReadOnlyList<WorkItemSubtask>? Subtasks = null,
    IReadOnlyList<string>? Components = null,
    IReadOnlyList<WorkItemLink>? Links = null,
    IReadOnlyList<WorkItemRemoteLink>? RemoteLinks = null,
    IReadOnlyList<WorkItemAttachmentMeta>? Attachments = null,
    WorkItemCustomField? AcceptanceCriteriaField = null,
    IReadOnlyDictionary<string, string>? Sources = null,
    IReadOnlyDictionary<string, string>? Gaps = null)
{
    public const int MaxComments = 40;
    public const int MaxCommentChars = 2_000;
    public const int MaxSubtasks = 50;
    public const int MaxComponents = 30;
    public const int MaxLinks = 50;
    public const int MaxRemoteLinks = 30;
    public const int MaxAttachments = 50;

    public const string CommentsPart = "comments";
    public const string SubtasksPart = "subtasks";
    public const string ComponentsPart = "components";
    public const string LinksPart = "links";
    public const string RemoteLinksPart = "remoteLinks";
    public const string AttachmentsPart = "attachments";
    public const string AcceptanceCriteriaPart = "acceptanceCriteriaField";

    public bool CommentsTruncated => CommentsTotal is { } total && Comments is { } kept && total > kept.Count;

    // Uma nova leitura só traz a lista de issues: o que ela não sabe (links remotos, comentários completos) não pode apagar o que
    // uma leitura por item já guardou.
    public WorkItemDetail Preserving(WorkItemDetail? stored)
    {
        if (stored is null) return this;

        var keepRemote = RemoteLinks is null && stored.RemoteLinks is not null;
        var keepComments = CommentsTruncated && stored.Comments is { } older && older.Count > (Comments?.Count ?? 0);
        if (!keepRemote && !keepComments) return this;

        var sources = new Dictionary<string, string>(Sources ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        var gaps = new Dictionary<string, string>(Gaps ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        if (keepRemote) Take(RemoteLinksPart);
        if (keepComments) Take(CommentsPart);
        return this with
        {
            RemoteLinks = keepRemote ? stored.RemoteLinks : RemoteLinks,
            Comments = keepComments ? stored.Comments : Comments,
            CommentsTotal = keepComments ? Math.Max(stored.CommentsTotal ?? 0, CommentsTotal ?? 0) : CommentsTotal,
            Sources = sources.Count == 0 ? null : sources,
            Gaps = gaps.Count == 0 ? null : gaps
        };

        void Take(string part)
        {
            if (stored.Sources is not null && stored.Sources.TryGetValue(part, out var source)) sources[part] = source;
            gaps.Remove(part);
        }
    }
}

public sealed record WorkItemComment(string Author, DateTimeOffset CreatedAt, string Text);

public sealed record WorkItemSubtask(string Key, string Title, string Status, string StatusCategory);

/// <param name="Direction">inward ou outward, do ponto de vista deste item.</param>
/// <param name="Relation">Como o provedor descreve a relação nessa direção («is blocked by», «blocks», «relates to»).</param>
public sealed record WorkItemLink(string Type, string Direction, string Relation, string Key, string? Title, string? Status);

public sealed record WorkItemRemoteLink(string Title, string Url, string? Relationship);

public sealed record WorkItemAttachmentMeta(string Id, string Name, string? MimeType, long Size, string? Author, DateTimeOffset? CreatedAt);

/// <param name="FieldId">O campo do provedor de onde o texto saiu (customfield_NNNNN), como a pessoa o configurou na conexão.</param>
public sealed record WorkItemCustomField(string FieldId, string Text);

public static class WorkItemDirections
{
    public const string Inward = "inward";
    public const string Outward = "outward";
}
