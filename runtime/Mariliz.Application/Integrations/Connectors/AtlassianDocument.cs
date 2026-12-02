using System.Text;
using System.Text.Json.Nodes;

namespace Mariliz.Application.Integrations;

// A descrição de uma issue do Jira Cloud (API v3) vem no formato de documento da Atlassian: uma árvore de blocos. Aqui vira texto
// simples, sem interpretar nada: só o que se lê na tela do Jira, com listas e parágrafos separados.
internal static class AtlassianDocument
{
    public static string? ToText(JsonNode? node)
    {
        if (node is JsonValue value) return value.TryGetValue<string>(out var plain) ? plain : null;
        if (node is not JsonObject document) return null;
        var text = new StringBuilder();
        Walk(document, text, null, 0);
        return text.ToString();
    }

    private static void Walk(JsonObject node, StringBuilder text, string? listKind, int index)
    {
        var type = ConnectorJson.Text(node["type"]);
        switch (type)
        {
            case "text":
                text.Append(ConnectorJson.Text(node["text"]));
                return;
            case "hardBreak":
                text.Append('\n');
                return;
            case "rule":
                text.Append("---\n");
                return;
            case "mention" or "emoji":
                text.Append(ConnectorJson.Text(node["attrs"]?["text"]) ?? ConnectorJson.Text(node["attrs"]?["shortName"]));
                return;
            case "inlineCard" or "blockCard":
                text.Append(ConnectorJson.Text(node["attrs"]?["url"]));
                return;
            case "media" or "mediaSingle" or "mediaGroup":
                return;
        }

        var children = ConnectorJson.Objects(node["content"]).ToList();
        if (type is "bulletList" or "orderedList")
        {
            for (var i = 0; i < children.Count; i++) Walk(children[i], text, type, i);
            return;
        }

        if (type == "listItem") text.Append(listKind == "orderedList" ? $"{index + 1}. " : "- ");
        foreach (var child in children) Walk(child, text, null, 0);
        if (type is "paragraph" or "heading" or "blockquote" or "panel" or "codeBlock" or "listItem" or "tableRow" or "table" or "decisionItem" or "taskItem")
        {
            if (text.Length > 0 && text[^1] != '\n') text.Append('\n');
        }
        else if (type is "tableCell" or "tableHeader")
        {
            text.Append(" | ");
        }
    }
}
