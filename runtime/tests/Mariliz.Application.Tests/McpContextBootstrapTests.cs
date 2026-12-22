using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// F3: o pacote de abertura do Context Engine chega à IDE em texto e em JSON (structuredContent), com o schema de contrato.
public sealed class McpContextBootstrapTests : IDisposable
{
    private const string StableId = "spk-01M7GTEK00ABCDEFGHJKMNPQRS";
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _audit = new();
    private readonly FakeClock _clock = new() { UtcNow = new DateTimeOffset(2026, 11, 17, 12, 0, 0, TimeSpan.Zero) };

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private McpServer Server(bool withContext = true, IContextDeliveryStore? deliveries = null, ContextPackageCache? cache = null) => new("1.2.3", new ProjectContextTools(
        Workspace, new TestFilesFactory(), _clock, new FileTechnologyProfileStore(_project.DataDir), new FileDecisionStore(_project.DataDir),
        _project.Root, McpScope.For(_project.Root), audit: _audit,
        context: withContext
            ? workspace => new ContextEngine(workspace, new HarnessStatusService(workspace, new TestFilesFactory(), _clock),
                new FileTechnologyProfileStore(_project.DataDir), new TiktokenTokenizers(), _clock, deliveries: deliveries, cache: cache)
            : null).Tools());

