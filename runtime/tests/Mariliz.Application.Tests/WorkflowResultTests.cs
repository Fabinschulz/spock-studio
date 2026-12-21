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

    private static JsonObject Node(string path, int distance, string via, string strength = "strong", string confidence = "extracted") => new()
    {
        ["file"] = path, ["kind"] = "uses", ["distance"] = distance, ["strength"] = strength, ["pathConfidence"] = confidence, ["via"] = via
    };

    // O grafo v2 (ai.ack.v4): o v1 com a travessia dita (profundidade, corte, pontos cegos e o que o disco já mudou).
    private static JsonObject GraphV2(params JsonObject[] files)
    {
        var graph = Graph(files);
        graph["schema"] = "engineering.impact.graph.v2";
        graph["depth"] = 2;
        graph["graphRevision"] = 7;
        graph["cut"] = new JsonObject { ["byDepth"] = new JsonArray(new JsonObject { ["depth"] = 2, ["omitted"] = 3 }), ["byTotal"] = 1, ["omitted"] = 99 };
        graph["blindSpots"] = new JsonArray(
            new JsonObject { ["kind"] = "approximation", ["detail"] = "O mapa é uma aproximação.", ["where"] = null },
            new JsonObject { ["kind"] = "dependents_cut", ["detail"] = "O índice cortou a lista.", ["where"] = "src/A.cs" });
        graph["stale"] = new JsonObject { ["checked"] = true, ["files"] = new JsonArray("src/B.cs") };
        return graph;
    }

    private static JsonObject FileV2(string path, params JsonObject[] dependents)
    {
        var file = GraphFile(path, "read");
        file["dependents"] = new JsonObject { ["total"] = dependents.Length + 4, ["cut"] = true, ["items"] = new JsonArray(dependents.Select(node => (JsonNode)node).ToArray()) };
        return file;
    }

    private static JsonObject ResultOf(JsonObject graph) =>
        WorkflowResult.From(Ack(new JsonObject { ["evidence"] = new JsonArray(Evidence("src/A.cs", "x")), ["impact"] = Impact("servico"), ["dependencyGraph"] = graph }));

    [Fact]
    public void Grafo_v2_chega_com_distancia_forca_corte_e_pontos_cegos_e_o_total_cortado_e_recontado()
    {
        var result = ResultOf(GraphV2(FileV2("src/A.cs", Node("src/B.cs", 1, "src/A.cs"), Node("src/C.cs", 2, "src/B.cs", "probable", "inferred"))));

        var graph = result["dependencyGraph"]!;
        Assert.Equal("engineering.impact.graph.v2", graph["schema"]!.GetValue<string>());
        Assert.Equal((2, 7), (graph["depth"]!.GetValue<int>(), graph["graphRevision"]!.GetValue<int>()));
        var items = graph["files"]![0]!["dependents"]!["items"]!.AsArray();
        Assert.Equal([("src/B.cs", 1, "strong"), ("src/C.cs", 2, "probable")], items.Select(item => (item!["file"]!.GetValue<string>(), item["distance"]!.GetValue<int>(), item["strength"]!.GetValue<string>())));
        Assert.Equal("src/B.cs", items[1]!["via"]!.GetValue<string>());
        // O emissor escreveu 99; o que a travessia deixou de mostrar vale o teto total mais os tetos por salto.
        Assert.Equal(4, graph["cut"]!["omitted"]!.GetValue<int>());
        Assert.Equal(2, graph["blindSpots"]!.AsArray().Count);
        Assert.Null(graph["blindSpots"]![0]!["where"]);
        Assert.True(graph["stale"]!["checked"]!.GetValue<bool>());
        Assert.Null(graph["probability"]);
    }

    [Fact]
    public void Grafo_v1_de_antes_continua_lido_sem_os_campos_da_travessia()
    {
        var result = ResultOf(Graph(GraphFile("src/A.cs", "read", [["tests/ATests.cs", "tests"]])));

        var graph = result["dependencyGraph"]!;
        Assert.Equal("engineering.impact.graph.v1", graph["schema"]!.GetValue<string>());
        Assert.Null(graph["depth"]);
        Assert.Null(graph["blindSpots"]);
        Assert.Null(graph["files"]![0]!["dependents"]!["items"]![0]!["distance"]);
    }

    [Fact]
    public void Grafo_v2_fora_do_contrato_nao_vira_grafo_e_no_sem_distancia_ou_forca_sai_da_lista()
    {
        static JsonObject Edited(Action<JsonObject> change)
        {
            var graph = GraphV2(FileV2("src/A.cs", Node("src/B.cs", 1, "src/A.cs")));
            change(graph);
            return graph;
        }

        Assert.Null(ResultOf(Edited(graph => graph.Remove("blindSpots")))["dependencyGraph"]);
        Assert.Null(ResultOf(Edited(graph => graph["blindSpots"] = new JsonArray()))["dependencyGraph"]);
        Assert.Null(ResultOf(Edited(graph => graph.Remove("cut")))["dependencyGraph"]);
        Assert.Null(ResultOf(Edited(graph => graph.Remove("stale")))["dependencyGraph"]);
        Assert.Null(ResultOf(Edited(graph => graph["depth"] = 0))["dependencyGraph"]);
        Assert.Null(ResultOf(Edited(graph => graph["depth"] = 9))["dependencyGraph"]);

        var kept = ResultOf(GraphV2(FileV2("src/A.cs",
            Node("src/ok.cs", 1, "src/A.cs"),
            With(Node("src/sem-distancia.cs", 1, "src/A.cs"), node => node.Remove("distance")),
            Node("src/zero.cs", 0, "src/A.cs"),
            Node("src/forca-nova.cs", 1, "src/A.cs", "quase-certa"),
            Node("src/confianca-nova.cs", 1, "src/A.cs", confidence: "talvez"),
            Node("src/via-absoluta.cs", 1, "/etc/passwd"),
            With(Node("src/sem-via.cs", 1, "src/A.cs"), node => node.Remove("via")))));
        Assert.Equal(["src/ok.cs"], kept["dependencyGraph"]!["files"]![0]!["dependents"]!["items"]!.AsArray().Select(item => item!["file"]!.GetValue<string>()));
    }

    [Fact]
    public void Pontos_cegos_do_v2_passam_pelo_vocabulario_o_teto_de_tamanho_e_a_regra_de_caminho()
    {
        var graph = GraphV2(FileV2("src/A.cs", Node("src/B.cs", 1, "src/A.cs")));
        graph["blindSpots"] = new JsonArray(
            new JsonObject { ["kind"] = "approximation", ["detail"] = new string('x', 900), ["where"] = null },
            new JsonObject { ["kind"] = "Maiuscula", ["detail"] = "kind fora do padrão", ["where"] = null },
            new JsonObject { ["kind"] = "stale_map", ["detail"] = "caminho do disco", ["where"] = "C:/Users/x/A.cs" },
            new JsonObject { ["kind"] = "stale_map", ["detail"] = "arquivo do projeto", ["where"] = "src/B.cs" },
            new JsonObject { ["kind"] = "behavior", ["detail"] = "", ["where"] = null });
        graph["stale"] = new JsonObject { ["checked"] = true, ["files"] = new JsonArray("src/B.cs", "../fora.cs", "@virtual") };

        var read = ResultOf(graph)["dependencyGraph"]!;

        var spots = read["blindSpots"]!.AsArray();
        Assert.Equal(["approximation", "stale_map"], spots.Select(spot => spot!["kind"]!.GetValue<string>()));
        Assert.Equal(WorkflowResult.MaxGraphBlindSpotDetail, spots[0]!["detail"]!.GetValue<string>().Length);
        Assert.Equal(["src/B.cs"], read["stale"]!["files"]!.AsArray().Select(item => item!.GetValue<string>()));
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
