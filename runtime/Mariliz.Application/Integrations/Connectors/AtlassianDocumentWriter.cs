using System.Text.Json.Nodes;

namespace Mariliz.Application.Integrations;

// O inverso de AtlassianDocument: monta o documento da API v3 do Jira a partir dos blocos neutros que a pessoa viu na prévia. Cada bloco
// vira exatamente um nó, sem interpretar marcação: o que a prévia mostra é o que o Jira recebe.
internal static class AtlassianDocumentWriter
{
    public static JsonObject Build(IReadOnlyList<RichBlock> blocks)
    {
        var content = new JsonArray();
        foreach (var block in blocks)
        {
            switch (block.Kind)
            {
                case RichBlock.Heading when !string.IsNullOrWhiteSpace(block.Text):
                    content.Add(new JsonObject { ["type"] = "heading", ["attrs"] = new JsonObject { ["level"] = 3 }, ["content"] = Inline(block.Text) });
                    break;
                case RichBlock.Paragraph when !string.IsNullOrWhiteSpace(block.Text):
                    content.Add(new JsonObject { ["type"] = "paragraph", ["content"] = Inline(block.Text) });
                    break;
                case RichBlock.List when block.Items is { Count: > 0 }:
                    var items = new JsonArray();
                    foreach (var item in block.Items.Where(item => !string.IsNullOrWhiteSpace(item)))
                        items.Add(new JsonObject { ["type"] = "listItem", ["content"] = new JsonArray(new JsonObject { ["type"] = "paragraph", ["content"] = Inline(item) }) });
                    if (items.Count > 0) content.Add(new JsonObject { ["type"] = "bulletList", ["content"] = items });
                    break;
            }
        }

        // Um documento sem conteúdo é recusado pelo Jira.
        if (content.Count == 0) content.Add(new JsonObject { ["type"] = "paragraph", ["content"] = Inline("-") });
        return new JsonObject { ["type"] = "doc", ["version"] = 1, ["content"] = content };
    }

    private static JsonArray Inline(string text) => new(new JsonObject { ["type"] = "text", ["text"] = text });
}
