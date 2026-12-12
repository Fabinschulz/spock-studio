using System.Text.Json.Nodes;

namespace Mariliz.Application.Integrations;

// Lê do JSON do Jira o que o ticket tem além do resumo. O texto vem de terceiros: sai com teto, e o que o Jira não entregou fica
// nulo («não lido»), nunca vazio. Cada parte registra de onde veio.
internal static class JiraTicketReader
{
    public const string SearchSource = "campo fields.{0} da busca (GET /rest/api/3/search/jql)";
    public const string McpSource = "campo fields.{0} da busca do servidor MCP (searchJiraIssuesUsingJql)";
    public const string CommentEndpoint = "GET /rest/api/3/issue/{key}/comment";
    public const string RemoteLinkEndpoint = "GET /rest/api/3/issue/{key}/remotelink";

    // Os campos que a busca pede, além dos do resumo, para montar o detalhe de uma vez só.
    public const string SearchFields = "comment,subtasks,components,attachment";

    public static WorkItemDetail FromFields(JsonObject fields, string? acceptanceField, bool oauth)
    {
        var template = oauth ? McpSource : SearchSource;
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        var gaps = new Dictionary<string, string>(StringComparer.Ordinal);

        var (comments, total) = CommentsOf(fields["comment"]);
        if (comments is null) gaps[WorkItemDetail.CommentsPart] = GapNotDelivered;
        else sources[WorkItemDetail.CommentsPart] = string.Format(template, "comment");

        var subtasks = Subtasks(fields["subtasks"]);
        Track(WorkItemDetail.SubtasksPart, "subtasks", subtasks is null);

        var components = Components(fields["components"]);
        Track(WorkItemDetail.ComponentsPart, "components", components is null);

        var links = Links(fields["issuelinks"]);
        Track(WorkItemDetail.LinksPart, "issuelinks", links is null);

        var attachments = Attachments(fields["attachment"]);
        Track(WorkItemDetail.AttachmentsPart, "attachment", attachments is null);

        WorkItemCustomField? criteria = null;
        if (acceptanceField is not null)
        {
            if (fields.ContainsKey(acceptanceField) && WorkItemText.ClipBlock(AtlassianDocument.ToText(fields[acceptanceField]), WorkItemText.MaxDescriptionChars) is { } text)
            {
                criteria = new WorkItemCustomField(acceptanceField, text);
                sources[WorkItemDetail.AcceptanceCriteriaPart] = string.Format(template, acceptanceField);
            }
            else if (!fields.ContainsKey(acceptanceField)) gaps[WorkItemDetail.AcceptanceCriteriaPart] = GapNotDelivered;
        }

        // Os links remotos só existem em outra chamada: o detalhe da busca não os tem. Pelo login com a conta não há chamada que os leia.
        gaps[WorkItemDetail.RemoteLinksPart] = oauth ? GapOAuthNotSupported : GapNeedsItemRead;

        return new WorkItemDetail(comments, total, subtasks, components, links, RemoteLinks: null, attachments, criteria, sources, gaps);

        void Track(string part, string field, bool missing)
        {
            if (missing) gaps[part] = GapNotDelivered;
            else sources[part] = string.Format(template, field);
        }
    }

    // O servidor ou o provedor não mandou o campo (o servidor MCP descarta o que não conhece, sem erro).
    public const string GapNotDelivered = "NOT_DELIVERED";

    // Só a leitura do item (e não a busca) traz esta parte.
    public const string GapNeedsItemRead = "NEEDS_ITEM_READ";

    public const string GapForbidden = "FORBIDDEN";
    public const string GapOAuthNotSupported = "OAUTH_NOT_SUPPORTED";

    // Um objeto com `comments`: o teto fica nos mais recentes, na ordem em que foram escritos.
    public static (IReadOnlyList<WorkItemComment>? Comments, int? Total) CommentsOf(JsonNode? node)
    {
        if (node is not JsonObject block || block["comments"] is not JsonArray array) return (null, null);

        var all = ConnectorJson.Objects(array).Select(Comment).OfType<WorkItemComment>().OrderBy(comment => comment.CreatedAt).ToList();
        var reported = block["total"] is JsonValue value && value.TryGetValue<int>(out var total) ? Math.Max(total, all.Count) : all.Count;
        return (all.Count > WorkItemDetail.MaxComments ? all[^WorkItemDetail.MaxComments..] : all, reported);
    }

    public static WorkItemComment? Comment(JsonObject comment)
    {
        var text = WorkItemText.ClipBlock(AtlassianDocument.ToText(comment["body"]), WorkItemDetail.MaxCommentChars);
        var at = ConnectorJson.Date(comment["created"]);
        if (text is null || at is null) return null;
        return new WorkItemComment(WorkItemText.ClipLine(ConnectorJson.Text(comment["author"]?["displayName"]), 100) ?? "(sem nome)", at.Value, text);
    }

