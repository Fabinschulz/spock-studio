using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Workflows;

// As dependências dos arquivos citados, como o mapa as registrava quando a execução rodou. O v1 tem só quem depende direto; o v2 (ai.ack.v4) traz quem
// depende por distância e força, o corte da travessia e os pontos cegos. O retrato guardado de antes continua v1 e os dois são lidos.
internal static partial class WorkflowResult
{
    public const string DependencyGraphSchema = "engineering.impact.graph.v1";
    public const string DependencyGraphSchemaV2 = "engineering.impact.graph.v2";
    public const int MaxGraphFiles = 8;
    public const int MaxGraphNeighbors = 20;
    public const int MaxGraphBlindSpots = 40;
    public const int MaxGraphBlindSpotDetail = 400;
    public const int MaxGraphStaleFiles = 100;
    private const int MaxGraphTotal = 100_000;
    private const int MaxGraphDepth = 6;

    private static readonly string[] GraphStates = ["read", "unmapped", "noExtractor", "notIndexed", "notRead"];
    private static readonly string[] GraphKinds = ["imports", "uses", "tests"];
    private static readonly string[] GraphStrengths = [ImpactStrength.Strong, ImpactStrength.Probable, ImpactStrength.Possible];
    private static readonly string[] GraphPathConfidences = ["resolved", "extracted", "declared", "approved", "inferred", "ambiguous"];

    // Reconstrói o grafo campo a campo: arquivo que o resultado não cita como evidência sai, item de vocabulário desconhecido ou
    // de caminho inseguro sai, e as listas passam pelo teto. Sem nenhum arquivo que sobreviva, não há grafo.
    public static bool TryDependencyGraph(JsonNode? node, IReadOnlyCollection<string> citedPaths, out JsonObject graph)
    {
        graph = new JsonObject();
        if (node is not JsonObject item || item.Text("source") != "index") return false;
        var schema = item.Text("schema");
        var transitive = schema == DependencyGraphSchemaV2;
        if (!transitive && schema != DependencyGraphSchema) return false;
        if (item["indexComplete"] is not JsonValue complete || !complete.TryGetValue<bool>(out var indexComplete)) return false;
        var readAt = item.Text("readAt");
        if (!IsTimestamp(readAt) || item["files"] is not JsonArray declared) return false;

        var cited = citedPaths.ToHashSet(StringComparer.Ordinal);
        var files = new JsonArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in declared)
        {
            if (files.Count == MaxGraphFiles) break;
            if (entry is not JsonObject declaredFile || !TryGraphFile(declaredFile, cited, transitive, out var file)) continue;
            if (seen.Add(file["file"]!.GetValue<string>())) files.Add(file);
        }
        if (files.Count == 0) return false;

