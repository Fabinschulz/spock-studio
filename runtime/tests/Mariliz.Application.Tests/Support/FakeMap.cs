using System.Text.Json.Nodes;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Tests.Support;

/// <summary>
/// O mapa e a busca, como o Python os responde, para os testes que não precisam do índice de verdade; cada teste monta só o que a pergunta usa. A
/// travessia <c>reach</c> segue as mesmas regras do motor (menor distância por arquivo, a classe mais firme no mesmo salto, ambígua não atravessada,
/// tetos que cortam o mais fraco, sem as vagas que o motor guarda para testes) sobre as mesmas relações de <see cref="Dependents"/>, para um teste dizer o que a ferramenta faz com ela.
/// </summary>
internal sealed class FakeMap : IKnowledgeSearchRuntime
{
    /// <summary>A frase que o motor devolve no ponto cego <c>approximation</c> (palavra por palavra a de <c>blind_spots.py</c>).</summary>
    public const string Approximation =
        "O mapa liga arquivos por importação, uso do nome (using, namespace, módulo) e convenção de nome de teste, lido do índice: é uma aproximação, não " +
        "análise de chamadas. Não vê chamada por reflexão, injeção configurada fora do código, nome montado em texto nem uso entre projetos ou serviços diferentes.";

    public bool Indexed { get; init; } = true;

    /// <summary>O motor não responde a <c>reach</c> (como um motor de uma versão anterior).</summary>
    public bool ReachMissing { get; init; }

