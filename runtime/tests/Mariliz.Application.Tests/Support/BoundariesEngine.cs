using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Tests.Support;

// O motor falso do boundaries: responde com o grafo de módulos ou com o de pastas, na revisão que o teste mandar, e conta as perguntas.
internal sealed class FakeBoundariesEngine : IKnowledgeSearchRuntime
{
    public int? Revision { get; set; } = 7;
    public bool Indexed { get; set; } = true;
    public Exception? Fails { get; set; }
    public JsonObject Modules { get; set; } = BoundarySamples.Graph("modules");

    // A resposta de cada pasta pedida em "under" (src/features), pela raiz do pacote.
    public Dictionary<string, JsonObject> Folders { get; } = new(StringComparer.Ordinal);
    public List<JsonObject> Requests { get; } = [];

    public int ModuleAsks => Requests.Count(request => !Graph(request).TryGetPropertyValue("boundaries", out var options) || options is not JsonObject { } found || !found.ContainsKey("under"));
    public int FolderAsks => Requests.Count - ModuleAsks;

    private static JsonObject Graph(JsonObject request) => (JsonObject)request["graph"]!;

    public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
    {
        if (Fails is not null) throw Fails;
        Requests.Add((JsonObject)request.DeepClone());
        JsonObject answer;
        if (Graph(request)["boundaries"] is JsonObject { } options && options["under"] is JsonNode under)
            answer = Folders.TryGetValue(under.GetValue<string>(), out var folders) ? folders : BoundarySamples.Graph("folders");
        else
            answer = Modules;
        answer = (JsonObject)answer.DeepClone();
        answer["graphRevision"] = Revision;
        return Task.FromResult(new JsonObject { ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = Indexed, ["graph"] = new JsonObject { ["boundaries"] = answer } });
    }
}

internal static class BoundarySamples
{
    public static JsonObject Graph(string mode, JsonArray? units = null, JsonArray? links = null, JsonArray? cycles = null) => new()
    {
        ["graphRevision"] = 7,
        ["mode"] = mode,
        ["units"] = units ?? [],
        ["links"] = links ?? [],
        ["cycles"] = new JsonObject { ["total"] = cycles?.Count ?? 0, ["omitted"] = 0, ["components"] = cycles ?? [] },
        ["cut"] = new JsonObject { ["units"] = 0, ["links"] = 0, ["filesNotLoaded"] = 0 },
        ["blindSpots"] = new JsonArray(new JsonObject { ["kind"] = "approximation", ["detail"] = "As relações entre arquivos são lidas do texto, sem o compilador.", ["where"] = null }),
        ["limitations"] = new JsonArray("O grafo mostra o que o extrator leu; não é uma prova de que a dependência não existe.")
    };

    public static JsonObject Unit(string id, string? manifest = null, int files = 3) =>
        new() { ["id"] = id, ["files"] = files, ["testFiles"] = 0, ["manifest"] = manifest };

    public static JsonObject Edge(string source, string target, string confidence, int? line = 3, string kind = "imports", params string[] candidates)
    {
        var edge = new JsonObject
        {
            ["source"] = source, ["target"] = target, ["kind"] = kind, ["confidence"] = confidence,
            ["evidence"] = line is null ? null : new JsonObject { ["startLine"] = line, ["endLine"] = line }
        };
        if (candidates.Length > 0)
        {
            edge["candidates"] = new JsonArray(candidates.Select(candidate => (JsonNode)candidate).ToArray());
            edge["candidatesTotal"] = candidates.Length;
        }
        return edge;
    }

    public static JsonObject Link(string source, string target, int omitted = 0, params JsonObject[] edges)
    {
        var byConfidence = new JsonObject();
        foreach (var group in edges.GroupBy(edge => edge["confidence"]!.GetValue<string>())) byConfidence[group.Key] = group.Count();
        return new JsonObject
        {
            ["source"] = source, ["target"] = target, ["total"] = edges.Length + omitted, ["byConfidence"] = byConfidence,
            ["edges"] = new JsonArray(edges.Select(edge => (JsonNode)edge.DeepClone()).ToArray()), ["omitted"] = omitted
        };
    }

    public static JsonObject Cycle(params string[] nodes) => new()
    {
        ["size"] = nodes.Length, ["nodes"] = new JsonArray(nodes.Select(node => (JsonNode)node).ToArray()), ["nodesOmitted"] = 0,
        ["example"] = new JsonArray(nodes.Select(node => (JsonNode)node).ToArray())
    };

    public static JsonArray Items(params JsonObject[] items) => new(items.Select(item => (JsonNode)item).ToArray());
}

// O disco do relatório em memória: conta leituras e gravações e falha quando o teste manda.
internal sealed class MemoryArchitectureReportStore : IArchitectureReportStore
{
    public Dictionary<int, StoredArchitectureReport> Saved { get; } = [];
    public int Reads { get; private set; }
    public int Writes { get; private set; }
    public Exception? FailWrite { get; set; }
    public Exception? FailRead { get; set; }

    public StoredArchitectureReport? Read(string projectId, int graphRevision)
    {
        Reads++;
        if (FailRead is not null) throw FailRead;
        return Saved.GetValueOrDefault(graphRevision);
    }

    public void Write(string projectId, StoredArchitectureReport stored)
    {
        if (FailWrite is not null) throw FailWrite;
        Writes++;
        Saved[stored.GraphRevision] = stored;
    }
}
