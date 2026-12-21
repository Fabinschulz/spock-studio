using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// spock_impact com a travessia (contrato 2): profundidade, força, caminho, evidência, pontos cegos, corte e testes. O padrão (um salto) é o de
// ImpactEquivalenceTests e McpImpactTests.
public sealed class McpImpactReachTests : IDisposable
{
    private const string Tabela = "src/Frete/Tabela.cs";
    private const string Fechamento = "src/Pedidos/Fechamento.cs";
    private const string Relatorio = "src/Relatorios/Relatorio.cs";
    private const string Painel = "src/Web/Painel.cs";
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _audit = new();

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private void Authorize() => Workspace().Authorize(_project.Root);

    private McpServer Server(IKnowledgeSearchRuntime? search) => new("1.2.3", new ProjectContextTools(
        Workspace, new TestFilesFactory(), new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(_project.DataDir),
        new FileDecisionStore(_project.DataDir), _project.Root, McpScope.For(_project.Root), search, _project.DataDir, _audit).Tools());

    private static JsonObject Impact(McpServer server, JsonObject arguments) =>
        McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = ImpactTool.Name, ["arguments"] = arguments }))[^1]["result"]!.AsObject();

    private static string TextOf(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    // Oito linhas por arquivo: a 7ª é onde o motor falso diz que viu a relação.
    private void Source(string path, string name, string uses) =>
        _project.Write(path, $"// 1\n// 2\n// 3\n// 4\n// 5\nnamespace Loja;\npublic class {name} {{ var x = new {uses}(); }}\n// 8\n");

    // Tabela <- Fechamento <- Relatorio <- Painel, e TabelaTests testa a Tabela e RelatorioTests o Relatorio.
    private FakeMap Chain()
    {
        _project.Write(Tabela, "namespace Loja.Frete;\n\npublic class Tabela\n{\n}\n");
        Source("src/Pedidos/Fechamento.cs", "Fechamento", "Tabela");
        Source("src/Pedidos/Cotacao.cs", "Cotacao", "Tabela");
        Source(Relatorio, "Relatorio", "Fechamento");
        Source(Painel, "Painel", "Relatorio");
        Source("tests/TabelaTests.cs", "TabelaTests", "Tabela");
        Source("tests/RelatorioTests.cs", "RelatorioTests", "Relatorio");
        return new FakeMap
        {
            Definitions = { ["tabela"] = [(Tabela, 3, "Tabela")] },
            Dependents =
            {
                [Tabela] = ([("tests/TabelaTests.cs", "tests"), (Fechamento, "uses"), ("src/Pedidos/Cotacao.cs", "uses")], false),
                [Fechamento] = ([(Relatorio, "uses")], false),
                [Relatorio] = ([(Painel, "imports"), ("tests/RelatorioTests.cs", "tests")], false)
            }
        };
    }

    private static Dictionary<string, JsonNode> ByPath(JsonNode list) => list.AsArray().ToDictionary(item => item!["path"]!.GetValue<string>(), item => item!);

    [Fact]
    public void Com_profundidade_a_travessia_traz_distancia_forca_caminho_e_evidencia_de_cada_arquivo()
    {
        Authorize();

        var result = Impact(Server(Chain()), new JsonObject { ["target"] = "Tabela", ["depth"] = 3 });

        Assert.False(result["isError"]!.GetValue<bool>(), TextOf(result));
        var structured = result["structuredContent"]!;
        Assert.Equal(3, structured["depth"]!.GetValue<int>());
        var byPath = ByPath(structured["dependents"]!);
        Assert.Equal(1, byPath[Fechamento]["distance"]!.GetValue<int>());
        var relatorio = byPath[Relatorio];
        Assert.Equal(2, relatorio["distance"]!.GetValue<int>());
        Assert.Equal("strong", relatorio["strength"]!.GetValue<string>());
        Assert.Equal("extracted", relatorio["pathConfidence"]!.GetValue<string>());
        Assert.Equal([Tabela, Fechamento, Relatorio], relatorio["route"]!.AsArray().Select(step => step!.GetValue<string>()));
        Assert.Equal(2, relatorio["evidence"]!.AsArray().Count);
        Assert.Equal(3, byPath[Painel]["distance"]!.GetValue<int>());
        // O trecho de um transitivo é onde o extrator viu a relação, lido do disco, não o arquivo.
        var line = Assert.Single(relatorio["lines"]!.AsArray())!;
        Assert.Equal((7, "public class Relatorio { var x = new Fechamento(); }"), (line["line"]!.GetValue<int>(), line["text"]!.GetValue<string>()));
        var text = TextOf(result);
        Assert.Contains("(strong, 2 saltos) via src/Pedidos/Fechamento.cs", text);
        Assert.Contains("em até 3 saltos", text);
    }

    [Fact]
    public void A_ordem_vai_do_mais_perto_ao_mais_longe_e_em_cada_distancia_do_mais_firme_ao_mais_fraco()
    {
        Authorize();
        var map = Chain();
        map.Confidence[(Tabela, "src/Pedidos/Cotacao.cs")] = "inferred";
        map.Confidence[(Tabela, Fechamento)] = "ambiguous";
        map.Candidates[(Tabela, Fechamento)] = ["src/Pedidos/Fechamento.cs", "src/Outro/Fechamento.cs"];

        var dependents = Impact(Server(map), new JsonObject { ["target"] = "Tabela", ["depth"] = 3 })["structuredContent"]!["dependents"]!.AsArray()
            .Select(item => (item!["distance"]!.GetValue<int>(), item["strength"]!.GetValue<string>())).ToList();

        Assert.Equal(dependents.OrderBy(item => item.Item1).ThenBy(item => ImpactStrength.Order(item.Item2)), dependents);
        Assert.Contains(dependents, item => item is (1, "possible"));
    }

    [Fact]
    public void Aresta_ambigua_aparece_como_possible_com_os_candidatos_e_nao_e_atravessada()
    {
        Authorize();
        var map = Chain();
        map.Confidence[(Fechamento, Relatorio)] = "ambiguous";
        map.Candidates[(Fechamento, Relatorio)] = [Relatorio, "src/Outro/Relatorio.cs"];
        Source("src/Outro/Relatorio.cs", "Relatorio", "Fechamento");

        var result = Impact(Server(map), new JsonObject { ["target"] = "Tabela", ["depth"] = 4 });

        var byPath = ByPath(result["structuredContent"]!["dependents"]!);
        var possible = byPath[Relatorio];
        Assert.Equal("possible", possible["strength"]!.GetValue<string>());
        Assert.Equal([Relatorio, "src/Outro/Relatorio.cs"], possible["candidates"]!.AsArray().Select(item => item!.GetValue<string>()));
        Assert.DoesNotContain(Painel, byPath.Keys);
        Assert.Contains("chave ambígua, não atravessada", TextOf(result));
    }

    [Fact]
    public void Com_include_tests_os_testes_saem_numa_lista_propria_com_distancia()
    {
        Authorize();
        var server = Server(Chain());

        var with = Impact(server, new JsonObject { ["target"] = "Tabela", ["depth"] = 3, ["include"] = new JsonArray("tests") });
        var without = Impact(server, new JsonObject { ["target"] = "Tabela", ["depth"] = 3 });

        var structured = with["structuredContent"]!;
        var tests = ByPath(structured["tests"]!);
        Assert.Equal(["tests/RelatorioTests.cs", "tests/TabelaTests.cs"], tests.Keys.Order(StringComparer.Ordinal));
        Assert.Equal((1, 3), (tests["tests/TabelaTests.cs"]["distance"]!.GetValue<int>(), tests["tests/RelatorioTests.cs"]["distance"]!.GetValue<int>()));
        Assert.Equal(2, structured["testsTotal"]!.GetValue<int>());
        Assert.DoesNotContain(structured["dependents"]!.AsArray(), item => item!["kind"]!.GetValue<string>() == "tests");
        Assert.Contains("## Testes a rodar", TextOf(with));
        // Sem o pedido, os testes seguem entre os dependentes, como sempre.
        Assert.Empty(without["structuredContent"]!["tests"]!.AsArray());
        Assert.Contains(without["structuredContent"]!["dependents"]!.AsArray(), item => item!["kind"]!.GetValue<string>() == "tests");
    }

    [Theory]
    [InlineData("""{"target":"Tabela","depth":7}""")]
    [InlineData("""{"target":"Tabela","depth":0}""")]
    [InlineData("""{"target":"Tabela","depth":"fundo"}""")]
    [InlineData("""{"target":"Tabela","include":["entryPoints"]}""")]
    [InlineData("""{"target":"Tabela","include":["capabilities"]}""")]
    [InlineData("""{"target":"Tabela","include":["qualquer"]}""")]
    [InlineData("""{"target":"Tabela","include":"tests"}""")]
    [InlineData("""{"target":"Tabela","minConfidence":"certeza"}""")]
    public void Entrada_fora_do_contrato_volta_como_erro_da_ferramenta(string arguments)
    {
        Authorize();

        var result = Impact(Server(Chain()), JsonNode.Parse(arguments)!.AsObject());

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Contains("INVALID_ARGUMENT", TextOf(result));
    }

    [Fact]
    public void Pontos_de_entrada_e_capacidades_sao_recusados_dizendo_que_o_motor_ainda_nao_os_produz()
    {
        Authorize();

        var result = Impact(Server(Chain()), new JsonObject { ["target"] = "Tabela", ["include"] = new JsonArray("entryPoints") });

        Assert.Contains("ainda não existe", TextOf(result));
        Assert.Contains("pontos de entrada", TextOf(result));
    }

    [Fact]
    public void O_pedido_ao_motor_leva_os_tetos_do_padrao_num_salto_e_os_medidos_na_profundidade()
    {
        Authorize();
        var map = Chain();
        var server = Server(map);

        Impact(server, new JsonObject { ["target"] = "Tabela" });
        Impact(server, new JsonObject { ["target"] = "Tabela", ["depth"] = 3, ["minConfidence"] = "inferred" });

        var (one, deep) = (map.Reaches[0], map.Reaches[1]);
        Assert.Equal((1, 200, 200, ""), (one["depth"]!.GetValue<int>(), one["maxPerDepth"]!.GetValue<int>(), one["maxTotal"]!.GetValue<int>(), one["minConfidence"]!.GetValue<string>()));
        Assert.Equal((3, 100, 300, "inferred"), (deep["depth"]!.GetValue<int>(), deep["maxPerDepth"]!.GetValue<int>(), deep["maxTotal"]!.GetValue<int>(), deep["minConfidence"]!.GetValue<string>()));
        Assert.Equal(["imports", "uses", "tests"], deep["kinds"]!.AsArray().Select(item => item!.GetValue<string>()));
    }

    [Fact]
    public void O_piso_de_confianca_deixa_de_fora_o_que_so_chega_por_relacao_inferida()
    {
        Authorize();
        var map = Chain();
        map.Confidence[(Tabela, "src/Pedidos/Cotacao.cs")] = "inferred";

        var paths = ByPath(Impact(Server(map), new JsonObject { ["target"] = "Tabela", ["minConfidence"] = "extracted" })["structuredContent"]!["dependents"]!).Keys;

        Assert.DoesNotContain("src/Pedidos/Cotacao.cs", paths);
        Assert.Contains(Fechamento, paths);
    }

    [Fact]
    public void Pontos_cegos_saem_em_toda_resposta_e_nenhum_campo_e_probabilidade()
    {
        Authorize();
        var server = Server(Chain());
        var replies = new List<JsonObject>
        {
            Impact(server, new JsonObject { ["target"] = "Tabela" }),
            Impact(server, new JsonObject { ["target"] = "Tabela", ["depth"] = 3, ["include"] = new JsonArray("tests") }),
            Impact(server, new JsonObject { ["target"] = "src/Frete/Tabela.cs", ["depth"] = 2 }),
            Impact(server, new JsonObject { ["target"] = "Inexistente" }),
            Impact(server, new JsonObject { ["target"] = "src/Nada/Mesmo.cs" }),
            Impact(Server(new FakeMap { Indexed = false }), new JsonObject { ["target"] = "Tabela" }),
            Impact(Server(new FakeMap { ReachMissing = true, Definitions = { ["tabela"] = [(Tabela, 3, "Tabela")] } }), new JsonObject { ["target"] = "Tabela", ["depth"] = 2 })
        };

        foreach (var reply in replies)
        {
            var structured = reply["structuredContent"]!;
            var spots = structured["blindSpots"]!.AsArray();
            Assert.NotEmpty(spots);
            Assert.All(spots, spot => Assert.False(string.IsNullOrWhiteSpace(spot!["detail"]!.GetValue<string>())));
            Assert.Contains("## Pontos cegos", TextOf(reply));
            AssertNoProbability(structured, "$");
        }
        Assert.Contains("## Pontos cegos", TextOf(replies[1]));
        Assert.Contains(replies[1]["structuredContent"]!["blindSpots"]!.AsArray(), spot => spot!["kind"]!.GetValue<string>() == "approximation");
    }

    // A resposta é lista de fatos e faixas nomeadas: número só como linha, distância, contagem ou revisão, e nenhuma chave que diga chance.
    private static readonly HashSet<string> Counters =
        ["line", "startLine", "endLine", "distance", "total", "withheld", "depth", "graphRevision", "omitted", "byTotal", "byOutput", "testsTotal", "candidatesTotal"];

    private static void AssertNoProbability(JsonNode? node, string where)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (key, value) in obj)
                {
                    Assert.DoesNotMatch("(?i)probab|score|chance|percent|confidenceValue", key);
                    if (value is JsonValue number && number.GetValueKind() is System.Text.Json.JsonValueKind.Number)
                        Assert.True(Counters.Contains(key), $"{where}.{key}: número que não é contagem, linha nem distância");
                    AssertNoProbability(value, $"{where}.{key}");
                }
                break;
            case JsonArray array:
                foreach (var item in array) AssertNoProbability(item, where);
                break;
        }
    }

    [Fact]
    public void O_contrato_exige_ponto_cego_e_recusa_a_resposta_sem_ele()
    {
        Authorize();
        var structured = Impact(Server(Chain()), new JsonObject { ["target"] = "Tabela", ["depth"] = 2 })["structuredContent"]!.DeepClone().AsObject();
        var schema = ContractFiles.Schema("mcp", McpContracts.FileName(ImpactTool.Name));

        Assert.True(ContractFiles.IsValid(schema, structured));
        structured.Remove("blindSpots");

        Assert.False(ContractFiles.IsValid(schema, structured));
    }

    [Fact]
    public void Arquivo_que_mudou_depois_da_indexacao_aparece_em_stale_e_o_transitivo_dele_sai_sem_linha()
    {
        Authorize();
        var map = Chain();
        map.StaleFiles.Add(Relatorio);

        var structured = Impact(Server(map), new JsonObject { ["target"] = "Tabela", ["depth"] = 2 })["structuredContent"]!;

        Assert.True(structured["stale"]!["checked"]!.GetValue<bool>());
        Assert.Equal([Relatorio], structured["stale"]!["files"]!.AsArray().Select(item => item!.GetValue<string>()));
        Assert.Contains(structured["blindSpots"]!.AsArray(), spot => spot!["kind"]!.GetValue<string>() == "stale_map" && spot["where"]!.GetValue<string>() == Relatorio);
        Assert.Empty(ByPath(structured["dependents"]!)[Relatorio]["lines"]!.AsArray());
    }

    [Fact]
    public void Arquivo_fora_das_regras_no_meio_do_caminho_retem_o_item_e_nao_aparece_em_lugar_nenhum()
    {
        Authorize();
        var map = Chain();
        _project.Write(".gitignore", "interno/\n");
        _project.Write("interno/Meio.cs", "namespace Loja;\npublic class Meio { }\n");
        map.Dependents[Tabela] = ([("interno/Meio.cs", "uses"), (Fechamento, "uses")], false);
        map.Dependents["interno/Meio.cs"] = ([(Painel, "uses")], false);
        map.StaleFiles.Add("interno/Meio.cs");

        var result = Impact(Server(map), new JsonObject { ["target"] = "Tabela", ["depth"] = 3 });

        var structured = result["structuredContent"]!;
        Assert.DoesNotContain(Painel, ByPath(structured["dependents"]!).Keys);
        Assert.True(structured["withheld"]!.GetValue<int>() >= 2);
        Assert.DoesNotContain("interno", structured.ToJsonString() + TextOf(result));
    }

    [Fact]
    public void O_corte_dos_tetos_do_motor_chega_a_resposta_salto_a_salto()
    {
        Authorize();
        var map = Chain();
        map.Dependents[Tabela] = ([.. Enumerable.Range(0, 150).Select(n => ($"src/Muitos/Usa{n:000}.cs", "uses"))], false);

        var result = Impact(Server(map), new JsonObject { ["target"] = "Tabela", ["depth"] = 2 });

        var cut = result["structuredContent"]!["cut"]!;
        var step = Assert.Single(cut["byDepth"]!.AsArray())!;
        Assert.Equal((1, 50), (step["depth"]!.GetValue<int>(), step["omitted"]!.GetValue<int>()));
        Assert.Equal(50, cut["omitted"]!.GetValue<int>());
        Assert.Contains("A travessia viu 50 arquivo(s) a mais", TextOf(result));
    }

    [Fact]
    public void O_orcamento_de_texto_corta_o_mais_longe_e_o_mais_fraco_primeiro_e_diz_quanto_ficou_de_fora()
    {
        Authorize();
        var map = Chain();
        var near = Enumerable.Range(0, 12).Select(n => $"src/Perto/Usa{n:00}.cs").ToList();
        var far = Enumerable.Range(0, 12).Select(n => $"src/Longe/Usa{n:00}.cs").ToList();
        var longLine = "// Tabela " + new string('x', 150);
        foreach (var path in near.Concat(far)) _project.Write(path, "// 1\n// 2\n// 3\n// 4\n// 5\n" + longLine + "\n" + longLine + "\n" + longLine + "\n");
        map.Dependents[Tabela] = ([.. near.Select(path => (path, "uses"))], false);
        foreach (var path in near) map.Dependents[path] = ([], false);
        map.Dependents[near[0]] = ([.. far.Select(path => (path, "uses"))], false);

        var result = Impact(Server(map), new JsonObject { ["target"] = "Tabela", ["depth"] = 2, ["limit"] = 30 });

        var text = TextOf(result);
        var structured = result["structuredContent"]!;
        Assert.True(text.Length <= ImpactTool.MaxChars, $"{text.Length} caracteres");
        Assert.True(structured["truncated"]!.GetValue<bool>());
        Assert.True(structured["cut"]!["byOutput"]!.GetValue<int>() > 0);
        Assert.Contains("mais distantes e de caminho mais fraco", text);
        Assert.Contains("## Pontos cegos", text);
        Assert.Contains("## Limites", text);
        var distances = structured["dependents"]!.AsArray().Select(item => item!["distance"]!.GetValue<int>()).ToList();
        Assert.Equal(distances.Order(), distances);
        Assert.Equal(1, distances[0]);
        Assert.True(distances.Count < 24);
    }

    [Fact]
    public void Motor_que_nao_responde_ao_reach_devolve_o_estado_e_nao_erro()
    {
        Authorize();
        var map = new FakeMap { ReachMissing = true, Definitions = { ["tabela"] = [(Tabela, 3, "Tabela")] } };
        _project.Write(Tabela, "namespace Loja.Frete;\n\npublic class Tabela\n{\n}\n");

        var result = Impact(Server(map), new JsonObject { ["target"] = "Tabela", ["depth"] = 3 });

        Assert.False(result["isError"]!.GetValue<bool>());
        var structured = result["structuredContent"]!;
        Assert.True(structured["indexed"]!.GetValue<bool>());
        Assert.Empty(structured["dependents"]!.AsArray());
        Assert.Contains("O mapa estrutural não respondeu", structured["limitations"]![0]!.GetValue<string>());
        Assert.NotEmpty(structured["blindSpots"]!.AsArray());
        Assert.Null(structured["graphRevision"]);
    }

    [Fact]
    public void Sem_profundidade_a_resposta_nao_traz_o_que_so_a_travessia_acrescenta_nos_limites()
    {
        Authorize();
        var server = Server(Chain());

        var one = Impact(server, new JsonObject { ["target"] = "Tabela" })["structuredContent"]!["limitations"]!.AsArray().Select(item => item!.GetValue<string>()).ToList();
        var deep = Impact(server, new JsonObject { ["target"] = "Tabela", ["depth"] = 2 })["structuredContent"]!["limitations"]!.AsArray().Select(item => item!.GetValue<string>()).ToList();

        Assert.DoesNotContain(one, item => item.Contains("não é probabilidade"));
        Assert.Contains(deep, item => item.Contains("não é probabilidade"));
        Assert.Contains(deep, item => item.Contains("não só do símbolo"));
        Assert.Equal(one, deep.Take(one.Count));
    }

    [Fact]
    public void A_trilha_guarda_tambem_os_testes_entregues()
    {
        Authorize();

        Impact(Server(Chain()), new JsonObject { ["target"] = "Tabela", ["depth"] = 3, ["include"] = new JsonArray("tests") });

        var (_, detail) = Assert.Single(_audit.Entries);
        Assert.Contains("tests/RelatorioTests.cs", detail);
        Assert.DoesNotContain("\"Tabela\"", detail);
    }
}
