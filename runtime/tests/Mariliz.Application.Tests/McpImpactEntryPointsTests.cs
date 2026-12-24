using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Mcp;
using static Mariliz.Application.Tests.Support.AttentionSamples;

namespace Mariliz.Application.Tests;

// spock_impact na versão 4: include "entryPoints" diz quais pontos de entrada alcançam o alvo e cada arquivo listado, e "capabilities" a capacidade candidata de cada um.
// A resposta do motor é a fixture do contrato (o que o Python escreve). Sem o pedido, a resposta é a da versão 3 (McpImpactVersionThreeTests confere byte a byte).
public sealed class McpImpactEntryPointsTests : IDisposable
{
    private const string Button = "web/src/shared/ui/Button.tsx";
    private const string ButtonTest = "web/src/shared/ui/Button.test.tsx";
    private const string Reports = "web/src/pages/ReportsPage.tsx";
    private const string OrdersPage = "web/src/pages/OrdersPage.tsx";
    private const string Orders = "web/src/features/orders/index.ts";
    private const string Routes = "web/src/app/routes.tsx";
    private const string ReportsEntry = "entry_point:web/src/app/routes.tsx#ep:page {paths.reports}";
    private const string ComprasEntry = "entry_point:web/src/app/routes.tsx#ep:page /compras";
    private const string OrdersEntry = "entry_point:web/src/app/routes.tsx#ep:page {paths.orders}";
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _audit = new();

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private McpServer Server(IKnowledgeSearchRuntime search) => new("1.2.3", new ProjectContextTools(
        Workspace, new TestFilesFactory(), new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(_project.DataDir),
        new FileDecisionStore(_project.DataDir), _project.Root, McpScope.For(_project.Root), search, _project.DataDir, _audit).Tools());

