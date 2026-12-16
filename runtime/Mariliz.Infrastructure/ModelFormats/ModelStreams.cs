using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;

namespace Mariliz.Infrastructure.ModelFormats;

/// <summary>
/// Junta os pedaços de uma resposta em SSE de volta na forma da resposta inteira do provedor, para o mesmo <c>Read</c> do formato
/// ler as duas: o que vale como resposta (texto, chamadas, uso) é decidido num lugar só.
/// </summary>
internal interface IModelStream
{
    /// <summary>Liga o envio aos poucos no corpo do pedido.</summary>
    void Prepare(JsonObject body);

    /// <summary>Um evento de dados; devolve o texto novo que ele trouxe (vazio se nenhum).</summary>
    string Push(JsonObject data);

    JsonObject Document();
}

internal sealed class OpenAiStream : IModelStream
{
    private readonly StringBuilder _text = new();
    private readonly SortedDictionary<int, (string Id, string Name, StringBuilder Arguments)> _calls = [];
    private string _model = "";
    private JsonObject? _usage;

    // Sem include_usage o provedor não manda o uso no fim, e o teto de tokens da finalidade ficaria cego.
    public void Prepare(JsonObject body)
    {
        body["stream"] = true;
        body["stream_options"] = new JsonObject { ["include_usage"] = true };
    }

