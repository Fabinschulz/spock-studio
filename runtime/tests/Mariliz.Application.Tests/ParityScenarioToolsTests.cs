using System.Text.Json.Nodes;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Mcp;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// Entrega 5.11 no modo Sessão: o agente escreve os cenários de caixa-preta de um par, o motor só confere, e quem manda executar é a pessoa.
// Nada daqui executa nem grava. As respostas do runtime de IA são as fixtures do contrato, e os projetos são pastas temporárias.
public sealed class ParityScenarioToolsTests : IDisposable
{
    private const string ScenariosFile = ".spock/parity-scenarios.json";
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);

    private readonly TempProject _legacy = new();
    private readonly TempProject _modern = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly ParitySpaceClientTests.FakeRuntime _runtime = new();
    private readonly MemoryAudit _audit = new();
    private readonly ModernizationPairService _pairs;
    private readonly ModernizationParityService _parity;
    private readonly ModernizationPair _pair;
    private string _states = "sem-declaracao";

    public ParityScenarioToolsTests()
    {
        var clock = new FakeClock { UtcNow = Now };
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(DataDir));
        var legacyId = _workspace.Authorize(_legacy.Root).Project!.ProjectId;
        var modernId = _workspace.Authorize(_modern.Root).Project!.ProjectId;
        var declarations = new FileParityDeclarationStore(DataDir);
        var observations = new FileParityObservationStore(DataDir);
        _runtime.Reply = request => request.Text("schema") switch
        {
            ParityStateWire.StartSchema => States(request),
            "ai.parity.match.start.v1" => With(request, ParityMatchClientTests.Ack("lido")),
            _ => With(request, ParitySpaceClientTests.Ack(request.Text("action") == ParityActions.Drop ? "apagado" : "pronto"))
        };
        _pairs = new ModernizationPairService(_workspace, new FileModernizationPairStore(DataDir), clock, new ParitySpaceClient(_runtime, DataDir),
            new ParityMatchClient(_runtime, DataDir), declarations, observations);
        _parity = new ModernizationParityService(_pairs, declarations, new ParityStateClient(_runtime, DataDir), clock,
            new ParityObservationReader(observations, new FileAssessmentStore(DataDir)));
        _pair = _pairs.Require(_pairs.Create(legacyId, modernId).Id);
        _runtime.Seen.Clear();
    }

    private string DataDir => _legacy.DataDir;

    public void Dispose()
    {
        _legacy.Dispose();
        _modern.Dispose();
    }

    private static JsonObject With(JsonObject request, JsonObject ack)
    {
        ack["parityId"] = request.Text("parityId");
        ack["pairId"] = request.Text("pairId");
        foreach (var role in new[] { ParityRoles.Legacy, ParityRoles.Modern })
            ack["sides"]![role]!["projectId"] = request["sides"]![role]!["projectId"]!.GetValue<string>();
        return ack;
    }

    private JsonObject States(JsonObject request)
    {
        var ack = With(request, ParityStateClientTests.Ack(_states));
        if (ack["cut"] is JsonObject cut) cut["limit"] = request["limit"]!.GetValue<int>();
        return ack;
    }

    private ParityScenarioTools Tools(string? workingDirectory = null, params string[] scope) => new(
        () => _workspace, new LocalProjectFilesFactory(), _ => new ModernizationParityReader(_pairs, _parity), workingDirectory ?? _modern.Root,
        McpScope.Of(scope.Length == 0 ? new[] { _pair.LegacyProjectId, _pair.ModernProjectId } : scope), _audit);

    private static Task<McpReply> Call(ParityScenarioTools tools, string name, JsonObject? arguments = null) =>
        McpContracts.ReplyAsync(tools.Tools().Single(tool => tool.Info.Name == name), new McpCall(arguments ?? [], "teste", CancellationToken.None));

    private Task<McpReply> Prepare() => Call(Tools(), ParityScenarioTools.PrepareTool);

    private Task<McpReply> Check() => Call(Tools(), ParityScenarioTools.CheckTool);

    // Os pares da fixture: dois que sustentam presença e dois em aberto, que só a pessoa confirma.
    private static (string Legacy, string Modern) PairOf(string role, int skip = 0)
    {
        var item = ParityStateClientTests.Ack("sem-declaracao")["items"]!.AsArray()
            .Where(item => item!["counterparts"]!.AsArray().Any(pair => pair!["role"]?.GetValue<string>() == role)).Skip(skip).First()!;
        return (item["capability"]!["id"]!.GetValue<string>(), item["counterparts"]![0]!["modern"]!["id"]!.GetValue<string>());
    }

    private void Write(params (string Id, string Legacy, string Modern)[] scenarios) => _modern.Write(ScenariosFile, new JsonObject
    {
        ["contract"] = ParityScenarioContract.Version,
        ["pairId"] = _pair.Id,
        ["scenarios"] = new JsonArray([.. scenarios.Select(scenario => (JsonNode)new JsonObject
        {
            ["id"] = scenario.Id, ["title"] = $"Cenário {scenario.Id}", ["legacy"] = scenario.Legacy, ["modern"] = scenario.Modern,
            ["steps"] = new JsonArray(new JsonObject { ["kind"] = "request", ["method"] = "GET", ["path"] = "/api/estado", ["status"] = 200 })
        })])
    }.ToJsonString());

    [Fact]
    public async Task Preparar_entrega_os_pares_que_sustentam_o_formato_e_onde_gravar_sem_gravar_nem_executar()
    {
        var reply = await Prepare();

        var path = Path.Combine(_modern.Root, ".spock", "parity-scenarios.json");
        var body = reply.Structured!;
        Assert.Equal((path, ParityScenarioContract.Version, ParityScenarioContract.RouteMarker), (body.Text("scenariosPath"), body.Text("contract"), body.Text("routeMarker")));
        Assert.Equal((_pair.Id, _pair.ModernProjectId, _pair.LegacyProjectId), (body.Text("pairId"), body.Text("projectId"), body.Text("legacyProjectId")));
        Assert.True(body["parityReady"]!.GetValue<bool>());
        // Só os pares que sustentam presença: um candidato com cenário verde não valida nada.
        Assert.Equal(
            [PairOf(ParityCounterpartRoles.Sustains), PairOf(ParityCounterpartRoles.Sustains, 1)],
            body["capabilities"]!.AsArray().Select(pair => (pair!["legacy"]!["id"]!.GetValue<string>(), pair["modern"]!["id"]!.GetValue<string>())));
        Assert.All(body["capabilities"]!.AsArray(), pair => Assert.Equal((0, 0), (pair!["passed"]!.GetValue<int>(), pair["failed"]!.GetValue<int>())));
        Assert.Null(body["existing"]);
        Assert.Contains(path, reply.Text);
        Assert.Contains("só a pessoa manda executar", reply.Text);
        Assert.Contains("não declara resultado", body.Text("guide"));
        // Nada foi gravado em nenhum dos dois projetos, e o runtime de IA só foi lido.
        Assert.False(File.Exists(path));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_legacy.Root));
        Assert.All(_runtime.Seen, request => Assert.Equal(ParityMatchActions.Read, request.Text("action")));
        Assert.All(Tools().Tools(), tool => Assert.True(tool.Info.ReadOnly && !tool.Info.OpenWorld));
    }

    // O exemplo do guia é o primeiro que o agente copia: se o motor o recusasse, o guia estaria mentindo.
    [Fact]
    public async Task O_exemplo_do_guia_passa_na_conferencia()
    {
        var guide = (await Prepare()).Structured!.Text("guide");
        var start = guide.IndexOf("```json", StringComparison.Ordinal) + "```json".Length;
        _modern.Write(ScenariosFile, guide[start..guide.IndexOf("```", start, StringComparison.Ordinal)]);

        var reply = await Check();

        Assert.True(reply.Structured!["valid"]!.GetValue<bool>(), reply.Text);
        // Os ids do exemplo são um lembrete, não capacidades: o aviso diz que o resultado não contaria.
        Assert.Equal("LEGACY_CAPABILITY_UNKNOWN", reply.Structured["notes"]![0]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Conferir_diz_o_que_falta_cada_problema_e_depois_que_so_a_pessoa_executa()
    {
        var nothing = await Check();
        var (legacy, modern) = PairOf(ParityCounterpartRoles.Sustains);
        Write(("lista", legacy, " "));
        var failing = await Check();
        Write(("lista", legacy, modern), ("detalhe", legacy, modern));
        var passing = await Check();
        var existing = await Prepare();

        Assert.Contains("Nenhum cenário gravado em", nothing.Text);
        Assert.False(nothing.Structured!["found"]!.GetValue<bool>());
        Assert.False(failing.Structured!["valid"]!.GetValue<bool>());
        Assert.Equal((ParityScenarioProblems.Capability, "scenarios[0]"), (failing.Structured["problems"]![0]!.AsObject().Text("code"), failing.Structured["problems"]![0]!.AsObject().Text("where")));
        Assert.Equal("not_checked", failing.Structured.Text("capabilities"));
        Assert.Null(failing.Structured["hash"]);
        Assert.True(passing.Structured!["valid"]!.GetValue<bool>());
        Assert.Equal((2, 2, 0, "checked"), (passing.Structured["scenarios"]!.GetValue<int>(), passing.Structured["steps"]!.GetValue<int>(), passing.Structured["writes"]!.GetValue<int>(), passing.Structured.Text("capabilities")));
        Assert.Empty(passing.Structured["notes"]!.AsArray());
        // O hash conferido é o que a pessoa aprova ao mandar executar.
        Assert.Equal(ParityScenarioProposals.Read(new LocalProjectFilesFactory().Open(_modern.Root), _pair.Id)!.Hash, passing.Structured.Text("hash"));
        Assert.Contains("A pessoa escolhe a avaliação do sistema de cada lado e manda executar no Spock", passing.Text);
        Assert.Equal((true, 2, 0), (existing.Structured!["existing"]!["valid"]!.GetValue<bool>(), existing.Structured["existing"]!["scenarios"]!.GetValue<int>(), existing.Structured["existing"]!["problems"]!.GetValue<int>()));
    }

    [Fact]
    public async Task O_cenario_de_um_par_que_nao_sustenta_passa_com_o_aviso_de_que_nao_valida()
    {
        var sustained = PairOf(ParityCounterpartRoles.Sustains);
        var open = PairOf(ParityCounterpartRoles.Open);
        Write(("sustenta", sustained.Legacy, sustained.Modern), ("candidato", open.Legacy, open.Modern), ("ninguem-propos", sustained.Legacy, open.Modern), ("sumiu", "capability:legado-que-sumiu", sustained.Modern));

        var reply = await Check();

        Assert.True(reply.Structured!["valid"]!.GetValue<bool>(), reply.Text);
        Assert.Equal(
            [("candidato", "PAIR_NOT_SUSTAINING"), ("ninguem-propos", "PAIR_NOT_PROPOSED"), ("sumiu", "LEGACY_CAPABILITY_UNKNOWN")],
            reply.Structured["notes"]!.AsArray().Select(note => (note!.AsObject().Text("scenario"), note.AsObject().Text("code"))));
        Assert.Contains("não valida a capacidade", reply.Text);
    }

    [Fact]
    public async Task Sem_paridade_calculada_os_pares_nao_sao_listados_nem_conferidos_e_isso_e_dito()
    {
        _states = "sem-casamento";
        var (legacy, modern) = PairOf(ParityCounterpartRoles.Sustains);
        Write(("lista", legacy, modern));

        var prepared = await Prepare();
        var checkedReply = await Check();

        Assert.False(prepared.Structured!["parityReady"]!.GetValue<bool>());
        Assert.Empty(prepared.Structured["capabilities"]!.AsArray());
        Assert.Contains("A pessoa calcula a paridade no Spock", prepared.Text);
        Assert.True(checkedReply.Structured!["valid"]!.GetValue<bool>());
        Assert.Equal("not_checked", checkedReply.Structured.Text("capabilities"));
        Assert.Contains("não foram conferidos", checkedReply.Text);
    }

    [Fact]
    public async Task Conferir_aceita_o_caminho_de_cada_lado_recusa_expectativa_nele_e_o_guia_diz_a_regra()
    {
        var (legacy, modern) = PairOf(ParityCounterpartRoles.Sustains);
        JsonObject File_(params JsonObject[] modernPath) => new()
        {
            ["contract"] = ParityScenarioContract.Version, ["pairId"] = _pair.Id,
            ["scenarios"] = new JsonArray(new JsonObject
            {
                ["id"] = "lista", ["title"] = "A lista abre", ["legacy"] = legacy, ["modern"] = modern,
                ["sideSteps"] = new JsonObject
                {
                    ["legacy"] = new JsonArray(new JsonObject { ["kind"] = "open", ["path"] = "/painel" }, new JsonObject { ["kind"] = "press", ["text"] = "Enter" }),
                    ["modern"] = new JsonArray([.. modernPath])
                },
                ["steps"] = new JsonArray(new JsonObject { ["kind"] = "wait_text", ["text"] = "Pedidos" })
            })
        };
        var open = new JsonObject { ["kind"] = "open", ["path"] = "/pedidos" };

        _modern.Write(ScenariosFile, File_(open).ToJsonString());
        var accepted = await Check();
        _modern.Write(ScenariosFile, File_(open.DeepClone().AsObject(), new JsonObject { ["kind"] = "wait_text", ["text"] = "Pedidos" }).ToJsonString());
        var refused = await Check();
        var guide = (await Prepare()).Structured!.Text("guide");

        Assert.True(accepted.Structured!["valid"]!.GetValue<bool>(), accepted.Text);
        Assert.Contains("1 passo(s) comuns aos dois lados. 1 cenário(s) têm caminho próprio em um dos lados (sideSteps)", accepted.Text);
        Assert.False(refused.Structured!["valid"]!.GetValue<bool>());
        var problem = Assert.Single(refused.Structured["problems"]!.AsArray())!;
        Assert.Equal((ParityScenarioProblems.SideSteps, "scenarios[0].sideSteps.modern[1]"), (problem["code"]!.GetValue<string>(), problem["where"]!.GetValue<string>()));
        Assert.Contains("\"sideSteps\": { \"legacy\": [ ... ], \"modern\": [ ... ] }", guide);
        Assert.Contains("open, click, fill, select, check, press", guide);
        Assert.Contains("Toda expectativa fica em steps e é a mesma nos dois lados", guide);
        Assert.Contains($"contrato anterior ({ParityScenarioContract.Previous}) continua aceito", guide);
    }

    [Fact]
    public async Task O_par_so_aparece_com_os_dois_projetos_no_escopo_da_conexao()
    {
        var onlyModern = await Assert.ThrowsAsync<McpToolException>(() => Call(Tools(null, _pair.ModernProjectId), ParityScenarioTools.PrepareTool));
        var byId = await Assert.ThrowsAsync<McpToolException>(() =>
            Call(Tools(null, _pair.ModernProjectId), ParityScenarioTools.CheckTool, new JsonObject { ["pair"] = _pair.Id }));
        // O legado não é o projeto moderno de par nenhum: os cenários moram no moderno.
        var fromLegacy = await Assert.ThrowsAsync<McpToolException>(() => Call(Tools(_legacy.Root), ParityScenarioTools.PrepareTool));
        var unknown = await Assert.ThrowsAsync<McpToolException>(() => Call(Tools(), ParityScenarioTools.CheckTool, new JsonObject { ["pair"] = "pair-eeeeeeeeeeee" }));
        var named = await Call(Tools(_legacy.Root), ParityScenarioTools.PrepareTool, new JsonObject { ["pair"] = _pair.Id });

        Assert.All(new[] { onlyModern, byId, fromLegacy, unknown }, refused => Assert.Equal(McpErrorCodes.ItemNotFound, refused.Code));
        Assert.Equal(_pair.ModernProjectId, named.Structured!.Text("projectId"));
        Assert.StartsWith(_modern.Root, named.Structured.Text("scenariosPath"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task As_duas_chamadas_ficam_na_auditoria_como_leitura_sem_o_conteudo_dos_cenarios()
    {
        var (legacy, modern) = PairOf(ParityCounterpartRoles.Sustains);
        Write(("lista", legacy, modern));

        await Prepare();
        await Check();

        Assert.Equal([ProjectContextTools.ReadAction, ProjectContextTools.ReadAction], _audit.Entries.Select(entry => entry.Action));
        Assert.All(_audit.Entries, entry => Assert.DoesNotContain("/api/estado", entry.Detail, StringComparison.Ordinal));
        Assert.Contains(ParityScenarioTools.CheckTool, _audit.Entries[1].Detail, StringComparison.Ordinal);
    }
}
