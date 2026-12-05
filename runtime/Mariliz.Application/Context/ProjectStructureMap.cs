using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Context;

public static class MapKinds
{
    public const string Imports = "imports";
    public const string Uses = "uses";
    public const string Tests = "tests";
}

/// <param name="Direction"><c>out</c>: de quem o arquivo depende. <c>in</c>: quem depende dele.</param>
/// <param name="Kind"><c>imports</c>, <c>uses</c> ou <c>tests</c> (um teste que depende de um arquivo de produção).</param>
public sealed record MapNeighbor(string Path, string Kind, string Direction);

/// <param name="Hash">O que o índice guarda da dependência: diferente do arquivo de hoje, ela mudou depois da indexação.</param>
public sealed record MapDependency(string Path, string Kind, string Hash);

public sealed record MapLanguage(string Language, int Files);

/// <param name="DependentsCut">Arquivos com dependentes demais: o índice mostra só os primeiros (<see cref="ProjectStructureMap.MaxDependents"/>).</param>
/// <param name="Links">As arestas dos documentos do motor, por tipo: <c>changes</c> (pull request), <c>violates</c> (análise), <c>anchors</c> (execução ou revisão) e <c>includes</c> (versão).</param>
public sealed record MapSummary(
    int Files, int Imports, int Uses, int Tests, IReadOnlyList<MapLanguage> Unmapped, int DependentsCut, int Commits, int Touches,
    IReadOnlyDictionary<string, int> Links, int Runs, int Reviews, int Releases);

/// <summary>
/// O mapa estrutural do índice (quem importa, usa ou testa quem), consultado pelo motor. Só lê o que o índice já tem: não sincroniza nem
/// reindexa. O mapa é opcional: sem índice, sem runtime ou com ele fora do ar, a resposta é nula e quem pergunta segue sem ele.
/// </summary>
public sealed class ProjectStructureMap(IKnowledgeSearchRuntime runtime, string indexRoot)
{
    // O mesmo corte do índice (knowledge.graph.MAX_INCOMING): um arquivo usado pelo projeto inteiro mostra só os primeiros.
    public const int MaxDependents = 200;
    private const string SearchSchema = "ai.knowledge.search.v1";
    private const string SearchAck = "ai.knowledge.search.ack.v1";
    private const int MaxPaths = 100;

    public static readonly IReadOnlyList<string> LinkKinds = ["changes", "violates", "anchors", "includes"];

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<MapNeighbor>>?> NeighborsAsync(string projectId, IEnumerable<string> paths, CancellationToken ct)
    {
        if (await AskAsync(projectId, "neighbors", paths, ct) is not { } graph || graph["neighbors"] is not JsonObject byPath) return null;
        var found = new Dictionary<string, IReadOnlyList<MapNeighbor>>(StringComparer.Ordinal);
        foreach (var (path, node) in byPath)
            if (node is JsonArray items)
                found[path] = [.. items.OfType<JsonObject>().Select(item => new MapNeighbor(item.Text("path"), item.Text("kind"), item.Text("direction"))).Where(item => item.Path.Length > 0)];
        return found;
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<MapDependency>>?> DependsAsync(string projectId, IEnumerable<string> paths, CancellationToken ct)
    {
        if (await AskAsync(projectId, "depends", paths, ct) is not { } graph || graph["depends"] is not JsonObject byPath) return null;
        var found = new Dictionary<string, IReadOnlyList<MapDependency>>(StringComparer.Ordinal);
        foreach (var (path, node) in byPath)
            if (node is JsonArray items)
                found[path] = [.. items.OfType<JsonObject>().Select(item => new MapDependency(item.Text("path"), item.Text("kind"), item.Text("hash"))).Where(item => item.Path.Length > 0 && item.Hash.Length > 0)];
        return found;
    }

    public async Task<MapSummary?> SummaryAsync(string projectId, CancellationToken ct)
    {
        if (await AskAsync(projectId, "summary", [], ct) is not { } graph || graph["relations"] is not JsonObject relations) return null;
        var unmapped = graph["unmapped"] is JsonArray items
            ? [.. items.OfType<JsonObject>().Select(item => new MapLanguage(item.Text("language"), Count(item, "files"))).Where(item => item.Language.Length > 0)]
            : new List<MapLanguage>();
        var links = graph["links"] as JsonObject ?? new JsonObject();
        return new MapSummary(Count(graph, "files"), Count(relations, MapKinds.Imports), Count(relations, MapKinds.Uses), Count(relations, MapKinds.Tests),
            unmapped, Count(graph, "dependentsCut"), Count(graph, "commits"), Count(graph, "touches"),
            LinkKinds.ToDictionary(kind => kind, kind => Count(links, kind), StringComparer.Ordinal),
            Count(graph, "runs"), Count(graph, "reviews"), Count(graph, "releases"));
    }

    private async Task<JsonObject?> AskAsync(string projectId, string op, IEnumerable<string> paths, CancellationToken ct)
    {
        var wanted = paths.Distinct(StringComparer.Ordinal).Take(MaxPaths).ToList();
        if (op != "summary" && wanted.Count == 0) return null;
        var graph = new JsonObject { ["op"] = op };
        if (wanted.Count > 0) graph["paths"] = new JsonArray([.. wanted.Select(path => (JsonNode)JsonValue.Create(path)!)]);
        try
        {
            var reply = await runtime.SearchKnowledgeAsync(new JsonObject
            {
                ["schema"] = SearchSchema, ["projectId"] = projectId, ["query"] = "mapa", ["knowledgeRoot"] = indexRoot, ["limit"] = 1, ["graph"] = graph
            }, ct);
            // Quem perguntou não confia numa resposta que não é a do contrato, nem num índice que ainda não existe.
            return reply.Text("schema") == SearchAck && reply["indexed"]?.GetValue<bool>() is true && reply["graph"] is JsonObject answer ? answer : null;
        }
        catch (Exception ex) when (ex is EngineException or HttpRequestException or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    private static int Count(JsonObject node, string name) =>
        node[name] is JsonValue value && value.TryGetValue<int>(out var number) && number >= 0 ? number : 0;
}
