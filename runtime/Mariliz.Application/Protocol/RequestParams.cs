using System.Globalization;
using System.Text.Json.Nodes;

namespace Mariliz.Application.Protocol;

internal readonly struct RequestParams(JsonObject? values, ChannelIdentity? channel = null)
{
    public JsonObject? Values => values;

    public ChannelIdentity Channel => channel ?? ChannelIdentity.InProcess;

    // O ator vem do canal que o motor reconheceu, nunca do campo "actor" do pedido (a sessão já recusou o pedido que declara outro).
    public string Actor() => Channel.Actor;

    public string Str(string name) =>
        OptionalStr(name) ?? throw new ParamException($"'{name}' é obrigatório.");

    public string? OptionalStr(string name) =>
        values?[name] is JsonValue v && v.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;

    // ISO 8601; um texto que não é data e hora é recusado, não ignorado.
    public DateTimeOffset? OptionalMoment(string name)
    {
        if (OptionalStr(name) is not { } text) return null;
        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
            ? at
            : throw new ParamException($"'{name}' precisa ser uma data e hora.");
    }

    public bool Flag(string name)
    {
        if (values?[name] is null) return false;
        return values[name] is JsonValue v && v.TryGetValue<bool>(out var flag)
            ? flag
            : throw new ParamException($"'{name}' precisa ser verdadeiro ou falso.");
    }

    public bool Has(string name) => values?[name] is not null;

    public T? OptionalEnum<T>(string name) where T : struct, Enum
    {
        if (values?[name] is null) return null;
        var names = Enum.GetNames<T>().Select(item => char.ToLowerInvariant(item[0]) + item[1..]).ToList();
        return values[name] is JsonValue v && v.TryGetValue<string>(out var text) && names.Contains(text, StringComparer.Ordinal)
            ? Enum.Parse<T>(text, ignoreCase: true)
            : throw new ParamException($"'{name}' precisa ser um destes: {string.Join(", ", names)}.");
    }

    public bool? OptionalFlag(string name) => Has(name) ? Flag(name) : null;

    public IReadOnlyDictionary<string, string> StringMap(string name)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, node) in ObjectOrEmpty(name))
        {
            if (node is not JsonValue value || !value.TryGetValue<string>(out var text))
                throw new ParamException($"'{name}' só aceita textos.");
            map[key] = text;
        }
        return map;
    }

    public int? OptionalInt(string name)
    {
        if (values?[name] is null) return null;
        return values[name] is JsonValue v && v.TryGetValue<int>(out var number) && number >= -1
            ? number
            : throw new ParamException($"'{name}' precisa ser um inteiro a partir de -1.");
    }

    // Qualquer item que não seja texto invalida o pedido.
    public IReadOnlyList<string> StringList(string name)
    {
        if (values?[name] is null) return [];
        if (values[name] is not JsonArray items) throw new ParamException($"'{name}' precisa ser uma lista de textos.");
        var list = new List<string>();
        foreach (var item in items)
        {
            if (item is not JsonValue value || !value.TryGetValue<string>(out var text) || string.IsNullOrWhiteSpace(text))
                throw new ParamException($"'{name}' precisa ser uma lista de textos.");
            list.Add(text);
        }
        return list;
    }

    public JsonObject? Object(string name) => values?[name] as JsonObject;

    public JsonObject ObjectOrEmpty(string name)
    {
        if (values?[name] is null) return new JsonObject();
        return values[name] as JsonObject ?? throw new ParamException($"'{name}' precisa ser um objeto.");
    }

    public List<string> StrList(string name)
    {
        if (values?[name] is null) return [];
        if (values[name] is not JsonArray array) throw new ParamException($"'{name}' precisa ser uma lista.");

        return array
            .Select(n => n is JsonValue v && v.TryGetValue<string>(out var text) ? text : throw new ParamException($"'{name}' só aceita textos."))
            .ToList();
    }
}