    public static IReadOnlyList<WorkItemSubtask>? Subtasks(JsonNode? node)
    {
        if (node is not JsonArray array) return null;
        return ConnectorJson.Objects(array)
            .Select(task => (Key: ConnectorJson.Text(task["key"]), Fields: task["fields"] as JsonObject))
            .Where(task => task.Key is not null)
            .Take(WorkItemDetail.MaxSubtasks)
            .Select(task => new WorkItemSubtask(
                task.Key!,
                WorkItemText.ClipLine(ConnectorJson.Text(task.Fields?["summary"])) ?? "",
                ConnectorJson.Text(task.Fields?["status"]?["name"]) ?? "",
                Category(task.Fields?["status"] as JsonObject)))
            .ToList();
    }

    public static IReadOnlyList<string>? Components(JsonNode? node)
    {
        if (node is not JsonArray array) return null;
        return ConnectorJson.Objects(array)
            .Select(component => WorkItemText.ClipLine(ConnectorJson.Text(component["name"]), 100))
            .OfType<string>()
            .Take(WorkItemDetail.MaxComponents)
            .ToList();
    }

    // Todos os tipos: o campo de bloqueio muda de site para site, então a classificação fica a cargo de quem lê (tipo e direção vão juntos).
    public static IReadOnlyList<WorkItemLink>? Links(JsonNode? node)
    {
        if (node is not JsonArray array) return null;

        var links = new List<WorkItemLink>();
        foreach (var link in ConnectorJson.Objects(array))
        {
            var type = link["type"] as JsonObject;
            foreach (var (side, direction, relationField) in new[]
                     {
                         ("inwardIssue", WorkItemDirections.Inward, "inward"), ("outwardIssue", WorkItemDirections.Outward, "outward")
                     })
            {
                if (link[side] is not JsonObject other || ConnectorJson.Text(other["key"]) is not { } key) continue;
                links.Add(new WorkItemLink(
                    WorkItemText.ClipLine(ConnectorJson.Text(type?["name"]), 100) ?? "",
                    direction,
                    WorkItemText.ClipLine(ConnectorJson.Text(type?[relationField]), 100) ?? "",
                    key,
                    WorkItemText.ClipLine(ConnectorJson.Text(other["fields"]?["summary"])),
                    ConnectorJson.Text(other["fields"]?["status"]?["name"])));
            }
        }
        return links.Take(WorkItemDetail.MaxLinks).ToList();
    }

    public static IReadOnlyList<WorkItemRemoteLink> RemoteLinks(JsonNode? node)
    {
        var links = new List<WorkItemRemoteLink>();
        foreach (var link in ConnectorJson.Objects(node))
        {
            var target = link["object"] as JsonObject;
            if (SafeUrl(ConnectorJson.Text(target?["url"])) is not { } url) continue;
            links.Add(new WorkItemRemoteLink(
                WorkItemText.ClipLine(ConnectorJson.Text(target?["title"])) ?? url,
                url,
                WorkItemText.ClipLine(ConnectorJson.Text(link["relationship"]), 100)));
        }
        return links.Take(WorkItemDetail.MaxRemoteLinks).ToList();
    }

    public static IReadOnlyList<WorkItemAttachmentMeta>? Attachments(JsonNode? node)
    {
        if (node is not JsonArray array) return null;
        return ConnectorJson.Objects(array)
            .Select(file => (Id: ConnectorJson.Text(file["id"]), File: file))
            .Where(file => file.Id is not null)
            .Take(WorkItemDetail.MaxAttachments)
            .Select(file => new WorkItemAttachmentMeta(
                file.Id!,
                WorkItemText.ClipLine(ConnectorJson.Text(file.File["filename"]), 150) ?? "anexo",
                ConnectorJson.Text(file.File["mimeType"]),
                file.File["size"] is JsonValue size && size.TryGetValue<long>(out var bytes) ? Math.Max(0, bytes) : 0,
                WorkItemText.ClipLine(ConnectorJson.Text(file.File["author"]?["displayName"]), 100),
                ConnectorJson.Date(file.File["created"])))
            .ToList();
    }

    // O link é dado de terceiros e vai à tela e à IDE: só http e https, sem credencial embutida, sem consulta nem fragmento (que podem
    // levar token ou assinatura) e com teto.
    private static string? SafeUrl(string? url)
    {
        if (url is null || url.Length > 2_000 || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme is not ("http" or "https") || uri.UserInfo.Length > 0) return null;
        return uri.GetLeftPart(UriPartial.Path);
    }

    private static string Category(JsonObject? status) => ConnectorJson.Text(status?["statusCategory"]?["key"]) switch
    {
        "done" => StatusCategories.Done,
        "indeterminate" => StatusCategories.InProgress,
        _ => StatusCategories.Todo
    };
}
