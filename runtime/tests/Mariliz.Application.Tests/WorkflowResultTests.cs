using System.Text.Json.Nodes;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Tests;

public class WorkflowResultTests
{
    private static readonly string Hash = new('a', 64);

    [Fact]
    public void Evidencia_com_caminho_inseguro_fica_de_fora_e_trecho_com_segredo_perde_o_texto()
    {
        var result = WorkflowResult.From(Ack(new JsonObject
        {
            ["evidence"] = new JsonArray(
                Evidence("docs/ok.md", "trecho comum"),
                Evidence("../fora.md", "x"),
                Evidence("/etc/passwd", "x"),
                Evidence("docs\\win.md", "x"),
                Evidence("docs/segredo.md", "password = abcd1234efgh5678"))
        }));

        var evidence = result["evidence"]!.AsArray();
        Assert.Equal(["docs/ok.md", "docs/segredo.md"], evidence.Select(item => item!["filePath"]!.GetValue<string>()));
        Assert.Equal("trecho comum", evidence[0]!["excerpt"]!.GetValue<string>());
        Assert.DoesNotContain("abcd1234efgh5678", result.ToJsonString());
    }

    [Fact]
    public void Evidencia_nasce_sem_frescor_porque_ele_so_e_calculado_na_leitura_do_retrato()
    {
        var result = WorkflowResult.From(Ack(new JsonObject { ["evidence"] = new JsonArray(Evidence("docs/ok.md", "trecho")) }));

        Assert.Null(result["evidence"]![0]!["freshness"]);
    }

    [Fact]
    public void Impacto_so_entra_inteiro_e_dentro_do_vocabulario()
    {
        var valid = WorkflowResult.From(Ack(new JsonObject { ["impact"] = Impact("servico") }));
        var unknown = WorkflowResult.From(Ack(new JsonObject { ["impact"] = Impact("banco") }));

        Assert.Equal("servico", valid["impact"]!["areas"]![0]!.GetValue<string>());
        Assert.Null(unknown["impact"]);
    }

    [Fact]
    public void Dependencias_do_impacto_so_entram_com_impacto_e_so_para_arquivos_da_evidencia()
    {
        var evidence = new JsonArray(Evidence("src/A.cs", "x"), Evidence("docs/b.md", "y"));
        var graph = Graph(GraphFile("src/A.cs", "read", [["tests/ATests.cs", "tests"]], [["src/B.cs", "uses"]]), GraphFile("docs/b.md", "noExtractor"), GraphFile("src/Fora.cs", "read"));

        var result = WorkflowResult.From(Ack(new JsonObject { ["evidence"] = evidence, ["impact"] = Impact("servico"), ["dependencyGraph"] = graph }));
        var semImpacto = WorkflowResult.From(Ack(new JsonObject { ["evidence"] = evidence.DeepClone(), ["dependencyGraph"] = graph.DeepClone() }));

        var files = result["dependencyGraph"]!["files"]!.AsArray();
        Assert.Equal(["src/A.cs", "docs/b.md"], files.Select(item => item!["file"]!.GetValue<string>()));
        Assert.Equal("engineering.impact.graph.v1", result["dependencyGraph"]!["schema"]!.GetValue<string>());
        Assert.Equal("index", result["dependencyGraph"]!["source"]!.GetValue<string>());
        Assert.False(result["dependencyGraph"]!["indexComplete"]!.GetValue<bool>());
        Assert.Equal("tests", files[0]!["dependents"]!["items"]![0]!["kind"]!.GetValue<string>());
        Assert.Equal("uses", files[0]!["dependencies"]!["items"]![0]!["kind"]!.GetValue<string>());
        Assert.Null(semImpacto["dependencyGraph"]);
    }

    [Fact]
    public void Dependencias_sem_o_campo_ou_fora_do_contrato_nao_viram_grafo()
    {
        var evidence = new JsonArray(Evidence("src/A.cs", "x"));
        JsonObject Run(JsonNode? graph) => WorkflowResult.From(Ack(new JsonObject { ["evidence"] = evidence.DeepClone(), ["impact"] = Impact("servico"), ["dependencyGraph"] = graph }));

        Assert.Null(WorkflowResult.From(Ack(new JsonObject { ["evidence"] = evidence.DeepClone(), ["impact"] = Impact("servico") }))["dependencyGraph"]);
        Assert.Null(Run(null)["dependencyGraph"]);
        Assert.Null(Run(new JsonObject { ["schema"] = "outro" })["dependencyGraph"]);
        Assert.Null(Run(With(Graph(GraphFile("src/A.cs", "read")), g => g["source"] = "git"))["dependencyGraph"]);
        Assert.Null(Run(With(Graph(GraphFile("src/A.cs", "read")), g => g["readAt"] = "ontem"))["dependencyGraph"]);
        Assert.Null(Run(With(Graph(GraphFile("src/A.cs", "read")), g => g["indexComplete"] = "sim"))["dependencyGraph"]);
        Assert.Null(Run(Graph(GraphFile("src/A.cs", "lido")))["dependencyGraph"]);
        Assert.Null(Run(Graph(GraphFile("src/Fora.cs", "read")))["dependencyGraph"]);
    }