    public string Push(JsonObject data)
    {
        if (data["error"] is not null) throw new EngineException("MODEL_INVALID_RESPONSE", "O modelo respondeu fora do contrato.");
        if (data["model"] is JsonValue model) _model = model.GetValue<string>();
        if (data["usage"] is JsonObject usage) _usage = (JsonObject)usage.DeepClone();
        if (data["choices"] is not JsonArray { Count: > 0 } choices || choices[0]?["delta"] is not JsonObject delta) return "";

        foreach (var fragment in (delta["tool_calls"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var index = fragment["index"]?.GetValue<int>() ?? 0;
            var current = _calls.TryGetValue(index, out var known) ? known : ("", "", new StringBuilder());
            var function = fragment["function"];
            current = (fragment["id"]?.GetValue<string>() ?? current.Item1,
                function?["name"]?.GetValue<string>() ?? current.Item2,
                current.Item3.Append(function?["arguments"]?.GetValue<string>() ?? ""));
            _calls[index] = current;
        }

        var piece = delta["content"]?.GetValue<string>() ?? "";
        _text.Append(piece);
        return piece;
    }

    public JsonObject Document()
    {
        var message = new JsonObject { ["content"] = _text.ToString() };
        if (_calls.Count > 0)
            message["tool_calls"] = new JsonArray([.. _calls.Values.Select(call => (JsonNode)new JsonObject
            {
                ["id"] = call.Id,
                ["type"] = "function",
                ["function"] = new JsonObject { ["name"] = call.Name, ["arguments"] = call.Arguments.ToString() }
            })]);
        var document = new JsonObject { ["model"] = _model, ["choices"] = new JsonArray(new JsonObject { ["message"] = message }) };
        if (_usage is not null) document["usage"] = _usage;
        return document;
    }
}

internal sealed class AnthropicStream : IModelStream
{
    private readonly SortedDictionary<int, JsonObject> _blocks = [];
    private readonly Dictionary<int, StringBuilder> _inputs = [];
    private JsonObject _usage = [];
    private string _model = "";

    public void Prepare(JsonObject body) => body["stream"] = true;

    public string Push(JsonObject data)
    {
        switch (data["type"]?.GetValue<string>())
        {
            case "message_start":
                _model = data["message"]?["model"]?.GetValue<string>() ?? "";
                if (data["message"]?["usage"] is JsonObject usage) _usage = (JsonObject)usage.DeepClone();
                return "";
            case "content_block_start" when data["content_block"] is JsonObject block:
                _blocks[Index(data)] = (JsonObject)block.DeepClone();
                if (block["type"]?.GetValue<string>() == "tool_use") _inputs[Index(data)] = new StringBuilder();
                return "";
            case "content_block_delta":
                return Delta(Index(data), data["delta"] as JsonObject);
            case "content_block_stop" when _inputs.TryGetValue(Index(data), out var input) && _blocks.TryGetValue(Index(data), out var tool):
                // O argumento chega em pedaços de JSON; só no fim do bloco ele é um objeto.
                tool["input"] = input.Length == 0 ? new JsonObject() : JsonNode.Parse(input.ToString()) as JsonObject
                    ?? throw new FormatException("Argumentos de ferramenta fora de um objeto JSON.");
                return "";
            case "message_delta" when data["usage"] is JsonObject final:
                foreach (var (name, value) in final) _usage[name] = value?.DeepClone();
                return "";
            case "error":
                // Sobrecarga no meio da resposta é do provedor, como o 529 antes dela.
                throw data["error"]?["type"]?.GetValue<string>() == "overloaded_error"
                    ? new EngineException("MODEL_OVERLOADED", "O provedor está indisponível ou sobrecarregado agora.")
                    : new EngineException("MODEL_INVALID_RESPONSE", "O modelo respondeu fora do contrato.");
            default:
                return "";
        }
    }

    private string Delta(int index, JsonObject? delta)
    {
        if (delta is null || !_blocks.TryGetValue(index, out var block)) return "";
        switch (delta["type"]?.GetValue<string>())
        {
            case "text_delta":
                var piece = delta["text"]?.GetValue<string>() ?? "";
                block["text"] = (block["text"]?.GetValue<string>() ?? "") + piece;
                return piece;
            case "input_json_delta" when _inputs.TryGetValue(index, out var input):
                input.Append(delta["partial_json"]?.GetValue<string>() ?? "");
                return "";
            default:
                return "";
        }
    }

    private static int Index(JsonObject data) => data["index"]?.GetValue<int>() ?? 0;

    public JsonObject Document() => new()
    {
        ["model"] = _model,
        ["content"] = new JsonArray([.. _blocks.Values.Select(block => (JsonNode)block.DeepClone())]),
        ["usage"] = _usage.DeepClone()
    };
}

// Cada pedaço do Gemini é uma resposta completa com as partes novas; o uso e a versão do último valem para a resposta toda.
internal sealed class GoogleStream : IModelStream
{
    private readonly StringBuilder _text = new();
    private readonly List<JsonObject> _calls = [];
    private JsonObject? _usage;
    private string _version = "";
    private bool _answered;

    public void Prepare(JsonObject body)
    {
    }

    public string Push(JsonObject data)
    {
        if (data["error"] is not null) throw new EngineException("MODEL_INVALID_RESPONSE", "O modelo respondeu fora do contrato.");
        if (data["usageMetadata"] is JsonObject usage) _usage = (JsonObject)usage.DeepClone();
        if (data["modelVersion"] is JsonValue version) _version = version.GetValue<string>();
        if (data["candidates"] is not JsonArray { Count: > 0 } candidates) return "";
        _answered = true;

        var piece = new StringBuilder();
        foreach (var part in (candidates[0]?["content"]?["parts"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (part["functionCall"] is JsonObject call) _calls.Add(new JsonObject { ["functionCall"] = call.DeepClone() });
            else piece.Append(part["text"]?.GetValue<string>() ?? "");
        }
        _text.Append(piece);
        return piece.ToString();
    }

    // Sem nenhum candidato, o documento sai sem candidatos e o Read recusa, como na resposta inteira barrada.
    public JsonObject Document()
    {
        var document = new JsonObject { ["modelVersion"] = _version };
        if (_usage is not null) document["usageMetadata"] = _usage;
        if (!_answered) return document;
        var parts = new JsonArray { new JsonObject { ["text"] = _text.ToString() } };
        foreach (var call in _calls) parts.Add(call.DeepClone());
        document["candidates"] = new JsonArray(new JsonObject { ["content"] = new JsonObject { ["parts"] = parts } });
        return document;
    }
}
