using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Conversation;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Models;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.WorkspaceSession;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.WorkspaceSession;

namespace Mariliz.Application.Tests;

// De ponta a ponta, com o índice de verdade (Python) e só o provedor de modelo roteirizado: a conversa da Home busca no projeto pela ficha do
// catálogo, o trecho chega ao modelo com arquivo e linha, e o que foi lido fica gravado com a resposta. Sem modelo, o Boot faz a mesma busca.
public sealed class ConversationKnowledgeSearchTests : IDisposable
{
    private const string Key = "sk-proj-Q7vX2mN9pL4kR8tW1yZ6aB3cD5eF0gH2jK7nM4pQ9sT1uV";
    private const string SearchId = ConversationTurnService.KnowledgeSearchId;
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = new();
    private readonly LoopbackAiRuntime _runtime = new();
    private readonly MemoryAudit _audit = new();
    private readonly ScriptedChat _chat = new();
    private readonly string _projectId;
    private readonly KnowledgeRefreshService _refresh;
    private readonly WorkspaceSessionService _sessions;
    private readonly EngineSession _session;

    public ConversationKnowledgeSearchTests()
    {
        _project.Write("src/Loja/Frete/Tabela.cs", "namespace Loja.Frete;\n\npublic class Tabela\n{\n    public int Padrao => 1;\n}\n");
        _project.Write("src/Loja/Pedidos/Fechamento.cs",
            "namespace Loja.Pedidos;\n\npublic class Fechamento\n{\n    // Consolida o romaneio de despacho antes de fechar o pedido.\n    public int ConsolidaRomaneio() => 7;\n}\n");
        var clock = new FakeClock { UtcNow = Now };
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        var refreshStore = new FileKnowledgeRefreshStore(_project.DataDir);
        _refresh = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), _runtime, _runtime, refreshStore, _project.DataDir, clock, refreshStore);
        var search = new ProjectIndexSearch(engine.Files, new FileDecisionStore(_project.DataDir), _runtime, _project.DataDir);

        var hub = new IntegrationHub(new FileIntegrationStore(_project.DataDir), new FileSyncedDataStore(_project.DataDir), new MemoryVault(),
            new ConnectorRegistry([]), engine.Workspace, clock, _audit);
        var profileStore = new FileTechnologyProfileStore(_project.DataDir);
        var profiles = new TechnologyProfileService(engine.Configure, hub, engine.Workspace, profileStore, clock);
        var harness = new HarnessStatusService(engine.Workspace, new TestFilesFactory(), clock);
        var registry = new CapabilityRegistry();
        var facts = new BootFactsProbe(engine.Workspace, null, hub, null, harness, profileStore);
        var models = new ModelGateway(new EnvModelSettings("openai", Key), new NoTransport(), chat: _chat);
        var boot = new BootService(engine.Workspace, registry, new IntentRecognizer(registry), facts, new BootPlanner(registry),
            new FileBootStore(_project.DataDir), clock, _audit,
            new ContextEngine(engine.Workspace, harness, profileStore, new TiktokenTokenizers(), clock, hub));
        _sessions = new WorkspaceSessionService(engine.Workspace, new FileWorkspaceSessionStore(_project.DataDir), clock);
        var conversation = new ConversationTurnService(engine.Workspace, registry, facts, models, _sessions, _audit);
        _session = new EngineSession("test", workspace: engine.Workspace, configure: engine.Configure, profiles: profiles, harness: harness,
            integrations: hub, runs: engine.Runs, boot: boot, workspaceSessions: _sessions, conversation: conversation,
            knowledgeSearch: new ProjectContentSearchService(engine.Workspace, _runtime, search));
    }

    public void Dispose()
    {
        _runtime.ShutdownAsync().GetAwaiter().GetResult();
        _project.Dispose();
    }

    private async Task IndexAsync()
    {
        await _runtime.EnsureReadyAsync(CancellationToken.None);
        await _refresh.RefreshAsync(_projectId, CancellationToken.None);
    }

    private JsonObject Result(string method, JsonObject parameters)
    {
        parameters["projectId"] = _projectId;
        var response = _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;
        return response["result"]?.AsObject() ?? throw new InvalidOperationException(response.ToJsonString());
    }

    private JsonObject Turn(string text) => Result(ProtocolMethods.ConversationTurn, new JsonObject { ["text"] = text })["turn"]!.AsObject();

    private static ChatToolCall Search(string id, JsonObject arguments) => new(id, ConversationTools.ToolName(SearchId), arguments);

    [Fact]
    public async Task O_modelo_busca_no_projeto_recebe_o_trecho_com_arquivo_e_linha_e_a_leitura_fica_na_conversa()
    {
        await IndexAsync();
        _chat.Reply(tools: [Search("c1", new JsonObject { ["query"] = "romaneio de despacho" })]);
        _chat.Reply(text: "O romaneio é consolidado em src/Loja/Pedidos/Fechamento.cs, linha 3.");

        var turn = Turn("Onde o romaneio de despacho é consolidado?");

        Assert.Equal(ConversationStates.Answered, turn["state"]!.GetValue<string>());
        var tool = Assert.Single(turn["tools"]!.AsArray())!;
        Assert.Equal(SearchId, tool["capabilityId"]!.GetValue<string>());
        Assert.Equal("completed", tool["status"]!.GetValue<string>());
        Assert.Equal("romaneio de despacho", tool["query"]!.GetValue<string>());

        // A ferramenta foi oferecida com o texto obrigatório, e o prompt manda buscar antes de afirmar.
        var offered = _chat.Seen[0].OfferedTools.Single(item => item.Name == ConversationTools.ToolName(SearchId));
        Assert.Equal("query", Assert.Single(offered.InputSchema["required"]!.AsArray())!.GetValue<string>());
        Assert.Contains("busque no projeto", _chat.Seen[0].Messages[0].Content);

        // O que o modelo leu é o trecho do arquivo, com caminho e linha, vindo do índice.
        var read = _chat.Seen[1].Messages.Last();
        Assert.Equal(ChatRoles.Tool, read.Role);
        Assert.Contains("src/Loja/Pedidos/Fechamento.cs", read.Content);
        Assert.Contains("Consolida o romaneio de despacho", read.Content);
        Assert.Contains("\"startLine\"", read.Content);

        // A leitura fica gravada com a resposta, e a auditoria aponta para a mesma mensagem sem guardar o texto procurado.
        var answer = _sessions.Read(_projectId).Messages[^1];
        var stored = Assert.Single(answer.Tools);
        Assert.Equal((SearchId, "completed", "romaneio de despacho"), (stored.CapabilityId, stored.Status, stored.Query));
        Assert.Equal(tool["headline"]!.GetValue<string>(), stored.Headline);
        var entry = Assert.Single(_audit.Entries, entry => entry.Action == "conversation.turn");
        Assert.Contains(answer.Id, entry.Detail);
        Assert.DoesNotContain("romaneio", entry.Detail);
        Golden("turn-searched.json", new JsonObject { ["turn"] = turn.DeepClone() });
    }

    [Fact]
    public async Task Sem_indice_a_busca_diz_o_que_falta_em_vez_de_inventar()
    {
        await _runtime.EnsureReadyAsync(CancellationToken.None);
        _chat.Reply(tools: [Search("c1", new JsonObject { ["query"] = "romaneio" })]);
        _chat.Reply(text: "O projeto ainda não tem índice de busca.");

        var tool = Assert.Single(Turn("Onde fica o romaneio?")["tools"]!.AsArray())!;

        Assert.Equal("completed", tool["status"]!.GetValue<string>());
        Assert.Contains("ainda não tem índice", tool["headline"]!.GetValue<string>());
        Assert.Contains("\"notIndexed\"", _chat.Seen[1].Messages.Last().Content);
    }

    [Fact]
    public void Busca_sem_assunto_nao_chega_ao_indice_nem_gasta_uma_leitura()
    {
        _chat.Reply(tools: [Search("c1", [])]);
        _chat.Reply(text: "Diga o que procurar.");

        var tool = Assert.Single(Turn("Busque")["tools"]!.AsArray())!;

        Assert.Equal("failed", tool["status"]!.GetValue<string>());
        Assert.Equal("CONVERSATION_TOOL_ARGUMENT", tool["errorCode"]!.GetValue<string>());
        Assert.Null(_runtime.ProcessId);
    }

    [Fact]
    public void O_texto_da_busca_sai_numa_linha_no_tamanho_da_ficha_e_sem_segredo()
    {
        var capability = new CapabilityRegistry().Find(SearchId)!;

        var long_ = ConversationTools.Arguments(capability, new JsonObject { ["query"] = "frete\n" + new string('a', 400), ["path"] = "../fora" }, "p-1");
        var secret = ConversationTools.Arguments(capability, new JsonObject { ["query"] = $"OPENAI_API_KEY={Key}" }, "p-1");

        Assert.Equal(ProjectContentSearchService.MaxQueryLength, long_["query"]!.GetValue<string>().Length);
        Assert.DoesNotContain('\n', long_["query"]!.GetValue<string>());
        // Só o que a ficha declara passa: o projeto vem do motor, e um argumento a mais some.
        Assert.Equal(["projectId", "query"], long_.Select(pair => pair.Key));
        Assert.Null(secret["query"]);
    }

    [Fact]
    public async Task Sem_modelo_o_Boot_busca_com_o_proprio_pedido_e_devolve_arquivo_e_linha()
    {
        await IndexAsync();

        var boot = Result(ProtocolMethods.BootStart, new JsonObject { ["text"] = "Buscar no projeto romaneio de despacho" })["boot"]!;

        var step = boot["steps"]!.AsArray().Single(item => item!["capabilityId"]?.GetValue<string>() == SearchId && item["kind"]!.GetValue<string>() == StepKinds.Capability)!;
        Assert.Equal(StepStatuses.Completed, step["status"]!.GetValue<string>());
        Assert.Contains(step["evidence"]!.AsArray(), line => line!.GetValue<string>().StartsWith("src/Loja/Pedidos/Fechamento.cs:", StringComparison.Ordinal));
        // O registro do Boot guarda caminho e linha, nunca o corpo do trecho.
        Assert.DoesNotContain("Consolida o romaneio", boot.ToJsonString());
    }

    [Fact]
    public void So_a_resposta_do_turno_carrega_leituras_e_a_rotina_nao_oferece_a_busca()
    {
        var read = new WorkspaceSessionToolUse { CapabilityId = SearchId, Name = "Busca no projeto", Status = "completed" };

        var asUser = Assert.Throws<EngineException>(() => _sessions.Append(_projectId, [new WorkspaceSessionAppendDraft(WorkspaceSessionRoles.User, "oi", null, Tools: [read])]));
        var asBoot = Assert.Throws<EngineException>(() =>
            _sessions.Append(_projectId, [new WorkspaceSessionAppendDraft(WorkspaceSessionRoles.Assistant, "feito", "boot-000000000001", Tools: [read])]));

        Assert.Equal("SESSION_INVALID", asUser.Code);
        Assert.Equal("SESSION_INVALID", asBoot.Code);
        Assert.NotNull(CapabilityParameters.TextOf(SearchId));
    }

    private static void Golden(string name, JsonObject response)
    {
        var pretty = response.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).ReplaceLineEndings("\n");
        var path = ContractFiles.Path_("fixtures", "conversation", name);
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, pretty + "\n");
            return;
        }
        Assert.True(pretty == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            $"{name}: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }

    private sealed class ScriptedChat : IModelChatTransport
    {
        private readonly Queue<ChatTransportResult> _replies = new();

        public List<ChatRequest> Seen { get; } = [];

        public void Reply(string text = "", IReadOnlyList<ChatToolCall>? tools = null) =>
            _replies.Enqueue(new ChatTransportResult(text, "gpt-teste", 10, 5, tools));

        public Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest request, CancellationToken ct)
        {
            Seen.Add(request);
            return Task.FromResult(_replies.Count > 0 ? _replies.Dequeue() : new ChatTransportResult("", "gpt-teste", 1, 1));
        }

        public Task<ChatTransportResult> StreamChatAsync(Uri endpoint, string key, string model, ChatRequest request, Action<string> onText, CancellationToken ct) =>
            SendChatAsync(endpoint, key, model, request, ct);
    }

    private sealed class NoTransport : IModelTransport
    {
        public Task<ModelTransportResult> SendAsync(Uri endpoint, string key, string prompt, int maxTokens, CancellationToken ct) =>
            throw new InvalidOperationException("Não deveria chamar.");
    }
}