    [Fact]
    public void Dependencias_descartam_o_item_de_caminho_inseguro_ou_de_tipo_desconhecido_e_mantem_os_outros()
    {
        var evidence = new JsonArray(Evidence("src/A.cs", "x"));
        var file = GraphFile("src/A.cs", "read", [
            ["../fora.cs", "uses"], ["C:/dono/x.cs", "uses"], ["/etc/passwd", "uses"], ["src\\\\b.cs", "uses"], ["@run/abc", "uses"],
            ["src/Chama.cs", "calls"], ["src/Ok.cs", "imports"]]);

        var result = WorkflowResult.From(Ack(new JsonObject { ["evidence"] = evidence, ["impact"] = Impact("servico"), ["dependencyGraph"] = Graph(file) }));

        var items = result["dependencyGraph"]!["files"]![0]!["dependents"]!["items"]!.AsArray();
        Assert.Equal(["src/Ok.cs"], items.Select(item => item!["file"]!.GetValue<string>()));
        Assert.Equal(7, result["dependencyGraph"]!["files"]![0]!["dependents"]!["total"]!.GetValue<int>());
    }

    [Fact]
    public void Dependencias_respeitam_os_tetos_de_arquivos_e_de_vizinhos_e_mantem_o_total_verdadeiro()
    {
        var paths = Enumerable.Range(0, 10).Select(n => $"src/F{n}.cs").ToList();
        var evidence = new JsonArray(paths.Select(path => (JsonNode)Evidence(path, "x")).ToArray());
        string[][] neighbors = Enumerable.Range(0, 30).Select(n => new[] { $"src/N{n:00}.cs", "uses" }).ToArray();
        var files = paths.Select(path => GraphFile(path, "read", neighbors)).ToArray();
        files[0]["dependents"]!["total"] = 480;
        files[0]["dependents"]!["cut"] = true;

        var result = WorkflowResult.From(Ack(new JsonObject { ["evidence"] = evidence, ["impact"] = Impact("servico"), ["dependencyGraph"] = Graph(files) }));

        var kept = result["dependencyGraph"]!["files"]!.AsArray();
        Assert.Equal(WorkflowResult.MaxGraphFiles, kept.Count);
        Assert.Equal(WorkflowResult.MaxGraphNeighbors, kept[0]!["dependents"]!["items"]!.AsArray().Count);
        Assert.Equal(480, kept[0]!["dependents"]!["total"]!.GetValue<int>());
        Assert.True(kept[0]!["dependents"]!["cut"]!.GetValue<bool>());
        Assert.Equal(30, kept[1]!["dependents"]!["total"]!.GetValue<int>());
        Assert.False(kept[1]!["dependents"]!["cut"]!.GetValue<bool>());
    }

    [Fact]
    public void Dependencias_de_arquivo_nao_lido_ou_sem_extrator_saem_sem_relacao_mesmo_que_o_runtime_mande()
    {
        var evidence = new JsonArray(Evidence("src/A.cs", "x"), Evidence("docs/b.md", "y"));
        var graph = Graph(GraphFile("src/A.cs", "notRead", [["src/X.cs", "uses"]]), GraphFile("docs/b.md", "noExtractor", [["src/Y.cs", "uses"]]));

        var result = WorkflowResult.From(Ack(new JsonObject { ["evidence"] = evidence, ["impact"] = Impact("servico"), ["dependencyGraph"] = graph }));

        foreach (var file in result["dependencyGraph"]!["files"]!.AsArray())
        {
            Assert.Empty(file!["dependents"]!["items"]!.AsArray());
            Assert.Equal(0, file["dependents"]!["total"]!.GetValue<int>());
            Assert.Empty(file["dependencies"]!["items"]!.AsArray());
        }
    }

    [Fact]
    public void Ids_de_etapa_aceitam_so_identificadores_curtos()
    {
        var steps = WorkflowResult.StepIds(new JsonObject
        {
            ["plan"] = new JsonObject
            {
                ["steps"] = new JsonArray(
                    new JsonObject { ["id"] = "describe" },
                    new JsonObject { ["id"] = "rm -rf /" },
                    new JsonObject { ["id"] = 42 })
            }
        });

        Assert.Equal(["describe"], steps.Select(item => item!.GetValue<string>()));
    }

    private static JsonObject Graph(params JsonObject[] files) => new()
    {
        ["schema"] = "engineering.impact.graph.v1", ["source"] = "index", ["indexComplete"] = false,
        ["readAt"] = "2026-11-02T19:00:00.000+00:00", ["files"] = new JsonArray(files.Select(file => (JsonNode)file).ToArray())
    };

    // Os dependentes e as dependências vêm como pares [arquivo, tipo].
    private static JsonObject GraphFile(string path, string state, string[][]? dependents = null, string[][]? dependencies = null)
    {
        dependents ??= [];
        dependencies ??= [];
        return new JsonObject
        {
            ["file"] = path, ["state"] = state, ["indexedAt"] = "2026-11-02T18:59:00.000+00:00",
            ["dependents"] = new JsonObject { ["total"] = dependents.Length, ["cut"] = false, ["items"] = Neighbors(dependents) },
            ["dependencies"] = new JsonObject { ["total"] = dependencies.Length, ["items"] = Neighbors(dependencies) }
        };
    }

    private static JsonArray Neighbors(string[][] pairs) =>
        new(pairs.Select(pair => (JsonNode)new JsonObject { ["file"] = pair[0], ["kind"] = pair[1] }).ToArray());

    private static JsonObject With(JsonObject item, Action<JsonObject> change)
    {
        change(item);
        return item;
    }

    private static JsonObject Evidence(string path, string excerpt) => new()
    {
        ["documentId"] = path, ["chunkId"] = path + "#1", ["filePath"] = path, ["hash"] = Hash, ["score"] = 1.5, ["excerpt"] = excerpt
    };

    private static JsonObject Impact(string area) => new()
    {
        ["schema"] = "engineering.impact.v1", ["areas"] = new JsonArray(area), ["risks"] = new JsonArray(), ["evidence"] = new JsonArray()
    };

    private static WorkflowAck Ack(JsonObject output) =>
        new(WorkflowService.WorkflowId, "run-1", "p-1", "ex-1", AckStatus.Completed, output, [], [], null);
}
