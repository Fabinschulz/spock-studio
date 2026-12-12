using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Planning;

/// <summary>
/// Lê e normaliza a seleção que chega pelo protocolo. Recusa o que não faz sentido (chave repetida, texto grande demais, tamanho de lista) em
/// vez de cortar em silêncio, e ordena tudo para que a mesma seleção, em qualquer ordem, dê a mesma entrada e o mesmo hash.
/// </summary>
internal static partial class PlanInputParser
{
    private const int MaxShort = 300;
    private const int MaxName = 100;

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._#-]{0,63}\z")]
    private static partial Regex KeyPattern();

    public static PlanInput Parse(RequestParams p)
    {
        if (p.Values?["items"] is not JsonArray array || array.Count == 0) throw new ParamException("'items' precisa ser uma lista com pelo menos um item.");
        if (p.Values["options"] is { } options && options is not JsonObject) throw new ParamException("'options' precisa ser um objeto.");
        return new PlanInput(Items(array, "items"), Options(p.Object("options")));
    }

    public static IReadOnlyList<PlanItemInput> Items(JsonArray array, string name)
    {
        if (array.Count > PlanLimits.MaxItems) throw new ParamException($"'{name}' passa de {PlanLimits.MaxItems} itens.");
        var items = new List<PlanItemInput>();
        foreach (var node in array)
        {
            if (node is not JsonObject obj) throw new ParamException($"'{name}' só aceita objetos.");
            var item = Item(obj);
            if (items.Any(existing => existing.Key == item.Key)) throw new ParamException($"A chave {item.Key} aparece mais de uma vez em '{name}'.");
            items.Add(item);
        }
        return [.. items.OrderBy(item => item.Key, StringComparer.Ordinal)];
    }

    public static string Key(string? value, string field)
    {
        var key = value?.Trim() ?? "";
        return KeyPattern().IsMatch(key) ? key : throw new ParamException($"'{field}' precisa ser uma chave de item (letras, números, '.', '_', '#' e '-', até 64 caracteres).");
    }

    private static PlanItemInput Item(JsonObject obj)
    {
        var key = Key(Text(obj, "key", 64), "key");
        var status = Text(obj, "status", MaxName);
        var parent = Text(obj, "parentKey", 64);
        return new PlanItemInput(
            key,
            Text(obj, "title", MaxShort) is { Length: > 0 } title ? title : key,
            Text(obj, "type", MaxName),
            Text(obj, "priority", MaxName),
            status,
            PlanningText.StatusCategory(Text(obj, "statusCategory", MaxName), status),
            Text(obj, "text", PlanLimits.MaxTextChars),
            Names(obj, "labels"),
            Names(obj, "components"),
            parent.Length == 0 ? null : Key(parent, "parentKey"),
            [.. Names(obj, "subtasks").Select(sub => Key(sub, "subtasks"))],
            Links(obj),
            Lines(obj, "criteria"));
    }

    private static IReadOnlyList<PlanLinkInput> Links(JsonObject obj)
    {
        if (obj["links"] is null) return [];
        if (obj["links"] is not JsonArray array) throw new ParamException("'links' precisa ser uma lista.");
        if (array.Count > PlanLimits.MaxLinksPerItem) throw new ParamException($"'links' passa de {PlanLimits.MaxLinksPerItem} ligações.");
        var links = new List<PlanLinkInput>();
        foreach (var node in array)
        {
            if (node is not JsonObject link) throw new ParamException("'links' só aceita objetos.");
            var type = LinkType(Text(link, "type", MaxName));
            var direction = Text(link, "direction", 20).ToLowerInvariant();
            if (direction.Length == 0) direction = PlanLinkKinds.Outward;
            if (direction is not (PlanLinkKinds.Outward or PlanLinkKinds.Inward)) throw new ParamException("'direction' da ligação precisa ser outward ou inward.");
            var status = Text(link, "status", MaxName);
            links.Add(new PlanLinkInput(type, direction, Key(Text(link, "key", 64), "key da ligação"), status.Length == 0 ? null : status,
                PlanningText.StatusCategory(Text(link, "statusCategory", MaxName), status)));
        }
        return [.. links.DistinctBy(link => (link.Key, link.Type, link.Direction)).OrderBy(link => link.Key, StringComparer.Ordinal).ThenBy(link => link.Type, StringComparer.Ordinal).ThenBy(link => link.Direction, StringComparer.Ordinal)];
    }

