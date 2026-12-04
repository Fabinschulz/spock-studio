using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Quality;

namespace Mariliz.Application.Mcp;

/// <summary>
/// De onde sai um item de trabalho para a IDE: só o que o Spock já sincronizou e só de vínculo que a política libera. É a regra única de
/// spock_work_item_context e do foco por item do Context Engine.
/// </summary>
internal static class WorkItemLookup
{
    internal sealed record Match(ProjectIntegration Integration, SyncedData Data, WorkItem Item);

    /// <summary>Só vínculo que libera ao menos os metadados: o resto não aparece nem como "existe, mas está fechado".</summary>
    public static List<Match> Find(IntegrationHub hub, string projectId, string key)
    {
        var matches = new List<Match>();
        foreach (var integration in hub.Projects.List(projectId).Where(link => link.Policy.Ide >= IdeLevel.Items).OrderBy(link => link.LinkedAt))
        {
            var data = hub.Projects.Data(integration);
            matches.AddRange(data.Items.Values.Select(stored => stored.Item)
                .Where(item => string.Equals(item.ExternalId, key, StringComparison.OrdinalIgnoreCase) && integration.Scope.DataKinds.Contains(item.Kind))
                .Select(item => new Match(integration, data, item)));
        }
        return matches;
    }

    /// <summary>O id como a pessoa o escreve (APP-123, 45 ou #45) e como o provedor o guarda.</summary>
    public static string Normalize(string key) => key.Trim().TrimStart('#');

    // O nível Full é o único que entrega a descrição; nos demais o motivo vai dito, para a IDE não achar que o item está vazio.
    public static (JsonObject? Description, string? Note) Description(ProjectIntegration integration, WorkItem item)
    {
        if (integration.Policy.Ide < IdeLevel.Full)
            return (null, "A política deste vínculo libera à IDE os metadados do item, não a descrição (nível 'items').");
        if (item.Description is not { } text) return (null, "O item não tem descrição, ou foi sincronizado antes de ela ser lida.");

        var clipped = WorkItemText.WasClipped(text);
        if (text.Length > WorkItemContextTool.MaxDeliveredDescription)
        {
            text = text[..WorkItemContextTool.MaxDeliveredDescription].TrimEnd() + WorkItemText.TruncationMark;
            clipped = true;
        }
        return (new JsonObject { ["text"] = text, ["untrusted"] = true, ["truncated"] = clipped }, null);
    }

    /// <summary>
    /// Critérios de aceite lidos da descrição (mesma regra da Qualidade), só no nível Full. Não inventa: se o texto não tiver
    /// seção ou Gherkin reconhecível, devolve nulo com o motivo.
    /// </summary>
    public static (JsonObject? Criteria, string? Note) AcceptanceCriteria(ProjectIntegration integration, WorkItem item)
    {
        if (integration.Policy.Ide < IdeLevel.Full)
            return (null, "A política deste vínculo libera à IDE os metadados do item, não a descrição nem os critérios (nível 'items').");
        if (item.Description is null)
            return (null, "Sem descrição sincronizada não há critérios para extrair.");

        var found = ItemCriteriaReader.Read(item.Description);
        if (found.Items.Count == 0)
            return (null, "Nenhum critério de aceite reconhecível na descrição (seção 'Critérios de aceite' / 'Acceptance Criteria' ou cenários Dado/Quando/Então).");

        return (new JsonObject
        {
            ["items"] = new JsonArray(found.Items.Select(criterion => (JsonNode)criterion).ToArray()),
            ["method"] = found.Method,
            ["truncated"] = found.Truncated,
            ["untrusted"] = true
        }, null);
    }

    public static string Category(string category) => category switch
    {
        StatusCategories.Done => "concluído",
        StatusCategories.InProgress => "em andamento",
        _ => "a fazer"
    };
}