    private static JsonObject Impact(McpServer server, JsonObject arguments) =>
        McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = ImpactTool.Name, ["arguments"] = arguments }))[^1]["result"]!.AsObject();

    private static JsonObject Ask(McpServer server, params string[] include) =>
        Impact(server, new JsonObject { ["target"] = Button, ["include"] = new JsonArray([.. include.Select(item => (JsonNode)item)]) });

    private static string TextOf(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    private static JsonObject Valid(JsonObject result)
    {
        Assert.False(result["isError"]!.GetValue<bool>(), TextOf(result));
        McpContracts.AssertValid(ImpactTool.Name, result["structuredContent"]);
        return result["structuredContent"]!.AsObject();
    }

    private static Dictionary<string, JsonNode> ByFile(JsonNode entryPoints) =>
        entryPoints["files"]!.AsArray().ToDictionary(item => item!["file"]!.GetValue<string>(), item => item!);

    private static List<string> Kinds(JsonNode structured) => [.. structured["blindSpots"]!.AsArray().Select(spot => spot!["kind"]!.GetValue<string>())];

    private static List<string> Limitations(JsonNode structured) => [.. structured["limitations"]!.AsArray().Select(item => item!.GetValue<string>())];

    // Button <- ReportsPage, orders/index, routes e o teste dele. O motor do entryReach responde com a fixture do contrato: Button é do núcleo comum (5 de 5, resumido),
    // ReportsPage é próprio de uma tela, orders/index é partilhado por três (teto 2) e routes declara as telas sem estar no fecho de nenhuma.
    private (FakeEntryReachEngine Engine, FakeAttentionEngine Attention) Screens()
    {
        _project.Write(".gitignore", "gerado/\n");
        foreach (var path in new[] { Button, ButtonTest, Reports, OrdersPage, Orders, Routes })
            _project.Write(path, "// 1\n// 2\nimport { Button } from './Button';\nexport const x = Button;\n");
        Workspace().Authorize(_project.Root);
        var map = new FakeMap { Dependents = { [Button] = ([(ButtonTest, "tests"), (Reports, "uses"), (Orders, "imports"), (Routes, "imports")], false) } };
        var attention = new FakeAttentionEngine(map);
        attention.Entries.Add(Entry(Button, "web/src/shared/ui", "alta atenção", ("centrality", "12 dependentes diretos")));
        return (new FakeEntryReachEngine(attention) { Answer = EntryReachClientTests.Fixture("valid", "nucleo-proprio-e-partilhado") }, attention);
    }

    [Fact]
    public void Sem_o_pedido_o_campo_nao_existe_e_o_motor_nem_e_perguntado_pelos_pontos_de_entrada()
    {
        var (engine, _) = Screens();

        var result = Impact(Server(engine), new JsonObject { ["target"] = Button });

        var structured = Valid(result);
        Assert.Null(structured["entryPoints"]);
        Assert.DoesNotContain("## Pontos de entrada", TextOf(result));
        Assert.Empty(engine.Requests);
        Assert.DoesNotContain(EntryReachBlindSpots.FileClosure, Kinds(structured));
        Assert.Equal(4, ImpactTool.Info.ContractVersion);
    }

    [Fact]
    public void Com_o_pedido_cada_arquivo_diz_quantos_pontos_de_entrada_o_alcancam_numa_pergunta_so()
    {
        var (engine, _) = Screens();

        var result = Ask(Server(engine), "entryPoints");

        var found = Valid(result)["entryPoints"]!;
        var asked = Assert.Single(engine.Requests)["graph"]!;
        Assert.Equal(new[] { Button, ButtonTest, Orders, Reports, Routes }.Order(StringComparer.Ordinal), asked["paths"]!.AsArray().Select(item => item!.GetValue<string>()).Order(StringComparer.Ordinal));
        Assert.Equal(ImpactEntryReach.PerFile, asked["entryReach"]!["limit"]!.GetValue<int>());
        Assert.NotNull(asked["root"]);
        Assert.Equal((true, 5, 5), (found["answered"]!.GetValue<bool>(), found["population"]!.GetValue<int>(), found["coreAt"]!.GetValue<int>()));

        var files = ByFile(found);
        Assert.Equal(new[] { Button, ButtonTest, Orders, Reports, Routes }.Order(StringComparer.Ordinal), files.Keys.Order(StringComparer.Ordinal));
        Assert.Equal((1, "exclusive", false, 0), (files[Reports]["reachedBy"]!.GetValue<int>(), files[Reports]["band"]!.GetValue<string>(), files[Reports]["summarized"]!.GetValue<bool>(), files[Reports]["omitted"]!.GetValue<int>()));
        var hit = Assert.Single(files[Reports]["entryPoints"]!.AsArray())!;
        Assert.Equal((ReportsEntry, 0, "strong"), (hit["id"]!.GetValue<string>(), hit["distance"]!.GetValue<int>(), hit["strength"]!.GetValue<string>()));
        Assert.Equal((5, 0, 0), (files[Routes]["declares"]!.GetValue<int>(), files[Routes]["reachedBy"]!.GetValue<int>(), files[ButtonTest]["reachedBy"]!.GetValue<int>()));
        Assert.Null(files[Routes]["band"]);

        var listed = found["listed"]!.AsArray();
        Assert.Equal(new[] { ComprasEntry, OrdersEntry, ReportsEntry }, listed.Select(item => item!["id"]!.GetValue<string>()).Order(StringComparer.Ordinal));
        Assert.All(listed, item => Assert.Equal(("page", Routes, false), (item!["kind"]!.GetValue<string>(), item["file"]!.GetValue<string>(), item.AsObject().ContainsKey("capability"))));
        Assert.Contains(EntryReachBlindSpots.FileClosure, Kinds(result["structuredContent"]!));
        Assert.DoesNotContain(ImpactEntryReach.CandidatesOnly, Limitations(result["structuredContent"]!));
    }

    [Fact]
    public void Arquivo_do_nucleo_comum_vem_com_quantos_de_quantos_e_sem_a_lista()
    {
        var (engine, _) = Screens();

        var result = Ask(Server(engine), "entryPoints");

        var structured = Valid(result);
        var button = ByFile(structured["entryPoints"]!)[Button];
        Assert.Equal((5, "core", true, 5), (button["reachedBy"]!.GetValue<int>(), button["band"]!.GetValue<string>(), button["summarized"]!.GetValue<bool>(), button["omitted"]!.GetValue<int>()));
        Assert.Empty(button["entryPoints"]!.AsArray());
        Assert.Contains($"- {Button}: núcleo comum, 5 de 5 (lista resumida: não separa capacidade)", TextOf(result));
        Assert.Contains("common_core", Kinds(structured));
    }

    [Fact]
    public void O_teto_corta_a_lista_de_um_arquivo_partilhado_e_o_corte_e_dito_no_arquivo_e_no_total()
    {
        var (engine, _) = Screens();

        var result = Ask(Server(engine), "entryPoints");

        var found = Valid(result)["entryPoints"]!;
        var orders = ByFile(found)[Orders];
        Assert.Equal((3, "shared", false, 1), (orders["reachedBy"]!.GetValue<int>(), orders["band"]!.GetValue<string>(), orders["summarized"]!.GetValue<bool>(), orders["omitted"]!.GetValue<int>()));
        Assert.Equal(2, orders["entryPoints"]!.AsArray().Count);
        var cut = found["cut"]!;
        Assert.Equal((2, 1, 1, 6, 0), (cut["limit"]!.GetValue<int>(), cut["summarized"]!.GetValue<int>(), cut["listsCut"]!.GetValue<int>(), cut["omitted"]!.GetValue<int>(), cut["withheld"]!.GetValue<int>()));
        Assert.Contains($"- {Orders}: partilhado, 3 de 5: page /compras, page /pedidos e mais 1", TextOf(result));
    }

    [Fact]
    public void Os_pontos_cegos_dizem_que_o_fecho_e_por_arquivo_e_que_o_indice_de_pasta_infla_o_alcance()
    {
        var (engine, _) = Screens();

        var result = Ask(Server(engine), "entryPoints");

        var structured = Valid(result);
        var kinds = Kinds(structured);
        Assert.Contains("file_closure", kinds);
        Assert.Contains("reexport_inflation", kinds);
        Assert.Contains("unreached_files", kinds);
        Assert.Equal(kinds.Count, structured["blindSpots"]!.AsArray().Select(spot => spot!.ToJsonString()).Distinct().Count());
        // O que o levantamento não enxerga no projeto (quais frameworks têm leitor, bordas) fica dentro do campo, fora do orçamento de texto dos dependentes.
        var survey = Kinds(structured["entryPoints"]!);
        Assert.Contains("readers_only", survey);
        Assert.Contains("boundaries_not_read", survey);
        Assert.DoesNotContain("readers_only", kinds);
        Assert.Empty(survey.Intersect(EntryReachBlindSpots.Leading));
        var text = TextOf(result);
        Assert.Contains("## Pontos de entrada (fecho por arquivo, não por chamada; 5 com fecho; núcleo comum é estar em 5 ou mais)", text);
        Assert.Contains($"- {Routes}: declara 5; nenhum o alcança", text);
        Assert.Contains("2 arquivo(s) fora do fecho de todo ponto de entrada: isso não prova que nenhuma tela os usa.", text);
        Assert.Contains("Um caminho que passa por um arquivo de índice de pasta", text);
        Assert.Contains("O fecho é por arquivo", text);
        Assert.Contains("o fecho por arquivo não separa", text);
        Assert.Contains($"Mais {survey.Count} ponto(s) cego(s) sobre como os pontos de entrada são lidos: só no JSON (entryPoints.blindSpots).", text);
        Assert.DoesNotContain("Só são lidas as rotas de React Router", text);
    }

    [Fact]
    public void Com_capabilities_cada_ponto_de_entrada_listado_traz_a_capacidade_candidata_e_o_pedido_ja_inclui_os_pontos_de_entrada()
    {
        var (engine, _) = Screens();

        var result = Ask(Server(engine), "capabilities");

        var structured = Valid(result);
        var listed = structured["entryPoints"]!["listed"]!.AsArray().ToDictionary(item => item!["id"]!.GetValue<string>(), item => item!["capability"]!);
        Assert.Single(engine.Requests);
        Assert.Equal(3, listed.Count);
        Assert.All(listed, item => Assert.Equal(("capability:" + item.Key, "candidate"), (item.Value["id"]!.GetValue<string>(), item.Value["state"]!.GetValue<string>())));
        var reports = listed[ReportsEntry];
        Assert.Equal((Reports, "module", 0), (reports["origin"]!["file"]!.GetValue<string>(), reports["origin"]!["basis"]!.GetValue<string>(), reports["sharedOrigin"]!.GetValue<int>()));
        Assert.Equal((8, 2, 5, 1), (reports["closure"]!["files"]!.GetValue<int>(), reports["closure"]!["exclusive"]!.GetValue<int>(), reports["closure"]!["shared"]!.GetValue<int>(), reports["closure"]!["core"]!.GetValue<int>()));
        Assert.Equal(1, listed[ComprasEntry]["sharedOrigin"]!.GetValue<int>());
        Assert.Contains(ImpactEntryReach.CandidatesOnly, Limitations(structured));
        Assert.Contains("A capacidade candidata de cada ponto de entrada listado está no JSON (entryPoints.listed).", TextOf(result));
    }

    [Fact]
    public void O_resto_da_resposta_e_o_mesmo_com_e_sem_o_pedido()
    {
        var (engine, _) = Screens();
        var server = Server(engine);

        var plain = Valid(Impact(server, new JsonObject { ["target"] = Button, ["depth"] = 2, ["include"] = new JsonArray("tests") }));
        var with = Valid(Impact(server, new JsonObject { ["target"] = Button, ["depth"] = 2, ["include"] = new JsonArray("tests", "capabilities") }));

        with.Remove("entryPoints");
        // Os pontos cegos e as limitações só ganham frases no fim, sem repetir as que a travessia já disse; todo o resto é igual.
        foreach (var grown in new[] { "blindSpots", "limitations" })
        {
            var before = plain[grown]!.AsArray().Select(item => item!.ToJsonString()).ToList();
            Assert.Equal(before, with[grown]!.AsArray().Select(item => item!.ToJsonString()).Take(before.Count));
            plain.Remove(grown);
            with.Remove(grown);
        }
        Assert.Equal(plain.ToJsonString(), with.ToJsonString());
    }

    [Fact]
    public void Ponto_de_entrada_cuja_origem_as_regras_do_projeto_barram_sai_da_lista_e_conta_como_retido()
    {
        var (engine, _) = Screens();
        _project.Write("gerado/Tela.tsx", "export const Tela = 1;\n");
        engine.Answer!["capabilities"]!.AsArray().Single(item => item!["entryPoint"]!["id"]!.GetValue<string>() == ComprasEntry)!["origin"]!["file"] = "gerado/Tela.tsx";

        var result = Ask(Server(engine), "capabilities");

        var found = Valid(result)["entryPoints"]!;
        var orders = ByFile(found)[Orders];
        Assert.Equal(OrdersEntry, Assert.Single(orders["entryPoints"]!.AsArray())!["id"]!.GetValue<string>());
        Assert.Equal((3, 2), (orders["reachedBy"]!.GetValue<int>(), orders["omitted"]!.GetValue<int>()));
        Assert.Equal(1, found["cut"]!["withheld"]!.GetValue<int>());
        Assert.DoesNotContain("gerado/Tela.tsx", result.ToJsonString());
        Assert.DoesNotContain("/compras", found.ToJsonString());
        Assert.DoesNotContain("page /compras", TextOf(result));
    }

    [Fact]
    public void Se_o_motor_nao_responde_o_campo_diz_que_nao_foi_calculado_sem_derrubar_o_impacto()
    {
        var (engine, _) = Screens();
        var broken = EntryReachClientTests.Fixture("valid", "nucleo-proprio-e-partilhado");
        broken.Remove("blindSpots");

        foreach (var answer in new[] { null, broken })
        {
            engine.Answer = answer;

            var result = Ask(Server(engine), "entryPoints");

            var structured = Valid(result);
            Assert.False(structured["entryPoints"]!["answered"]!.GetValue<bool>());
            Assert.Empty(structured["entryPoints"]!["files"]!.AsArray());
            Assert.Contains(ImpactEntryReach.Unanswered, Limitations(structured));
            Assert.NotEmpty(structured["dependents"]!.AsArray());
            Assert.DoesNotContain("## Pontos de entrada", TextOf(result));
        }
    }

    [Fact]
    public void O_total_de_pontos_de_entrada_listados_tem_teto_e_o_que_passa_dele_conta_como_omitido()
    {
        var (engine, _) = Screens();
        var template = engine.Answer!["capabilities"]![0]!;
        var files = new[] { Button, ButtonTest, Reports, Orders, Routes };
        var answer = (JsonObject)engine.Answer.DeepClone();
        var capabilities = new JsonArray();
        var listed = new JsonArray();
        // Cinco arquivos, dez pontos de entrada diferentes em cada: cinquenta distintos, acima do teto de quarenta da resposta.
        foreach (var (file, at) in files.Select((file, at) => (file, at)))
        {
            var hits = new JsonArray();
            for (var n = 0; n < 10; n++)
            {
                var capability = (JsonObject)template.DeepClone();
                var id = $"entry_point:{Routes}#ep:page /tela-{at}-{n}";
                capability["id"] = "capability:" + id;
                capability["entryPoint"]!["id"] = id;
                capability["entryPoint"]!["path"] = $"/tela-{at}-{n}";
                capabilities.Add(capability);
                hits.Add(new JsonObject { ["capability"] = "capability:" + id, ["distance"] = 1, ["strength"] = "strong" });
            }
            listed.Add(new JsonObject
            {
                ["file"] = file, ["state"] = "read", ["declares"] = 0, ["reachedBy"] = 10, ["band"] = "shared", ["summarized"] = false, ["entryPoints"] = hits,
                ["cut"] = new JsonObject { ["omitted"] = 0, ["limit"] = 10 }
            });
        }
        answer["population"] = 100;
        answer["coreAt"] = 90;
        answer["files"] = listed;
        answer["capabilities"] = capabilities;
        engine.Answer = answer;

        var found = Valid(Ask(Server(engine), "entryPoints"))["entryPoints"]!;

        var hitsShown = found["files"]!.AsArray().SelectMany(file => file!["entryPoints"]!.AsArray().Select(hit => hit!["id"]!.GetValue<string>())).ToList();
        Assert.Equal(ImpactEntryReach.MaxListed, found["listed"]!.AsArray().Count);
        Assert.Equal(ImpactEntryReach.MaxListed, hitsShown.Distinct().Count());
        Assert.Equal(10, found["cut"]!["omitted"]!.GetValue<int>());
        Assert.Equal(1, found["cut"]!["listsCut"]!.GetValue<int>());
        Assert.Contains(found["files"]!.AsArray(), file => file!["omitted"]!.GetValue<int>() == 10 && file["entryPoints"]!.AsArray().Count == 0 && !file["summarized"]!.GetValue<bool>());
    }

    [Fact]
    public void Junto_de_tests_e_attention_todos_os_pedidos_valem_e_um_nome_fora_do_vocabulario_continua_sendo_erro()
    {
        var (engine, attention) = Screens();
        var server = Server(engine);

        var all = Valid(Ask(server, "tests", "attention", "entryPoints", "capabilities"));
        var invalid = Ask(server, "entryPoints", "risco");

        Assert.NotNull(all["attention"]);
        Assert.NotEmpty(all["tests"]!.AsArray());
        Assert.NotNull(all["entryPoints"]!["listed"]![0]!["capability"]);
        Assert.Single(attention.Requests);
        Assert.True(invalid["isError"]!.GetValue<bool>());
        Assert.Contains("'include'", TextOf(invalid));
        Assert.Contains("'capabilities'", TextOf(invalid));
    }

    [Fact]
    public void Nenhum_campo_dos_pontos_de_entrada_e_probabilidade_nota_ou_percentual_de_migracao()
    {
        var (engine, _) = Screens();

        var structured = Valid(Ask(Server(engine), "capabilities"));

        McpBrainAttentionTests.AssertNoProbability(structured["entryPoints"], "$.entryPoints");
        Assert.Empty(EntryReachClientTests.Claims(structured["entryPoints"], "$.entryPoints"));
        Assert.Empty(EntryReachClientTests.Claims(Declared(ImpactTool.Schema()["properties"]!["entryPoints"]!), "$.entryPoints"));
        Assert.NotEmpty(structured["blindSpots"]!.AsArray());
    }

    [Fact]
    public void A_varredura_de_campo_proibido_falha_se_o_campo_existir_no_contrato_ou_na_resposta()
    {
        var schema = (JsonObject)ImpactTool.Schema()["properties"]!["entryPoints"]!.DeepClone();
        schema["properties"]!["files"]!["items"]!["properties"]!["migrationPercent"] = new JsonObject { ["type"] = "integer" };

        Assert.Equal(["$.files.migrationPercent"], EntryReachClientTests.Claims(Declared(schema), "$"));
        Assert.Equal(["$.probability"], EntryReachClientTests.Claims(new JsonObject { ["probability"] = 1 }, "$"));
        Assert.Equal(["$.share"], EntryReachClientTests.Claims(new JsonObject { ["share"] = 0.4 }, "$"));
    }

    // Os nomes de campo que um schema declara, na forma de um objeto com as mesmas chaves: é o que a varredura de campo proibido lê.
    private static JsonNode Declared(JsonNode schema)
    {
        var node = schema["items"] ?? schema;
        return node["properties"] is JsonObject properties ? new JsonObject(properties.Select(pair => KeyValuePair.Create(pair.Key, (JsonNode?)Declared(pair.Value!)))) : new JsonObject();
    }
}