    private static string LinkType(string raw)
    {
        var value = raw.ToLowerInvariant();
        if (value.Contains("block", StringComparison.Ordinal) || value.Contains("bloque", StringComparison.Ordinal)) return PlanLinkKinds.Blocks;
        if (value.Contains("depend", StringComparison.Ordinal)) return PlanLinkKinds.Depends;
        if (value.Contains("duplic", StringComparison.Ordinal)) return PlanLinkKinds.Duplicates;
        return PlanLinkKinds.Relates;
    }

    private static PlanOptions Options(JsonObject? options)
    {
        var maxParallel = PlanLimits.DefaultParallel;
        if (options?["maxParallel"] is { } node)
            maxParallel = node is JsonValue value && value.TryGetValue<int>(out var number) && number is >= 1 and <= PlanLimits.MaxParallel
                ? number
                : throw new ParamException($"'options.maxParallel' precisa ser um inteiro de 1 a {PlanLimits.MaxParallel}.");
        return new PlanOptions(maxParallel, History(options));
    }

    private static IReadOnlyList<EffortSample> History(JsonObject? options)
    {
        if (options?["effortHistory"] is null) return [];
        if (options["effortHistory"] is not JsonArray array) throw new ParamException("'options.effortHistory' precisa ser uma lista.");
        if (array.Count > PlanLimits.MaxHistory) throw new ParamException($"'options.effortHistory' passa de {PlanLimits.MaxHistory} entradas.");
        var samples = new List<EffortSample>();
        foreach (var node in array)
        {
            if (node is not JsonObject sample) throw new ParamException("'options.effortHistory' só aceita objetos.");
            var type = Text(sample, "type", MaxName);
            if (type.Length == 0 || sample["hours"] is not JsonValue hours || !hours.TryGetValue<double>(out var value) || !double.IsFinite(value) || value <= 0 || value > 10_000)
                throw new ParamException("Cada entrada de 'options.effortHistory' precisa de 'type' e de 'hours' maior que zero.");
            samples.Add(new EffortSample(type, value));
        }
        return [.. samples.OrderBy(sample => sample.Type, StringComparer.OrdinalIgnoreCase).ThenBy(sample => sample.Hours)];
    }

    private static string Text(JsonObject obj, string name, int max)
    {
        if (obj[name] is null) return "";
        if (obj[name] is not JsonValue value || !value.TryGetValue<string>(out var text)) throw new ParamException($"'{name}' precisa ser um texto.");
        text = text.Trim();
        return text.Length <= max ? text : throw new ParamException($"'{name}' passa de {max} caracteres.");
    }

    private static IReadOnlyList<string> Names(JsonObject obj, string name) =>
        [.. Lines(obj, name).Select(entry => entry.Trim()).Where(entry => entry.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal)];

    private static IReadOnlyList<string> Lines(JsonObject obj, string name)
    {
        if (obj[name] is null) return [];
        if (obj[name] is not JsonArray array) throw new ParamException($"'{name}' precisa ser uma lista de textos.");
        if (array.Count > PlanLimits.MaxListEntries) throw new ParamException($"'{name}' passa de {PlanLimits.MaxListEntries} entradas.");
        var list = new List<string>();
        foreach (var node in array)
        {
            if (node is not JsonValue value || !value.TryGetValue<string>(out var text)) throw new ParamException($"'{name}' precisa ser uma lista de textos.");
            if (text.Length > PlanLimits.MaxTextChars) throw new ParamException($"'{name}' tem uma entrada grande demais.");
            list.Add(text);
        }
        return list;
    }
}