    private static JsonObject Call(McpServer server, JsonObject? arguments = null) =>
        McpWire.Exchange(server, McpWire.Initialize(client: "claude-code"), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = ContextBootstrapTool.Name, ["arguments"] = arguments ?? new JsonObject() }))[^1];

    // PB-5: o servidor MCP monta o motor a cada chamada e guarda um cache para o processo; a entrega fica registrada com a IDE que pediu.
    [Fact]
    public void Cada_chamada_fica_no_registro_de_entregas_com_a_ide_que_pediu_e_a_repetida_reaproveita_o_pacote()
    {
        _project.Write("spock.yaml", $"schema: 1\nproject:\n  id: {StableId}\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\n");
        var projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;
        var deliveries = new FileContextDeliveryStore(_project.DataDir);
        var cache = new ContextPackageCache();

        var first = Call(Server(deliveries: deliveries, cache: cache))["result"]!;
        _clock.UtcNow = _clock.UtcNow.AddSeconds(10);
        var second = Call(Server(deliveries: deliveries, cache: cache))["result"]!;

        Assert.Equal(first["content"]![0]!["text"]!.GetValue<string>(), second["content"]![0]!["text"]!.GetValue<string>());
        var records = deliveries.List(projectId);
        Assert.Equal([true, false], records.Select(record => record.Reused));
        Assert.All(records, record =>
        {
            Assert.Equal(new ContextDestination(ContextChannels.McpTool, "claude-code"), record.Destination);
            Assert.Equal(first["structuredContent"]!["contextVersion"]!.GetValue<string>(), record.ContextVersion);
            Assert.Equal(first["structuredContent"]!["items"]!.AsArray().Count, record.Sources.Count);
        });
        // A trilha de auditoria continua marcando as duas leituras: o reaproveitamento não esconde quem pediu.
        Assert.Equal(2, _audit.Entries.Count);
    }

    [Fact]
    public void A_ferramenta_vem_primeiro_com_o_schema_de_saida()
    {
        var tools = McpWire.Tools(Server());

        Assert.Equal(ContextBootstrapTool.Name, tools[0]!["name"]!.GetValue<string>());
        Assert.Equal("object", tools[0]!["outputSchema"]!["type"]!.GetValue<string>());
        Assert.True(tools[0]!["annotations"]!["readOnlyHint"]!.GetValue<bool>());
        // Sem o Context Engine montado, a ferramenta não aparece em vez de falhar quando chamada.
        Assert.DoesNotContain(McpWire.Tools(Server(withContext: false)), tool => tool!["name"]!.GetValue<string>() == ContextBootstrapTool.Name);
    }

    // Aceite do F3: texto e JSON juntos (o Cursor descarta resposta só estruturada), e o JSON segue o contrato.
    [Fact]
    public void Responde_em_texto_e_em_json_que_segue_o_contrato_e_fica_na_trilha()
    {
        _project.Write("spock.yaml", $"schema: 1\nproject:\n  id: {StableId}\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\n");
        var projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;

        var result = Call(Server())["result"]!;

        Assert.False(result["isError"]!.GetValue<bool>());
        var text = result["content"]![0]!["text"]!.GetValue<string>();
        var structured = result["structuredContent"]!;
        Assert.StartsWith("# Contexto do projeto", text);
        Assert.Equal(StableId, structured["stableId"]!.GetValue<string>());
        Assert.Equal(projectId, structured["projectId"]!.GetValue<string>());
        Assert.All(structured["items"]!.AsArray(), item => Assert.Contains(item!["text"]!.GetValue<string>(), text));
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_context_bootstrap.output.schema.json"), structured),
            structured.ToJsonString());

        var (action, detail) = Assert.Single(_audit.Entries);
        Assert.Equal(ProjectContextTools.ReadAction, action);
        Assert.Contains(ContextBootstrapTool.Name, detail);
        Assert.Contains(structured["contextVersion"]!.GetValue<string>(), detail);
        Assert.Contains("claude-code", detail);
    }

    [Fact]
    public void Orcamento_fora_da_faixa_volta_como_erro_da_ferramenta_sem_json()
    {
        Workspace().Authorize(_project.Root);

        var result = Call(Server(), new JsonObject { ["budget_tokens"] = 10 })["result"]!;

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Null(result["structuredContent"]);
    }

    // O argumento intent é opcional: sem ele o resultado é o de sempre (bootstrap, 1.500 tokens), e o registro da trilha não ganha campo.
    [Fact]
    public void Sem_intent_vale_o_bootstrap_e_a_trilha_so_diz_a_intencao_das_outras()
    {
        Workspace().Authorize(_project.Root);

        var padrao = Call(Server())["result"]!["structuredContent"]!;
        var explicito = Call(Server(), new JsonObject { ["intent"] = "bootstrap" })["result"]!["structuredContent"]!;
        var gestao = Call(Server(), new JsonObject { ["intent"] = "management" })["result"]!;

        Assert.Equal(("bootstrap", 1500), (padrao["intent"]!.GetValue<string>(), padrao["budgetTokens"]!.GetValue<int>()));
        Assert.Equal(padrao["contextVersion"]!.GetValue<string>(), explicito["contextVersion"]!.GetValue<string>());
        Assert.False(gestao["isError"]!.GetValue<bool>());
        Assert.Equal(("management", 3000), (gestao["structuredContent"]!["intent"]!.GetValue<string>(), gestao["structuredContent"]!["budgetTokens"]!.GetValue<int>()));
        Assert.Contains("(management)", gestao["content"]![0]!["text"]!.GetValue<string>());
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_context_bootstrap.output.schema.json"), gestao["structuredContent"]!));
        Assert.Equal(3, _audit.Entries.Count);
        Assert.DoesNotContain("\"intent\"", _audit.Entries[0].Detail);
        Assert.DoesNotContain("\"intent\"", _audit.Entries[1].Detail);
        Assert.Contains("\"intent\":\"management\"", _audit.Entries[2].Detail);
    }

    [Theory]
    [InlineData("qualquer")]
    public void Intent_que_o_servidor_nao_oferece_volta_como_erro_da_ferramenta_sem_json(string intent)
    {
        Workspace().Authorize(_project.Root);

        var result = Call(Server(), new JsonObject { ["intent"] = intent })["result"]!;

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Null(result["structuredContent"]);
        Assert.Contains("'intent' é uma destas: bootstrap, development, management, infrastructure, delivery, investigation, architecture", result["content"]![0]!["text"]!.GetValue<string>());
    }

    [Fact]
    public void A_entrada_da_ferramenta_oferece_so_as_intencoes_do_servidor()
    {
        var input = McpWire.Tools(Server())[0]!["inputSchema"]!["properties"]!;

        Assert.Equal(["bootstrap", "development", "management", "infrastructure", "delivery", "investigation", "architecture"],
            input["intent"]!["enum"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains("development 6000", input["budget_tokens"]!["description"]!.GetValue<string>());
    }

    // ---------- focus ----------

    private sealed class FakeIndex(params JsonObject[] hits) : IKnowledgeSearchRuntime
    {
        public int Calls { get; private set; }

        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            if (request["graph"] is null) Calls++;
            return Task.FromResult(new JsonObject
            {
                ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = true,
                ["hits"] = new JsonArray(hits.Select(hit => (JsonNode)hit.DeepClone()).ToArray())
            });
        }
    }

    private McpServer ServerWithIndex(FakeIndex index) => new("1.2.3", new ProjectContextTools(
        Workspace, new TestFilesFactory(), _clock, new FileTechnologyProfileStore(_project.DataDir), new FileDecisionStore(_project.DataDir),
        _project.Root, McpScope.For(_project.Root), audit: _audit,
        context: workspace => new ContextEngine(workspace, new HarnessStatusService(workspace, new TestFilesFactory(), _clock),
            new FileTechnologyProfileStore(_project.DataDir), new TiktokenTokenizers(), _clock,
            sources: new ContextSources(Search: new ProjectIndexSearch(new TestFilesFactory(), new FileDecisionStore(_project.DataDir), index, _project.DataDir),
                Files: new TestFilesFactory()))).Tools());

    private McpServer ServerWithMap(FakeBoundariesEngine map) => new("1.2.3", new ProjectContextTools(
        Workspace, new TestFilesFactory(), _clock, new FileTechnologyProfileStore(_project.DataDir), new FileDecisionStore(_project.DataDir),
        _project.Root, McpScope.For(_project.Root), audit: _audit,
        context: workspace => new ContextEngine(workspace, new HarnessStatusService(workspace, new TestFilesFactory(), _clock),
            new FileTechnologyProfileStore(_project.DataDir), new TiktokenTokenizers(), _clock,
            sources: new ContextSources(Map: new ProjectStructureMap(map, _project.DataDir)))).Tools());

    // 6.5: a arquitetura sai pelo MCP com o mapa; o contrato versionado (v2) a aceita e o pacote vem com a classe de cada ligação e o que o mapa não vê.
    [Fact]
    public void Architecture_pela_ferramenta_traz_o_mapa_e_cumpre_o_contrato()
    {
        Workspace().Authorize(_project.Root);
        var map = new FakeBoundariesEngine
        {
            Modules = BoundarySamples.Graph("modules",
                BoundarySamples.Items(BoundarySamples.Unit("src/Loja", "src/Loja/Loja.csproj", 12), BoundarySamples.Unit("src/Dados", "src/Dados/Dados.csproj", 8)),
                BoundarySamples.Items(
                    BoundarySamples.Link("src/Loja", "src/Dados", 0, BoundarySamples.Edge("src/Loja/A.cs", "src/Dados/B.cs", MapConfidence.Extracted, 4)),
                    BoundarySamples.Link("src/Dados", "src/Loja", 0, BoundarySamples.Edge("src/Dados/B.cs", "src/Loja/A.cs", MapConfidence.Inferred, 9))),
                BoundarySamples.Items(BoundarySamples.Cycle("src/Dados", "src/Loja")))
        };

        var result = Call(ServerWithMap(map), new JsonObject { ["intent"] = "architecture" })["result"]!;

        Assert.False(result["isError"]!.GetValue<bool>());
        var structured = result["structuredContent"]!;
        Assert.Equal(("architecture", 4000), (structured["intent"]!.GetValue<string>(), structured["budgetTokens"]!.GetValue<int>()));
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_context_bootstrap.output.schema.json"), structured), structured.ToJsonString());
        var sections = structured["items"]!.AsArray().Select(item => item!["section"]!.GetValue<string>()).Distinct().ToList();
        Assert.All(new[] { "map", "blindspots", "cycles", "modules", "boundaries" }, section => Assert.Contains(section, sections));
        var text = result["content"]![0]!["text"]!.GetValue<string>();
        Assert.Contains("(architecture)", text);
        Assert.Contains("src/Loja usa src/Dados: 1 relações (extracted 1)", text);
        Assert.Contains("Ciclo 1 de 1", text);
        Assert.Single(map.Requests);
        Assert.Contains("\"intent\":\"architecture\"", Assert.Single(_audit.Entries).Detail);
    }

    [Fact]
    public void Architecture_pela_ferramenta_sem_indice_devolve_o_estado_e_nao_erro()
    {
        Workspace().Authorize(_project.Root);
        var map = new FakeBoundariesEngine { Indexed = false };

        var result = Call(ServerWithMap(map), new JsonObject { ["intent"] = "architecture" })["result"]!;

        Assert.False(result["isError"]!.GetValue<bool>());
        var structured = result["structuredContent"]!;
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_context_bootstrap.output.schema.json"), structured), structured.ToJsonString());
        Assert.Contains(structured["limitations"]!.AsArray(), node => node!.GetValue<string>().Contains("O mapa do projeto não respondeu agora", StringComparison.Ordinal));
        Assert.DoesNotContain(structured["items"]!.AsArray(), item => item!["section"]!.GetValue<string>() is "map" or "boundaries" or "cycles");
    }

    // O contrato sobe de versão (1 para 2) só acrescentando: tudo o que a v1 aceitava e devolvia continua valendo, na mesma ordem, sem os campos novos.
    [Fact]
    public void A_versao_2_so_acrescenta_ao_contrato_da_versao_1_e_o_comportamento_antigo_nao_muda()
    {
        string[] oldIntents = ["bootstrap", "development", "management", "infrastructure", "delivery", "investigation"];
        string[] oldSections = ["identity", "versions", "policies", "connections", "harness", "warnings", "focus", "evidence", "history", "releases", "relations", "knowledge",
            "retired", "shared", "stacks", "commands", "decisions", "sources", "flow", "risks", "items", "milestones", "iac", "state", "origin", "pending", "unverifiable",
            "verified", "changes"];
        var info = McpCatalog.Fixed.Single(item => item.Name == ContextBootstrapTool.Name);

        var input = info.InputSchema["properties"]!["intent"]!["enum"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();
        var output = ContextBootstrapTool.OutputSchema();
        var outputIntents = output["properties"]!["intent"]!["enum"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();
        var sections = output["properties"]!["items"]!["items"]!["properties"]!["section"]!["enum"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();

        Assert.Equal(2, info.ContractVersion);
        Assert.Equal(oldIntents, input.Take(oldIntents.Length));
        Assert.Equal(oldIntents, outputIntents.Take(oldIntents.Length));
        Assert.Equal(oldSections, sections.Take(oldSections.Length));
        Assert.Equal(["architecture"], input.Skip(oldIntents.Length));
        foreach (var key in new[] { "projectId", "stableId", "intent", "contextVersion", "budgetTokens", "usedTokens", "composedAt", "items", "omitted", "limitations", "selection", "focus" })
            Assert.True(((JsonObject)output["properties"]!).ContainsKey(key), key);
    }

    [Fact]
    public void Os_pedidos_antigos_seguem_com_o_mesmo_padrao_de_orcamento_e_o_mesmo_resultado()
    {
        Workspace().Authorize(_project.Root);

        var bootstrap = Call(Server())["result"]!["structuredContent"]!;
        var development = Call(Server(), new JsonObject { ["intent"] = "development" })["result"]!["structuredContent"]!;

        Assert.Equal(("bootstrap", 1500), (bootstrap["intent"]!.GetValue<string>(), bootstrap["budgetTokens"]!.GetValue<int>()));
        Assert.Equal(("development", 6000), (development["intent"]!.GetValue<string>(), development["budgetTokens"]!.GetValue<int>()));
        Assert.DoesNotContain(bootstrap["items"]!.AsArray(), item => item!["section"]!.GetValue<string>() is "map" or "boundaries" or "cycles" or "blindspots" or "modules");
        Assert.DoesNotContain(development["items"]!.AsArray(), item => item!["section"]!.GetValue<string>() is "map" or "boundaries" or "cycles" or "blindspots" or "modules");
    }

    [Fact]
    public void A_entrada_da_ferramenta_oferece_o_focus_e_o_schema_de_saida_o_descreve()
    {
        var tool = McpWire.Tools(Server())[0]!;

        Assert.Equal("string", tool["inputSchema"]!["properties"]!["focus"]!["type"]!.GetValue<string>());
        Assert.Contains("PROJ-123", tool["inputSchema"]!["properties"]!["focus"]!["description"]!.GetValue<string>());
        Assert.Equal(["kind", "value"], tool["outputSchema"]!["properties"]!["focus"]!["required"]!.AsArray().Select(node => node!.GetValue<string>()));
    }

    [Fact]
    public void Focus_traz_a_evidencia_e_a_trilha_guarda_so_o_tipo_do_foco()
    {
        const string code = "public class OrderService {}\n";
        _project.Write("src/Orders/OrderService.cs", code);
        Workspace().Authorize(_project.Root);
        var index = new FakeIndex(new JsonObject
        {
            ["filePath"] = "src/Orders/OrderService.cs", ["hash"] = Mariliz.Core.Text.Hashing.Sha256(code), ["heading"] = "OrderService", ["startLine"] = 1,
            ["kind"] = "code", ["body"] = code, ["indexedAt"] = "2026-11-17T09:00:00+00:00"
        });

        var result = Call(ServerWithIndex(index), new JsonObject { ["intent"] = "development", ["focus"] = "src/Orders/OrderService.cs" })["result"]!;

        Assert.False(result["isError"]!.GetValue<bool>());
        var structured = result["structuredContent"]!;
        Assert.Equal("file", structured["focus"]!["kind"]!.GetValue<string>());
        Assert.Equal("src/Orders/OrderService.cs", structured["focus"]!["value"]!.GetValue<string>());
        var evidence = Assert.Single(structured["items"]!.AsArray(), item => item!["section"]!.GetValue<string>() == "evidence")!;
        Assert.Equal(("repo", "discovered", "fresh"), (evidence["source"]!.GetValue<string>(), evidence["classification"]!.GetValue<string>(), evidence["freshness"]!.GetValue<string>()));
        Assert.Equal(DateTimeOffset.Parse("2026-11-17T09:00:00+00:00"), DateTimeOffset.Parse(evidence["observedAt"]!.GetValue<string>()));
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_context_bootstrap.output.schema.json"), structured), structured.ToJsonString());

        var detail = Assert.Single(_audit.Entries).Detail;
        Assert.Contains("\"intent\":\"development\"", detail);
        Assert.Contains("\"focus\":\"file\"", detail);
        Assert.DoesNotContain("OrderService", detail);
    }

    [Theory]
    [InlineData("development", "../fora")]
    [InlineData("development", "-rf")]
    [InlineData("development", "/etc/passwd")]
    [InlineData("management", "src/Orders")]
    [InlineData("bootstrap", "src/Orders")]
    public void Focus_invalido_volta_como_erro_da_ferramenta_antes_de_buscar(string intent, string focus)
    {
        Workspace().Authorize(_project.Root);
        var index = new FakeIndex();

        var reply = Call(ServerWithIndex(index), new JsonObject { ["intent"] = intent, ["focus"] = focus });

        Assert.True(reply["result"]!["isError"]!.GetValue<bool>());
        Assert.Equal("INVALID_ARGUMENT", reply["result"]!["_meta"]![McpDispatcher.ErrorCodeMeta]!.GetValue<string>());
        Assert.Null(reply["result"]!["structuredContent"]);
        Assert.Equal(0, index.Calls);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public void Linha_com_cara_de_segredo_sai_redigida_tambem_no_json()
    {
        var secret = "ghp_abcdefghijklmnopqrstuvwxyz0123456789";
        var tool = McpTool.Structured(new McpToolInfo("eco", "Eco", "Eco.", new JsonObject { ["type"] = "object" }),
            _ => Task.FromResult(new McpReply("ok", new JsonObject { ["linhas"] = new JsonArray($"token={secret}", "normal") })));

        var reply = McpWire.Exchange(new McpServer("1.2.3", [tool]), McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = "eco" }))[^1];

        Assert.DoesNotContain(secret, reply.ToJsonString());
        Assert.Equal("normal", reply["result"]!["structuredContent"]!["linhas"]![1]!.GetValue<string>());
    }

    // O schema que vai no outputSchema é o mesmo do contrato versionado; regenere com MARILIZ_UPDATE_GOLDEN=1 se mudar de propósito.
    [Fact]
    public void O_schema_de_saida_e_o_do_contrato()
    {
        var info = McpCatalog.Fixed.Single(item => item.Name == "spock_context_bootstrap");

        McpContracts.AssertSchemaIsContract(info.Name, ContextBootstrapTool.OutputSchema(), info.ContractVersion);
    }

    [Fact]
    public void Pacote_com_integracao_stale_leva_aviso_source_stale()
    {
        var stale = new ContextItem("connections", "GitHub (mais de 24 h)", "github", "link-1",
            ContextClassifications.Integration, _clock.UtcNow.AddDays(-2), ContextFreshness.Stale);
        var package = new ContextPackage("p-1", StableId, ContextIntents.Bootstrap, 1500, 10, "tiktoken", "v1",
            _clock.UtcNow, [stale], [], [], "texto");

        var reply = ContextBootstrapTool.Reply(package);

        Assert.Equal(McpErrorCodes.SourceStale, reply.WarningCode);
        Assert.Contains("SOURCE_STALE", reply.Structured!["limitations"]!.AsArray().Last()!.GetValue<string>());
    }

    [Fact]
    public void Pacote_so_com_profile_stale_nao_leva_aviso_source_stale()
    {
        var profile = new ContextItem("identity", "perfil velho", "spock", "profile",
            ContextClassifications.Calculated, _clock.UtcNow.AddDays(-10), ContextFreshness.Stale);
        var package = new ContextPackage("p-1", StableId, ContextIntents.Bootstrap, 1500, 10, "tiktoken", "v1",
            _clock.UtcNow, [profile], [], [], "texto");

        var reply = ContextBootstrapTool.Reply(package);

        Assert.Null(reply.WarningCode);
        Assert.Empty(reply.Structured!["limitations"]!.AsArray());
    }
}
