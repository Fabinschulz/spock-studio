using System.Text.Json.Nodes;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Tests.Support;

// O motor falso do attention: responde com as entradas que o teste montou, no formato do contrato (documento 6, seção 5.1), e deixa o resto das perguntas para o
// motor de dentro (o FakeMap do impacto), se houver. Aplica o recorte do pedido (arquivos, módulo, sinal e top) como o motor, para o cliente ler o que o motor diria.
internal sealed class FakeAttentionEngine(IKnowledgeSearchRuntime? inner = null) : IKnowledgeSearchRuntime
{
    public int? Revision { get; set; } = 12;
    public bool Indexed { get; set; } = true;
    public List<JsonObject> Entries { get; } = [];
    public List<JsonObject> Requests { get; } = [];

    /// <summary>Muda a resposta antes de sair (um campo a menos, uma classe fora do vocabulário).</summary>
    public Action<JsonObject>? Tamper { get; set; }

    public int Asks => Requests.Count;

    public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
    {
        var graph = request["graph"] as JsonObject;
        if (graph?["op"]?.GetValue<string>() != "attention")
            return inner?.SearchKnowledgeAsync(request, ct) ?? Task.FromResult(new JsonObject { ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = Indexed, ["hits"] = new JsonArray() });
        Requests.Add((JsonObject)request.DeepClone());
        var answer = Answer(graph);
        Tamper?.Invoke(answer);
        return Task.FromResult(new JsonObject { ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = Indexed, ["graph"] = new JsonObject { ["attention"] = answer } });
    }

    private JsonObject Answer(JsonObject graph)
    {
        var options = graph["attention"] as JsonObject;
        var top = options?["top"]?.GetValue<int>() ?? 30;
        var module = options?["module"]?.GetValue<string>() ?? "";
        var signal = options?["signal"]?.GetValue<string>() ?? "";
        var paths = graph["paths"]?.AsArray().Select(item => item!.GetValue<string>()).ToList() ?? [];
        IEnumerable<JsonObject> selected = paths.Count > 0
            ? Entries.Where(entry => paths.Contains(entry["file"]!.GetValue<string>()))
            : Entries.Where(entry => (module.Length == 0 || entry["module"]!.GetValue<string>() == module) && entry["signals"]!.AsArray().Count > 0);
        if (signal.Length > 0) selected = selected.Where(entry => entry["signals"]!.AsArray().Any(item => item!["name"]!.GetValue<string>() == signal));
        var chosen = selected.ToList();
        var listed = chosen.Take(top).ToList();
        return new JsonObject
        {
            ["graphRevision"] = Revision,
            ["generatedAt"] = "2026-12-21T18:23:23Z",
            ["scope"] = paths.Count > 0
                ? new JsonObject { ["kind"] = "files", ["module"] = null, ["files"] = new JsonArray(paths.Select(path => (JsonNode)path).ToArray()) }
                : new JsonObject { ["kind"] = module.Length > 0 ? "module" : "project", ["module"] = module.Length > 0 ? module : null, ["files"] = new JsonArray() },
            ["signal"] = signal.Length > 0 ? signal : null,
            ["attention"] = new JsonArray(listed.Select(entry => (JsonNode)entry.DeepClone()).ToArray()),
            ["cut"] = new JsonObject { ["total"] = chosen.Count, ["omitted"] = chosen.Count - listed.Count, ["filesNotLoaded"] = 0 },
            ["hubs"] = new JsonObject { ["threshold"] = 100, ["total"] = 0, ["omitted"] = 0, ["listed"] = new JsonArray() },
            ["cycles"] = new JsonObject { ["files"] = AttentionSamples.NoCycles(), ["modules"] = AttentionSamples.NoCycles() },
            ["measured"] = new JsonObject
            {
                ["files"] = Entries.Count, ["relations"] = 4,
                ["pagerank"] = new JsonObject { ["iterations"] = 19, ["converged"] = true }, ["betweenness"] = new JsonObject { ["pivots"] = Entries.Count },
                ["history"] = null
            },
            ["rules"] = AttentionSamples.Rules(),
            ["blindSpots"] = AttentionSamples.BlindSpots(),
            ["limitations"] = new JsonArray("A atenção ordena o que olhar primeiro; não prevê defeito nem diz que o arquivo está errado.")
        };
    }
}

