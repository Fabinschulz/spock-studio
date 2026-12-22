using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Tests;

// O cliente de between, cycles e do sentido do reach: o que sai no pedido, o que se recusa antes de sair e a resposta fora do contrato, que vira nulo.
public class ProjectPathsTests
{
    private sealed class Engine(string key, Func<JsonObject> answer) : IKnowledgeSearchRuntime
    {
        public List<JsonObject> Requests { get; } = [];

        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            Requests.Add((JsonObject)request.DeepClone()["graph"]!);
            return Task.FromResult(new JsonObject { ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = true, ["graph"] = new JsonObject { [key] = answer() } });
        }
    }

    private static ProjectStructureMap Map(Engine engine) => new(engine, "indice");

    private static JsonObject Between() => JsonNode.Parse("""
        {
          "graphRevision": 3, "generatedAt": "2026-12-22T09:00:00Z",
          "source": {"file": "a.js", "state": "read"}, "target": {"file": "b.js", "state": "read"},
          "direction": "both", "maxDepth": 6, "shortest": 1,
          "paths": [{"direction": "out", "length": 1, "strength": "strong", "pathConfidence": "extracted", "files": ["a.js", "b.js"],
                     "links": [{"source": "a.js", "target": "b.js", "kind": "imports", "confidence": "extracted", "evidence": {"file": "a.js", "startLine": 1, "endLine": 1}}]}],
          "cut": {"paths": 0, "stopped": false, "walk": 0},
          "blindSpots": [{"kind": "approximation", "detail": "aproximação", "where": null}],
          "stale": {"checked": false, "files": []}, "limitations": ["limite"]
        }
        """)!.AsObject();

    private static JsonObject Cycles() => JsonNode.Parse("""
        {
          "graphRevision": 3, "generatedAt": "2026-12-22T09:00:00Z",
          "cycles": {"total": 1, "omitted": 0, "components": [{"size": 2, "nodes": ["a.js", "b.js"], "nodesOmitted": 0, "example": ["a.js", "b.js"]}]},
          "blindSpots": [{"kind": "approximation", "detail": "aproximação", "where": null}], "limitations": ["limite"]
        }
        """)!.AsObject();

    [Fact]
    public async Task O_pedido_leva_as_opcoes_por_extenso_com_os_tetos_do_contrato()
    {
        var engine = new Engine("between", Between);

        var found = await Map(engine).BetweenAsync("p-1", "a.js", "b.js", CancellationToken.None, new PathsQuery(MaxDepth: 99, Slack: 9, MaxPaths: 0), "C:/projeto");

        Assert.NotNull(found);
        Assert.Equal(1, found.Shortest);
        var asked = Assert.Single(engine.Requests);
        Assert.Equal(("between", "C:/projeto"), (asked["op"]!.GetValue<string>(), asked["root"]!.GetValue<string>()));
        var options = asked["between"]!;
        Assert.Equal((6, 2, 1, "both"), (options["maxDepth"]!.GetValue<int>(), options["slack"]!.GetValue<int>(), options["maxPaths"]!.GetValue<int>(), options["direction"]!.GetValue<string>()));
        Assert.Equal(MapKinds.All, options["kinds"]!.AsArray().Select(node => node!.GetValue<string>()));
    }

    [Theory]
    [InlineData("a.js", "a.js", "both", "")]
    [InlineData("a.js", "../b.js", "both", "")]
    [InlineData("a.js", "b.js", "sideways", "")]
    [InlineData("a.js", "b.js", "both", "ambiguous")]
    public async Task Pedido_fora_do_contrato_nao_sai(string source, string target, string direction, string floor)
    {
        var engine = new Engine("between", Between);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            Map(engine).BetweenAsync("p-1", source, target, CancellationToken.None, new PathsQuery(Direction: direction, MinConfidence: floor)));

        Assert.Empty(engine.Requests);
    }

    [Theory]
    [InlineData("paths")]
    [InlineData("blindSpots")]
    [InlineData("limitations")]
    [InlineData("shortest")]
    [InlineData("cut")]
    public async Task Resposta_sem_um_campo_do_contrato_e_recusada_inteira(string missing)
    {
        var engine = new Engine("between", () =>
        {
            var answer = Between();
            answer.Remove(missing);
            return answer;
        });

        Assert.Null(await Map(engine).BetweenAsync("p-1", "a.js", "b.js", CancellationToken.None));
    }

    [Theory]
    [InlineData("""{"length": 2}""")]
    [InlineData("""{"strength": "certo"}""")]
    [InlineData("""{"direction": "both"}""")]
    [InlineData("""{"files": ["a.js"]}""")]
    public async Task Caminho_que_nao_fecha_e_recusado_inteiro(string change)
    {
        var engine = new Engine("between", () =>
        {
            var answer = Between();
            foreach (var (name, value) in JsonNode.Parse(change)!.AsObject()) answer["paths"]![0]![name] = value?.DeepClone();
            return answer;
        });

        Assert.Null(await Map(engine).BetweenAsync("p-1", "a.js", "b.js", CancellationToken.None));
    }

    [Fact]
    public async Task Os_ciclos_sao_lidos_e_sem_arquivos_o_motor_nao_e_perguntado()
    {
        var engine = new Engine("cycles", Cycles);

        var found = await Map(engine).CyclesAsync("p-1", ["a.js"], CancellationToken.None);
        var nothing = await Map(engine).CyclesAsync("p-1", [], CancellationToken.None);

        Assert.NotNull(found);
        Assert.Equal((1, 2), (found.Total, Assert.Single(found.Components).Size));
        Assert.Null(nothing);
        Assert.Single(engine.Requests);
    }

    [Fact]
    public async Task O_sentido_padrao_nao_vai_no_pedido_do_reach_e_um_motor_que_nao_o_conhece_nao_passa_por_sem_dependencia()
    {
        var engine = new Engine("reach", () => JsonNode.Parse("""
            {
              "graphRevision": 3, "generatedAt": "2026-12-22T09:00:00Z", "depth": 1,
              "seeds": [{"file": "a.js", "state": "read"}], "affected": [], "cut": {"byDepth": [], "byTotal": 0, "omitted": 0},
              "blindSpots": [{"kind": "approximation", "detail": "aproximação", "where": null}],
              "stale": {"checked": false, "files": []}, "limitations": ["limite"]
            }
            """)!.AsObject());

        var inward = await Map(engine).ReachAsync("p-1", ["a.js"], CancellationToken.None, new ReachQuery(1));
        var outward = await Map(engine).ReachAsync("p-1", ["a.js"], CancellationToken.None, new ReachQuery(1, Direction: RelationDirections.Out));

        Assert.NotNull(inward);
        Assert.Null(inward.Dependencies);
        Assert.False(engine.Requests[0]["reach"]!.AsObject().ContainsKey("direction"));
        Assert.Equal("out", engine.Requests[1]["reach"]!["direction"]!.GetValue<string>());
        Assert.Null(outward);
    }
}