        graph["schema"] = schema;
        graph["source"] = "index";
        graph["indexComplete"] = indexComplete;
        graph["readAt"] = readAt;
        if (transitive)
        {
            // Sem profundidade, corte e pontos cegos o grafo v2 não diz até onde olhou: sem eles ninguém lê "nenhum dependente" com o devido cuidado.
            if (!TryTravel(item, graph)) return false;
        }
        graph["files"] = files;
        return true;
    }

    private static bool TryTravel(JsonObject item, JsonObject graph)
    {
        if (item["depth"] is not JsonValue depth || !depth.TryGetValue<int>(out var steps) || steps is < 1 or > MaxGraphDepth) return false;
        JsonNode? revision = null;
        if (item["graphRevision"] is JsonValue declaredRevision)
        {
            if (!declaredRevision.TryGetValue<int>(out var number) || number < 0) return false;
            revision = number;
        }
        if (item["cut"] is not JsonObject cut || !TryGraphCut(cut, out var copyCut)) return false;
        if (item["blindSpots"] is not JsonArray spots || !TryGraphBlindSpots(spots, out var copySpots)) return false;
        if (item["stale"] is not JsonObject stale || !TryGraphStale(stale, out var copyStale)) return false;

        graph["depth"] = steps;
        graph["graphRevision"] = revision;
        graph["cut"] = copyCut;
        graph["blindSpots"] = copySpots;
        graph["stale"] = copyStale;
        return true;
    }

    // O total cortado é recontado aqui: o que a travessia deixou de mostrar vale a soma dos tetos, não o número que o emissor escreveu.
    private static bool TryGraphCut(JsonObject item, out JsonObject cut)
    {
        cut = new JsonObject();
        if (item["byTotal"] is not JsonValue byTotal || !byTotal.TryGetValue<int>(out var total) || total < 0 || item["byDepth"] is not JsonArray declared) return false;
        var steps = new JsonArray();
        var omitted = (long)total;
        foreach (var node in declared)
        {
            if (node is not JsonObject step || step["depth"] is not JsonValue depth || !depth.TryGetValue<int>(out var at) || at is < 1 or > MaxGraphDepth) return false;
            if (step["omitted"] is not JsonValue count || !count.TryGetValue<int>(out var skipped) || skipped < 0) return false;
            steps.Add(new JsonObject { ["depth"] = at, ["omitted"] = skipped });
            omitted += skipped;
        }
        if (steps.Count > MaxGraphDepth) return false;
        cut["byDepth"] = steps;
        cut["byTotal"] = total;
        cut["omitted"] = (int)Math.Min(omitted, MaxGraphTotal);
        return true;
    }

    private static bool TryGraphBlindSpots(JsonArray declared, out JsonArray spots)
    {
        spots = new JsonArray();
        foreach (var node in declared)
        {
            if (spots.Count == MaxGraphBlindSpots) break;
            if (node is not JsonObject spot) continue;
            var kind = spot.Text("kind");
            var detail = spot.Text("detail");
            if (!BlindSpotKind().IsMatch(kind) || detail.Length == 0) continue;
            var where = spot["where"];
            if (where is not null && !(where is JsonValue place && place.TryGetValue<string>(out var path) && SafeProjectPath(path))) continue;
            spots.Add(new JsonObject
            {
                ["kind"] = kind,
                ["detail"] = detail.Length > MaxGraphBlindSpotDetail ? detail[..MaxGraphBlindSpotDetail] : detail,
                ["where"] = where?.GetValue<string>()
            });
        }
        return spots.Count > 0;
    }

    private static bool TryGraphStale(JsonObject item, out JsonObject stale)
    {
        stale = new JsonObject();
        if (item["checked"] is not JsonValue flag || !flag.TryGetValue<bool>(out var verified) || item["files"] is not JsonArray declared) return false;
        var files = new JsonArray();
        foreach (var node in declared)
        {
            if (files.Count == MaxGraphStaleFiles) break;
            if (node is JsonValue value && value.TryGetValue<string>(out var path) && SafeProjectPath(path)) files.Add(path);
        }
        stale["checked"] = verified;
        stale["files"] = files;
        return true;
    }

    [GeneratedRegex("^[a-z][a-z_]*$")]
    private static partial Regex BlindSpotKind();

    private static bool TryGraphFile(JsonObject item, HashSet<string> cited, bool transitive, out JsonObject file)
    {
        file = new JsonObject();
        var path = item.Text("file");
        var state = item.Text("state");
        if (!SafeProjectPath(path) || !cited.Contains(path) || !GraphStates.Contains(state, StringComparer.Ordinal)) return false;
        var indexedAt = item["indexedAt"];
        if (indexedAt is not null && !(indexedAt is JsonValue value && value.TryGetValue<string>(out var at) && IsTimestamp(at))) return false;
        if (item["dependents"] is not JsonObject dependents || item["dependencies"] is not JsonObject dependencies) return false;
        var read = state == "read";
        if (!TryGraphSide(dependents, withCut: true, transitive, read, out var copyDependents)
            || !TryGraphSide(dependencies, withCut: false, transitive: false, read, out var copyDependencies)) return false;

        file["file"] = path;
        file["state"] = state;
        file["indexedAt"] = indexedAt is null ? null : indexedAt.GetValue<string>();
        file["dependents"] = copyDependents;
        file["dependencies"] = copyDependencies;
        return true;
    }

    // Só um arquivo lido tem relações: nos outros estados a lista vazia quer dizer que não se sabe, e nada vem junto.
    private static bool TryGraphSide(JsonObject item, bool withCut, bool transitive, bool read, out JsonObject side)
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
            var copy = new JsonObject { ["file"] = path, ["kind"] = kind };
            if (transitive && !TryGraphNode(neighbor, copy)) continue;
            items.Add(copy);
        }

        side["total"] = read ? Math.Min(Math.Max(total, items.Count), MaxGraphTotal) : 0;
        if (withCut) side["cut"] = read && cut;
        side["items"] = items;
        return true;
    }

    // Quem depende, a que distância, com que força e por onde o caminho passa: nó sem isso não diz o que o v2 promete e sai.
    private static bool TryGraphNode(JsonObject node, JsonObject copy)
    {
        var strength = node.Text("strength");
        var confidence = node.Text("pathConfidence");
        var via = node.Text("via");
        if (node["distance"] is not JsonValue distance || !distance.TryGetValue<int>(out var steps) || steps is < 1 or > MaxGraphDepth) return false;
        if (!GraphStrengths.Contains(strength, StringComparer.Ordinal) || !GraphPathConfidences.Contains(confidence, StringComparer.Ordinal) || !SafeProjectPath(via)) return false;
        copy["distance"] = steps;
        copy["strength"] = strength;
        copy["pathConfidence"] = confidence;
        copy["via"] = via;
        return true;
    }

    private static bool IsTimestamp(string value) =>
        value.Length is >= 20 and <= 40 && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _);

    // Documento virtual do motor ('@...'), unidade de disco e caractere de controle não são arquivo do projeto.
    private static bool SafeProjectPath(string path) =>
        SafeRelative(path) && path[0] != '@' && !(path.Length > 1 && path[1] == ':') && !path.Any(char.IsControl);
}
