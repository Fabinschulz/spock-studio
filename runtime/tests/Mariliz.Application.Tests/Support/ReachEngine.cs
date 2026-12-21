using System.Text.Json.Nodes;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Tests.Support;

// O motor de mapa, sem o Python: guarda os pedidos e devolve o que o teste mandar, no envelope que o contrato usa (graph.reach).
internal sealed class FakeReachEngine(JsonObject? reach = null) : IKnowledgeSearchRuntime
{
    public List<JsonObject> Requests { get; } = [];
    public bool Indexed { get; init; } = true;
    public string AckSchema { get; init; } = "ai.knowledge.search.ack.v1";
    public Exception? Fails { get; init; }

    // O objeto graph inteiro, no lugar do envelope com "reach": para a resposta que não é a do contrato.
    public JsonObject? RawGraph { get; init; }

    public JsonObject Graph => (JsonObject)Requests.Single()["graph"]!;

    public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
    {
        if (Fails is not null) throw Fails;
        Requests.Add((JsonObject)request.DeepClone());
        var answer = (JsonObject?)RawGraph?.DeepClone() ?? new JsonObject { ["reach"] = (reach ?? ReachSamples.Answer()).DeepClone() };
        return Task.FromResult(new JsonObject { ["schema"] = AckSchema, ["indexed"] = Indexed, ["graph"] = answer });
    }
}

// A resposta do reach como o motor a monta (knowledge.analysis.reach): um dependente forte a 1 salto, um teste a 2 e um ambíguo a 2.
internal static class ReachSamples
{
    public const string Seed = "src/app/main.ts";

    public static JsonObject Answer() => (JsonObject)JsonNode.Parse("""
        {
          "graphRevision": 7,
          "generatedAt": "2026-12-21T10:30:00Z",
          "depth": 3,
          "seeds": [{ "file": "src/app/main.ts", "state": "read" }],
          "affected": [
            {
              "file": "src/app/shell.ts", "distance": 1, "strength": "strong", "pathConfidence": "extracted", "kind": "imports",
              "path": ["src/app/main.ts", "src/app/shell.ts"],
              "evidence": [{ "file": "src/app/shell.ts", "startLine": 3, "endLine": 3 }]
            },
            {
              "file": "src/app/shell.test.ts", "distance": 2, "strength": "probable", "pathConfidence": "inferred", "kind": "tests",
              "path": ["src/app/main.ts", "src/app/shell.ts", "src/app/shell.test.ts"],
              "evidence": [{ "file": "src/app/shell.ts", "startLine": 3, "endLine": 3 }, { "file": "src/app/shell.test.ts", "startLine": 1, "endLine": 2 }]
            },
            {
              "file": "src/app/rota.ts", "distance": 2, "strength": "possible", "pathConfidence": "ambiguous", "kind": "uses",
              "path": ["src/app/main.ts", "src/app/shell.ts", "src/app/rota.ts"],
              "evidence": [{ "file": "src/app/rota.ts", "startLine": 9, "endLine": 12 }],
              "candidates": ["src/a/rota.ts", "src/b/rota.ts"], "candidatesTotal": 2
            }
          ],
          "tests": [{ "file": "src/app/shell.test.ts", "reason": "transitive", "strength": "probable" }],
          "cut": { "byDepth": [{ "depth": 2, "omitted": 4 }], "byTotal": 1, "omitted": 5 },
          "blindSpots": [
            { "kind": "approximation", "detail": "O mapa liga arquivos por importação e uso do nome." },
            { "kind": "dynamic_import", "detail": "import() com expressão não é ligado.", "where": "typescript" },
            { "kind": "stale_map", "detail": "O arquivo mudou depois da indexação.", "where": "src/app/shell.ts" }
          ],
          "stale": { "checked": true, "files": ["src/app/shell.ts"] },
          "limitations": ["As sementes são arquivos.", "A força não é probabilidade."]
        }
        """)!;
}