    public Dictionary<string, List<(string Path, int Line, string Heading)>> Definitions { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, (List<(string Path, string Kind)> Items, bool Cut)> Dependents { get; } = new(StringComparer.Ordinal);

    /// <summary>A classe de confiança de uma relação (alvo, quem depende); sem entrada é <c>extracted</c>.</summary>
    public Dictionary<(string Target, string Source), string> Confidence { get; } = [];

    /// <summary>Os candidatos de uma relação ambígua, por (alvo, quem depende).</summary>
    public Dictionary<(string Target, string Source), string[]> Candidates { get; } = [];

    /// <summary>Arquivos que mudaram depois da indexação, como a conferência com o disco os diria.</summary>
    public HashSet<string> StaleFiles { get; } = new(StringComparer.Ordinal);

    public List<JsonObject> Hits { get; } = [];

    /// <summary>O mapa de um salto em volta do foco (<c>around</c>): o que a seção de relações do ContextEngine usa para o que o foco usa. Sem arquivo no foco (<see cref="Members"/> 0), o índice não o tem.</summary>
    public List<(string Path, string Kind, string Direction)> Neighbors { get; } = [];

    public int Members { get; init; } = 1;

    /// <summary>Os arquivos de cada módulo (<c>snapshot</c>), do mais ligado ao menos ligado; sem nenhum módulo, o motor não responde à pergunta.</summary>
    public Dictionary<string, string[]> Modules { get; } = new(StringComparer.Ordinal);

    /// <summary>O que cada arquivo usa (<c>depends</c>).</summary>
    public Dictionary<string, List<(string Path, string Kind)>> Depends { get; } = new(StringComparer.Ordinal);

    /// <summary>Os pedidos de <c>reach</c> recebidos, para o teste conferir o que a ferramenta pediu.</summary>
    public List<JsonObject> Reaches { get; } = [];

    /// <summary>As sementes de cada pedido de <c>reach</c>, na ordem.</summary>
    public List<IReadOnlyList<string>> Seeds { get; } = [];

    public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
    {
        var reply = new JsonObject { ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = Indexed, ["hits"] = new JsonArray() };
        if (request["around"] is not null)
        {
            reply["members"] = Members;
            reply["truncated"] = false;
            reply["indexedAt"] = "2026-12-11T09:00:00+00:00";
            reply["relations"] = new JsonArray(Neighbors.Select(item => (JsonNode)new JsonObject { ["path"] = item.Path, ["kind"] = item.Kind, ["direction"] = item.Direction, ["via"] = 1 }).ToArray());
            return Task.FromResult(reply);
        }
        if (request["graph"] is not JsonObject graph)
        {
            reply["hits"] = new JsonArray(Hits.Select(hit => (JsonNode)hit.DeepClone()).ToArray());
            return Task.FromResult(reply);
        }
        var paths = graph["paths"]?.AsArray().Select(item => item!.GetValue<string>()).ToList() ?? [];
        reply["graph"] = graph["op"]!.GetValue<string>() switch
        {
            "definitions" => new JsonObject
            {
                ["definitions"] = new JsonArray(paths.SelectMany(name => Definitions.GetValueOrDefault(name) ?? []).Select(item => (JsonNode)new JsonObject
                {
                    ["path"] = item.Path, ["line"] = item.Line, ["heading"] = item.Heading, ["indexedAt"] = "2026-12-11T09:00:00+00:00"
                }).ToArray())
            },
            "dependents" => new JsonObject
            {
                ["dependents"] = new JsonObject(paths.Where(Dependents.ContainsKey).Select(path => KeyValuePair.Create(path, (JsonNode?)new JsonObject
                {
                    ["dependents"] = new JsonArray(Dependents[path].Items.Select(item => (JsonNode)new JsonObject { ["path"] = item.Path, ["kind"] = item.Kind }).ToArray()),
                    ["cut"] = Dependents[path].Cut
                })))
            },
            "depends" => new JsonObject
            {
                ["depends"] = new JsonObject(paths.Where(Depends.ContainsKey).Select(path => KeyValuePair.Create(path,
                    (JsonNode?)new JsonArray(Depends[path].Select(item => (JsonNode)new JsonObject { ["path"] = item.Path, ["kind"] = item.Kind, ["hash"] = "h" }).ToArray()))))
            },
            "snapshot" when Modules.Count > 0 => Snapshot(paths.Count > 0 ? paths[0] : ""),
            "reach" when !ReachMissing => new JsonObject { ["reach"] = Reach(paths, graph["reach"]!.AsObject(), graph["root"] is not null) },
            _ => new JsonObject { ["relations"] = new JsonObject(), ["files"] = 0 }
        };
        return Task.FromResult(reply);
    }

    private JsonObject Snapshot(string module)
    {
        var files = Modules.GetValueOrDefault(module) ?? [];
        return new JsonObject
        {
            ["module"] = module, ["members"] = files.Length, ["truncated"] = false,
            ["files"] = new JsonArray(files.Select(path => (JsonNode)new JsonObject { ["path"] = path, ["language"] = "csharp", ["indexedAt"] = "2026-12-11T09:00:00+00:00" }).ToArray()),
            ["links"] = new JsonArray(), ["external"] = new JsonArray()
        };
    }

    private JsonObject Reach(IReadOnlyList<string> seeds, JsonObject options, bool disk)
    {
        Reaches.Add((JsonObject)options.DeepClone());
        Seeds.Add([.. seeds]);
        var depth = options["depth"]!.GetValue<int>();
        var perDepth = options["maxPerDepth"]!.GetValue<int>();
        var total = options["maxTotal"]!.GetValue<int>();
        var floor = options["minConfidence"]!.GetValue<string>();
        var seen = new HashSet<string>(seeds, StringComparer.Ordinal);
        var frontier = seeds.Select(seed => (File: seed, Path: new List<string> { seed }, Hops: new List<(string Target, string Source)>(), Conf: (string?)null)).ToList();
        var affected = new List<JsonObject>();
        var byDepth = new JsonArray();
        var byTotal = 0;
        var cutFiles = new List<string>();
        for (var distance = 1; distance <= depth; distance++)
        {
            var found = new Dictionary<string, (string Kind, List<string> Path, List<(string Target, string Source)> Hops, string Conf)>(StringComparer.Ordinal);
            foreach (var node in frontier)
            {
                if (!Dependents.TryGetValue(node.File, out var entry)) continue;
                if (entry.Cut) cutFiles.Add(node.File);
                foreach (var (source, kind) in entry.Items)
                {
                    var conf = Confidence.GetValueOrDefault((node.File, source), "extracted");
                    if (seen.Contains(source) || (floor.Length > 0 && Rank(conf) < Rank(floor))) continue;
                    var weakest = node.Conf is null || Rank(conf) < Rank(node.Conf) ? conf : node.Conf;
                    if (found.TryGetValue(source, out var current) && Rank(weakest) <= Rank(current.Conf)) continue;
                    found[source] = (kind, [.. node.Path, source], [.. node.Hops, (node.File, source)], weakest);
                }
            }
            var ordered = found.OrderBy(pair => -Rank(pair.Value.Conf)).ThenBy(pair => pair.Key, StringComparer.Ordinal).ToList();
            seen.UnionWith(found.Keys);
            var kept = ordered.Take(perDepth).ToList();
            if (ordered.Count > kept.Count) byDepth.Add(new JsonObject { ["depth"] = distance, ["omitted"] = ordered.Count - kept.Count });
            var trimmed = kept.Take(Math.Max(0, total - affected.Count)).ToList();
            byTotal += kept.Count - trimmed.Count;
            affected.AddRange(trimmed.Select(pair => Affected(pair.Key, distance, pair.Value.Kind, pair.Value.Path, pair.Value.Hops, pair.Value.Conf)));
            if (trimmed.Count < kept.Count) break;
            frontier = [.. trimmed.Where(pair => pair.Value.Conf != "ambiguous").Select(pair => (pair.Key, pair.Value.Path, pair.Value.Hops, (string?)pair.Value.Conf))];
            if (frontier.Count == 0) break;
        }

        var omitted = byDepth.Sum(step => step!["omitted"]!.GetValue<int>()) + byTotal;
        var blind = new JsonArray
        {
            Spot("approximation", Approximation, null),
            Spot("behavior", "O mapa mede alcance estrutural, não comportamento.", null),
            Spot("file_ceiling", "Arquivo acima do teto do índice tem o texto lido só até o teto.", null)
        };
        foreach (var file in cutFiles.Distinct(StringComparer.Ordinal)) blind.Add(Spot("dependents_cut", "O índice mostra só os primeiros 200 dependentes deste arquivo: há mais.", file));
        foreach (var file in StaleFiles.Where(file => disk && affected.Any(item => item["path"]!.AsArray().Any(step => step!.GetValue<string>() == file))))
            blind.Add(Spot("stale_map", "O arquivo mudou depois da indexação: a relação que o mapa tem dele pode estar velha.", file));
        if (!disk) blind.Add(Spot("stale_unchecked", "Sem a pasta do projeto a análise não conferiu o mapa com o disco.", null));
        return new JsonObject
        {
            ["graphRevision"] = 7, ["generatedAt"] = "2026-12-21T09:00:00Z", ["depth"] = depth,
            ["seeds"] = new JsonArray(seeds.Select(seed => (JsonNode)new JsonObject { ["file"] = seed, ["state"] = "read" }).ToArray()),
            ["affected"] = new JsonArray(affected.Select(item => (JsonNode)item).ToArray()),
            ["tests"] = new JsonArray(),
            ["cut"] = new JsonObject { ["byDepth"] = byDepth, ["byTotal"] = byTotal, ["omitted"] = omitted },
            ["blindSpots"] = blind,
            ["stale"] = new JsonObject { ["checked"] = disk, ["files"] = new JsonArray(StaleFiles.Where(_ => disk).Select(file => (JsonNode)file).ToArray()) },
            ["limitations"] = new JsonArray(
                "As sementes são arquivos: símbolo, contrato e diff ainda não são sementes.",
                "Pontos de entrada, capacidades, testes por histórico e sinais de atenção não são calculados nesta versão.",
                "A força (strong, probable, possible) vem da menor classe de confiança do caminho; não é probabilidade.",
                "Os tetos por salto e total cortam primeiro os de menor força, com vagas guardadas para testes; cut diz quantos arquivos a travessia viu e não mostrou.")
        };
    }

    private JsonObject Affected(string file, int distance, string kind, List<string> path, List<(string Target, string Source)> hops, string confidence)
    {
        var last = hops[^1];
        var item = new JsonObject
        {
            ["file"] = file, ["distance"] = distance, ["strength"] = confidence switch { "ambiguous" => "possible", "inferred" => "probable", _ => "strong" },
            ["pathConfidence"] = confidence, ["kind"] = kind, ["path"] = new JsonArray(path.Select(step => (JsonNode)step).ToArray()),
            ["evidence"] = new JsonArray(hops.Select(hop => (JsonNode)new JsonObject { ["file"] = hop.Source, ["startLine"] = EvidenceLine, ["endLine"] = EvidenceLine }).ToArray())
        };
        if (confidence == "ambiguous")
        {
            var candidates = Candidates.GetValueOrDefault(last) ?? [];
            item["candidates"] = new JsonArray(candidates.Select(candidate => (JsonNode)candidate).ToArray());
            item["candidatesTotal"] = candidates.Length;
        }
        return item;
    }

    /// <summary>A linha onde o extrator "viu" cada relação.</summary>
    public int EvidenceLine { get; init; } = 7;

    private static JsonObject Spot(string kind, string detail, string? where) => new() { ["kind"] = kind, ["detail"] = detail, ["where"] = where };

    private static int Rank(string confidence) => confidence switch { "extracted" or "declared" or "resolved" => 3, "inferred" => 2, "ambiguous" => 1, _ => 0 };
}
