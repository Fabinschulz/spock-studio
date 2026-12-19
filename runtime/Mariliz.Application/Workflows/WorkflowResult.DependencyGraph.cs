using System.Globalization;
using System.Text.Json.Nodes;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Workflows;

// As dependências dos arquivos citados, como o mapa as registrava quando a execução rodou.
internal static partial class WorkflowResult
{
    public const string DependencyGraphSchema = "engineering.impact.graph.v1";
    public const int MaxGraphFiles = 8;
    public const int MaxGraphNeighbors = 20;
    private const int MaxGraphTotal = 100_000;

    private static readonly string[] GraphStates = ["read", "unmapped", "noExtractor", "notIndexed", "notRead"];
    private static readonly string[] GraphKinds = ["imports", "uses", "tests"];

    // Reconstrói o grafo campo a campo: arquivo que o resultado não cita como evidência sai, item de vocabulário desconhecido ou
    // de caminho inseguro sai, e as listas passam pelo teto. Sem nenhum arquivo que sobreviva, não há grafo.
    public static bool TryDependencyGraph(JsonNode? node, IReadOnlyCollection<string> citedPaths, out JsonObject graph)
    {
        graph = new JsonObject();
        if (node is not JsonObject item || item.Text("schema") != DependencyGraphSchema || item.Text("source") != "index") return false;
        if (item["indexComplete"] is not JsonValue complete || !complete.TryGetValue<bool>(out var indexComplete)) return false;
        var readAt = item.Text("readAt");
        if (!IsTimestamp(readAt) || item["files"] is not JsonArray declared) return false;

        var cited = citedPaths.ToHashSet(StringComparer.Ordinal);
        var files = new JsonArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in declared)
        {
            if (files.Count == MaxGraphFiles) break;
            if (entry is not JsonObject declaredFile || !TryGraphFile(declaredFile, cited, out var file)) continue;
            if (seen.Add(file["file"]!.GetValue<string>())) files.Add(file);
        }
        if (files.Count == 0) return false;

        graph["schema"] = DependencyGraphSchema;
        graph["source"] = "index";
        graph["indexComplete"] = indexComplete;
        graph["readAt"] = readAt;
        graph["files"] = files;
        return true;
    }

    private static bool TryGraphFile(JsonObject item, HashSet<string> cited, out JsonObject file)
    {
        file = new JsonObject();
        var path = item.Text("file");
        var state = item.Text("state");
        if (!SafeProjectPath(path) || !cited.Contains(path) || !GraphStates.Contains(state, StringComparer.Ordinal)) return false;
        var indexedAt = item["indexedAt"];
        if (indexedAt is not null && !(indexedAt is JsonValue value && value.TryGetValue<string>(out var at) && IsTimestamp(at))) return false;
        if (item["dependents"] is not JsonObject dependents || item["dependencies"] is not JsonObject dependencies) return false;
        var read = state == "read";
        if (!TryGraphSide(dependents, withCut: true, read, out var copyDependents)
            || !TryGraphSide(dependencies, withCut: false, read, out var copyDependencies)) return false;

        file["file"] = path;
        file["state"] = state;
        file["indexedAt"] = indexedAt is null ? null : indexedAt.GetValue<string>();
        file["dependents"] = copyDependents;
        file["dependencies"] = copyDependencies;
        return true;
    }

    // Só um arquivo lido tem relações: nos outros estados a lista vazia quer dizer que não se sabe, e nada vem junto.
    private static bool TryGraphSide(JsonObject item, bool withCut, bool read, out JsonObject side)
    {
        side = new JsonObject();
        var cut = false;
        if (withCut && !(item["cut"] is JsonValue flag && flag.TryGetValue(out cut))) return false;
        if (item["total"] is not JsonValue count || !count.TryGetValue<int>(out var total) || total < 0 || item["items"] is not JsonArray declared) return false;

        var items = new JsonArray();
        foreach (var node in declared)
        {
            if (!read || items.Count == MaxGraphNeighbors) break;
            if (node is not JsonObject neighbor) continue;
            var path = neighbor.Text("file");
            var kind = neighbor.Text("kind");
            if (!SafeProjectPath(path) || !GraphKinds.Contains(kind, StringComparer.Ordinal)) continue;
            items.Add(new JsonObject { ["file"] = path, ["kind"] = kind });
        }

        side["total"] = read ? Math.Min(Math.Max(total, items.Count), MaxGraphTotal) : 0;
        if (withCut) side["cut"] = read && cut;
        side["items"] = items;
        return true;
    }

    private static bool IsTimestamp(string value) =>
        value.Length is >= 20 and <= 40 && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _);

    // Documento virtual do motor ('@...'), unidade de disco e caractere de controle não são arquivo do projeto.
    private static bool SafeProjectPath(string path) =>
        SafeRelative(path) && path[0] != '@' && !(path.Length > 1 && path[1] == ':') && !path.Any(char.IsControl);
}