internal static class AttentionSamples
{
    public const string BandRule = "3 ou mais sinais, com ao menos um de ciclo, violação, mudança recente ou mudança conjunta; ou violação somada a qualquer outro sinal.";

    private static readonly Dictionary<string, string> SignalRules = new(StringComparer.Ordinal)
    {
        ["centrality"] = "10 ou mais dependentes diretos; ou estar entre os 2% primeiros do projeto em PageRank ou betweenness.",
        ["cycle"] = "O arquivo está num grupo de arquivos que se alcançam uns aos outros por dependência estrutural.",
        ["churn"] = "5 ou mais commits tocaram o arquivo nos 90 dias até o commit mais novo do índice.",
        ["cochange"] = "O arquivo mudou junto de outro em ao menos 3 commits, sem dependência direta entre os dois.",
        ["violation"] = "Uma análise de arquitetura registrada no índice aponta o arquivo com uma relação violates.",
        ["untested"] = "O arquivo tem dependentes e nenhum arquivo de teste aponta para ele por relação tests.",
        ["size"] = "O arquivo passa do tamanho que o motor mede como grande (informativo).",
        ["complexity"] = "O arquivo passa da complexidade que o motor mede como alta (informativo)."
    };

    public static JsonObject Signal(string name, string value) => new() { ["name"] = name, ["value"] = value, ["rule"] = SignalRules[name] };

    /// <summary>Um arquivo da lista de atenção. A faixa vem dos sinais, na regra do motor (informativos não contam).</summary>
    public static JsonObject Entry(string file, string module, string band, params (string Name, string Value)[] signals) => new()
    {
        ["file"] = file, ["module"] = module, ["band"] = band,
        ["signals"] = new JsonArray(signals.Select(signal => (JsonNode)Signal(signal.Name, signal.Value)).ToArray()),
        ["ruleText"] = $"{band}: {BandRule} Neste arquivo: {(signals.Length == 0 ? "nenhum" : string.Join(", ", signals.Select(signal => signal.Name)))}."
    };

    public static JsonObject NoCycles() => new() { ["total"] = 0, ["omitted"] = 0, ["components"] = new JsonArray() };

    public static JsonObject Rules() => new()
    {
        ["bands"] = new JsonArray(
            new JsonObject { ["band"] = "alta atenção", ["rule"] = BandRule },
            new JsonObject { ["band"] = "média", ["rule"] = "2 sinais; ou 1 sinal de ciclo, violação ou mudança recente." },
            new JsonObject { ["band"] = "baixa", ["rule"] = "nenhum sinal, ou 1 só de centralidade, sem teste direto ou mudança conjunta." }),
        ["signals"] = new JsonArray(SignalRules.Select(rule => (JsonNode)new JsonObject { ["name"] = rule.Key, ["rule"] = rule.Value }).ToArray()),
        ["informative"] = new JsonObject
        {
            ["signals"] = new JsonArray("complexity", "size"),
            ["rule"] = "Os sinais complexity e size são informativos: aparecem no arquivo e na ordem dentro da faixa, mas não contam para a faixa."
        }
    };

    public static JsonArray BlindSpots() => new(
        new JsonObject { ["kind"] = "quality_approximate", ["detail"] = "Tamanho e complexidade são contagem por texto, sem árvore.", ["where"] = null },
        new JsonObject { ["kind"] = "quality_dependencies", ["detail"] = "Dependência desatualizada ou vulnerável não é sinal desta versão: a consulta de atenção não acessa a rede.", ["where"] = null },
        new JsonObject { ["kind"] = "tests_convention", ["detail"] = "Sem teste direto vem da relação tests, que só existe onde o extrator liga o teste ao arquivo pela convenção de nome.", ["where"] = null },
        new JsonObject { ["kind"] = "violations_source", ["detail"] = "Violação de arquitetura só aparece para o que a última análise de arquitetura indexada apontou.", ["where"] = null });
}
