using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Planning;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Planning;

namespace Mariliz.Application.Tests;

// O contrato dos métodos planning.*: validação dos parâmetros e o formato que a tela vai ler (fixtures em contracts/fixtures/golden).
public sealed class PlanningContractTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly PlanningRequestHandler _handler;
    private readonly WorkspaceAuthorizer _workspace;

    public PlanningContractTests()
    {
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = workspace.Authorize(_project.Root).Project!.ProjectId;
        _project.Git("init", "-b", "main");
        _project.Write("src/Billing/Invoice.cs", "class Invoice {}\n");
        _project.Write("web/Checkout/Cart.tsx", "export const Cart = 1;\n");
        _workspace = workspace;
        var signals = new ProjectPlanningSignals(workspace, new TestFilesFactory(), new SystemProcessRunner());
        _handler = new PlanningRequestHandler(new PlanningService(workspace, signals, new FilePlanStore(_project.DataDir), new FakeClock()));
    }

    public void Dispose() => _project.Dispose();

    private const string Criteria = "Descrição suficiente para o planejamento.\n\nCritérios de aceite:\n- a nota sai com o total certo\n- o total é conferido";

    private static JsonObject Item(string key, string text = Criteria, JsonArray? links = null, string status = "To Do") => new()
    {
        ["key"] = key, ["title"] = $"Tarefa {key}", ["type"] = "Task", ["priority"] = "Medium", ["status"] = status,
        ["statusCategory"] = status == "Done" ? "done" : "todo", ["text"] = text, ["links"] = links ?? []
    };

    private static JsonObject Link(string type, string direction, string key) => new() { ["type"] = type, ["direction"] = direction, ["key"] = key };

    private JsonObject Params(JsonObject body) { body["projectId"] = _projectId; return body; }

    private Task<JsonObject> Call(string method, JsonObject body) => _handler.HandleAsync(method, new RequestParams(Params(body)), CancellationToken.None);

    private static JsonObject Normalized(JsonNode node, string projectId)
    {
        var text = node.ToJsonString().Replace(projectId, "p-000000000000");
        text = Regex.Replace(text, "pln-[0-9a-f]{12}", "pln-000000000000");
        text = Regex.Replace(text, "[0-9a-f]{64}", new string('0', 64));
        return JsonNode.Parse(text)!.AsObject();
    }

    private async Task<JsonObject> Scenario()
    {
        var response = await Call(ProtocolMethods.PlanningAnalyze, new JsonObject
        {
            ["items"] = new JsonArray(
                Item("ABC-1", Criteria + "\nMexe em src/Billing/Invoice.cs.", [Link("blocks", "outward", "ABC-3")]),
                Item("ABC-2", Criteria + "\nMexe em web/Checkout/Cart.tsx."),
                Item("ABC-3", links: [Link("blocks", "inward", "ABC-1")]),
                Item("ABC-4", "curto"),
                Item("ABC-5", Criteria + "\nTambém em web/Checkout/Cart.tsx.")),
            ["options"] = new JsonObject { ["maxParallel"] = 2 }
        });
        return response;
    }

    [Fact]
    public async Task Analisar_devolve_o_plano_com_o_que_a_tela_precisa_ler()
    {
        var response = await Scenario();

        Assert.True(response["created"]!.GetValue<bool>());
        var plan = response["plan"]!.AsObject();
        Assert.Equal("planning.plan.v1", plan["contract"]!.GetValue<string>());
        Assert.Equal(1, plan["version"]!.GetValue<int>());
        Assert.Equal("proposed", plan["status"]!.GetValue<string>());
        var items = plan["content"]!["items"]!.AsArray().ToDictionary(item => item!["key"]!.GetValue<string>(), item => item!.AsObject());
        Assert.Equal("blocked", items["ABC-4"]["classification"]!.GetValue<string>());
        Assert.Equal("dependent", items["ABC-3"]["classification"]!.GetValue<string>());
        Assert.Equal("conflicting", items["ABC-2"]["classification"]!.GetValue<string>());
        // Quem libera outra tarefa não depende de ninguém: a dependente é a ABC-3.
        Assert.Equal("independent", items["ABC-1"]["classification"]!.GetValue<string>());

        GoldenFixtures.Check("planning-analyze", Normalized(response, _projectId));
    }

    // Com o mapa do índice respondendo: testes a rodar e dependentes separados, a distância de cada um, os pontos cegos e o alcance. É o contrato novo; os golden sem
    // mapa acima seguem como estão (quem lia o contrato antigo continua lendo, os campos novos só aparecem quando o mapa foi lido).
    [Fact]
    public async Task Analisar_com_o_mapa_devolve_os_testes_a_rodar_os_pontos_cegos_e_o_alcance()
    {
        _project.Write("src/Billing/Checkout.cs", "class Checkout { Invoice i; }\n");
        _project.Write("src/Billing/Report.cs", "class Report { Checkout c; }\n");
        _project.Write("tests/InvoiceTests.cs", "class InvoiceTests { Invoice i; }\n");
        var map = new FakeMap();
        map.Dependents["src/Billing/Invoice.cs"] = ([("src/Billing/Checkout.cs", "imports"), ("tests/InvoiceTests.cs", "tests")], false);
        map.Dependents["src/Billing/Checkout.cs"] = ([("src/Billing/Report.cs", "uses")], false);
        map.Confidence[("src/Billing/Checkout.cs", "src/Billing/Report.cs")] = MapConfidence.Inferred;
        var files = new TestFilesFactory();
        var search = new ProjectIndexSearch(files, new FileDecisionStore(_project.DataDir), map, _project.DataDir);
        var signals = new ProjectPlanningSignals(_workspace, files, new SystemProcessRunner(), search, new ProjectImpact(files, map, _project.DataDir));
        var handler = new PlanningRequestHandler(new PlanningService(_workspace, signals, new FilePlanStore(_project.DataDir), new FakeClock()));

        var response = await handler.HandleAsync(ProtocolMethods.PlanningAnalyze, new RequestParams(Params(new JsonObject
        {
            ["items"] = new JsonArray(Item("ABC-1", Criteria + "\nMexe em src/Billing/Invoice.cs.")),
            ["options"] = new JsonObject { ["maxParallel"] = 2 }
        })), CancellationToken.None);

        var files1 = response["plan"]!["content"]!["items"]![0]!["files"]!.AsObject();
        Assert.Equal(["src/Billing/Checkout.cs", "src/Billing/Report.cs"], files1["impacted"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal("tests/InvoiceTests.cs", Assert.Single(files1["tests"]!.AsArray())!["path"]!.GetValue<string>());
        Assert.NotEmpty(files1["blindSpots"]!.AsArray());
        Assert.Equal(2, files1["reach"]!["depth"]!.GetValue<int>());
        GoldenFixtures.Check("planning-analyze-impact", Normalized(response, _projectId));
    }

    [Fact]
    public async Task Versoes_aprovar_e_ajustar_seguem_o_formato_combinado()
    {
        var analyzed = await Scenario();
        var planId = analyzed["plan"]!["planId"]!.GetValue<string>();
        var hash = analyzed["plan"]!["contentHash"]!.GetValue<string>();

        var adjusted = await Call(ProtocolMethods.PlanningAdjust, new JsonObject { ["planId"] = planId, ["baseVersion"] = 1, ["remove"] = new JsonArray("ABC-4") });
        Assert.Equal(2, adjusted["plan"]!["version"]!.GetValue<int>());
        Assert.Equal(1, adjusted["plan"]!["parentVersion"]!.GetValue<int>());
        GoldenFixtures.Check("planning-adjust", Normalized(adjusted, _projectId));

        var versions = await Call(ProtocolMethods.PlanningVersions, new JsonObject { ["planId"] = planId });
        Assert.Equal(["superseded", "proposed"], versions["versions"]!.AsArray().Select(version => version!["status"]!.GetValue<string>()));
        GoldenFixtures.Check("planning-versions", Normalized(versions, _projectId));

        var latestOfEach = await Call(ProtocolMethods.PlanningVersions, new JsonObject());
        Assert.Single(latestOfEach["versions"]!.AsArray());

        var stale = await Assert.ThrowsAsync<EngineException>(() => Call(ProtocolMethods.PlanningApprove, new JsonObject { ["planId"] = planId, ["version"] = 1, ["contentHash"] = hash }));
        Assert.Equal(PlanErrors.Superseded, stale.Code);

        var current = adjusted["plan"]!["contentHash"]!.GetValue<string>();
        var approved = await Call(ProtocolMethods.PlanningApprove, new JsonObject { ["planId"] = planId, ["version"] = 2, ["contentHash"] = current });
        Assert.Equal("approved", approved["plan"]!["status"]!.GetValue<string>());
        GoldenFixtures.Check("planning-approve", Normalized(approved, _projectId));

        var fetched = await Call(ProtocolMethods.PlanningGet, new JsonObject { ["planId"] = planId });
        Assert.Equal(2, fetched["plan"]!["version"]!.GetValue<int>());
        var first = await Call(ProtocolMethods.PlanningGet, new JsonObject { ["planId"] = planId, ["version"] = 1 });
        Assert.Equal("superseded", first["plan"]!["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Repetir_o_analisar_devolve_o_mesmo_plano_com_created_falso()
    {
        var first = await Scenario();
        var again = await Scenario();

        Assert.False(again["created"]!.GetValue<bool>());
        Assert.Equal(first["plan"]!["planId"]!.GetValue<string>(), again["plan"]!["planId"]!.GetValue<string>());
    }

    [Theory]
    [MemberData(nameof(BadRequests))]
    public async Task Pedido_mal_formado_e_recusado_com_o_motivo(string method, string patch, string expected)
    {
        var body = JsonNode.Parse(patch)!.AsObject();
        var error = await Assert.ThrowsAsync<ParamException>(() => Call(method, body));
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    public static TheoryData<string, string, string> BadRequests() => new()
    {
        { ProtocolMethods.PlanningAnalyze, "{}", "items" },
        { ProtocolMethods.PlanningAnalyze, "{\"items\":[]}", "items" },
        { ProtocolMethods.PlanningAnalyze, "{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"},{\"key\":\"ABC-1\",\"title\":\"b\"}]}", "ABC-1" },
        { ProtocolMethods.PlanningAnalyze, "{\"items\":[{\"key\":\"../x\",\"title\":\"a\"}]}", "key" },
        { ProtocolMethods.PlanningAnalyze, "{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\",\"links\":[{\"type\":\"blocks\",\"direction\":\"sideways\",\"key\":\"ABC-2\"}]}]}", "direction" },
        { ProtocolMethods.PlanningAnalyze, "{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"}],\"options\":{\"maxParallel\":99}}", "maxParallel" },
        { ProtocolMethods.PlanningAdjust, "{\"planId\":\"pln-000000000000\",\"remove\":[\"ABC-1\"]}", "baseVersion" },
        { ProtocolMethods.PlanningAdjust, "{\"planId\":\"pln-000000000000\",\"baseVersion\":1}", "add" },
        { ProtocolMethods.PlanningApprove, "{\"planId\":\"pln-000000000000\",\"contentHash\":\"x\"}", "version" },
        { ProtocolMethods.PlanningGet, "{\"planId\":\"pln-000000000000\",\"version\":0}", "version" },
        { ProtocolMethods.PlanningGet, "{}", "planId" }
    };

    // Parâmetros hostis em todas as rotas: a resposta é um erro de validação ou do motor, nunca uma exceção de outro tipo (que o protocolo
    // devolveria como INTERNAL_ERROR). Rotas que ignoram os campos estranhos (como a lista de versões) podem responder normalmente.
    [Theory]
    [InlineData("{\"items\":null}")]
    [InlineData("{\"items\":\"texto\"}")]
    [InlineData("{\"items\":{\"key\":\"ABC-1\"}}")]
    [InlineData("{\"items\":[null]}")]
    [InlineData("{\"items\":[1,2,3]}")]
    [InlineData("{\"items\":[[]]}")]
    [InlineData("{\"items\":[{\"key\":null,\"title\":null}]}")]
    [InlineData("{\"items\":[{\"key\":12,\"title\":[]}]}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\",\"links\":\"x\"}]}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\",\"links\":[null,1,{}]}]}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\",\"subtasks\":{\"a\":1},\"labels\":[{}]}]}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"}],\"options\":\"x\"}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"}],\"options\":{\"maxParallel\":\"dois\",\"effortHistory\":5}}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"}],\"options\":{\"effortHistory\":[null,{\"type\":1,\"hours\":\"x\"}]}}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"}],\"planId\":123,\"baseVersion\":\"1\"}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"}],\"baseVersion\":-5}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"}],\"baseVersion\":99999999999}")]
    [InlineData("{\"planId\":null,\"version\":null,\"contentHash\":null,\"add\":null,\"remove\":null,\"baseVersion\":null}")]
    [InlineData("{\"planId\":[],\"version\":{},\"contentHash\":[],\"add\":\"x\",\"remove\":\"x\",\"baseVersion\":[]}")]
    [InlineData("{\"planId\":\"../../etc\",\"version\":1,\"contentHash\":\"x\",\"add\":[],\"remove\":[\"ABC-1\"],\"baseVersion\":1}")]
    [InlineData("{\"planId\":\"pln-000000000000\",\"version\":1.5,\"contentHash\":\"x\",\"baseVersion\":1.5,\"remove\":[null,1,{}]}")]
    public async Task Parametros_hostis_em_qualquer_rota_nunca_derrubam_com_excecao_de_outro_tipo(string json)
    {
        foreach (var method in ProtocolMethods.Planning)
        {
            var body = JsonNode.Parse(json)!.AsObject();
            var error = await Record.ExceptionAsync(() => Call(method, body));
            Assert.True(error is null or ParamException or EngineException, $"{method}: {error?.GetType().Name}: {error?.Message}");
        }
    }

    // Na análise, qualquer campo hostil é recusado e nenhum plano chega ao disco.
    [Theory]
    [InlineData("{\"items\":null}")]
    [InlineData("{\"items\":\"texto\"}")]
    [InlineData("{\"items\":{\"key\":\"ABC-1\"}}")]
    [InlineData("{\"items\":[null]}")]
    [InlineData("{\"items\":[1,2,3]}")]
    [InlineData("{\"items\":[[]]}")]
    [InlineData("{\"items\":[{\"key\":null,\"title\":null}]}")]
    [InlineData("{\"items\":[{\"key\":12,\"title\":[]}]}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\",\"links\":\"x\"}]}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\",\"links\":[null,1,{}]}]}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\",\"subtasks\":{\"a\":1},\"labels\":[{}]}]}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"}],\"options\":\"x\"}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"}],\"options\":{\"maxParallel\":\"dois\",\"effortHistory\":5}}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"}],\"options\":{\"effortHistory\":[null,{\"type\":1,\"hours\":\"x\"}]}}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"}],\"planId\":123,\"baseVersion\":\"1\"}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"}],\"baseVersion\":-5}")]
    [InlineData("{\"items\":[{\"key\":\"ABC-1\",\"title\":\"a\"}],\"baseVersion\":99999999999}")]
    public async Task Analisar_recusa_o_campo_hostil_e_nao_grava_plano(string json)
    {
        var body = JsonNode.Parse(json)!.AsObject();
        var error = await Record.ExceptionAsync(() => Call(ProtocolMethods.PlanningAnalyze, body));
        Assert.True(error is ParamException or EngineException, $"{error?.GetType().Name ?? "respondeu sem erro"}: {error?.Message}");
        Assert.False(Directory.Exists(Path.Combine(_project.DataDir, "projects", _projectId, "planning")), "um pedido hostil não pode gravar plano");
    }

    [Fact]
    public async Task Texto_enorme_e_listas_acima_do_limite_sao_recusados()
    {
        var huge = new JsonObject { ["items"] = new JsonArray(Item("ABC-1", new string('A', 100_000))) };
        await Assert.ThrowsAsync<ParamException>(() => Call(ProtocolMethods.PlanningAnalyze, huge));

        var many = new JsonArray();
        for (var number = 1; number <= 101; number++) many.Add(Item($"ABC-{number}"));
        await Assert.ThrowsAsync<ParamException>(() => Call(ProtocolMethods.PlanningAnalyze, new JsonObject { ["items"] = many }));

        var longKey = new JsonObject { ["items"] = new JsonArray(Item(new string('K', 200))) };
        await Assert.ThrowsAsync<ParamException>(() => Call(ProtocolMethods.PlanningAnalyze, longKey));
        Assert.False(Directory.Exists(Path.Combine(_project.DataDir, "projects", _projectId, "planning")));
    }

    [Fact]
    public void Os_metodos_do_planejamento_estao_na_lista_do_protocolo_e_os_lentos_tem_prazo_proprio()
    {
        Assert.Equal(5, ProtocolMethods.Planning.Count);
        Assert.Contains(ProtocolMethods.PlanningAnalyze, ProtocolMethods.Slow);
        Assert.Contains(ProtocolMethods.PlanningAdjust, ProtocolMethods.Slow);
        Assert.True(ProtocolDeadlines.ByMethod.ContainsKey(ProtocolMethods.PlanningAnalyze));
        Assert.DoesNotContain(ProtocolMethods.PlanningApprove, ProtocolMethods.Slow);
    }
}
