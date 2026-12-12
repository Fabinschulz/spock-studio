using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// O idioma do código do projeto, dito a quem busca: no resumo do projeto, na resposta de search_project e na busca da tela. Só o motor
// decide o idioma (o índice o estima sem modelo nem rede); aqui se confere o que cada ponto de saída faz com a resposta dele.
public sealed class CodeLanguageTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    private const string Question = "Como funciona o cálculo do desconto para o cliente?";
    private const string Source = "public class Frete\n{\n    // calculo de frete do carrinho\n}\n";
    private readonly TempProject _project = TempProject.Dotnet();

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private string Authorize() => Workspace().Authorize(_project.Root).Project!.ProjectId;

    private McpServer Server(IKnowledgeSearchRuntime? search) => new("1.2.3", new ProjectContextTools(
        Workspace, new TestFilesFactory(), new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(_project.DataDir),
        new FileDecisionStore(_project.DataDir), _project.Root, McpScope.For(_project.Root), search, _project.DataDir).Tools());

    private static JsonObject Call(McpServer server, string tool, JsonObject arguments) =>
        McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments }))[^1]["result"]!.AsObject();

    private static string Text(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    private JsonObject Hit() => new()
    {
        ["filePath"] = "src/Frete.cs", ["hash"] = Hashing.Sha256(Source), ["heading"] = "Frete", ["startLine"] = 3, ["kind"] = "code", ["body"] = Source,
        ["indexedAt"] = "2026-12-08T09:00:00+00:00"
    };

    [Fact]
    public void Pergunta_em_portugues_sobre_codigo_em_ingles_avisa_na_busca_do_MCP_sem_tirar_o_resultado()
    {
        Authorize();
        _project.Write("src/Frete.cs", Source);

        var result = Call(Server(new FakeLanguage("en", mismatch: true, Hit())), "search_project", new JsonObject { ["query"] = Question });

        var text = Text(result);
        Assert.Contains("## src/Frete.cs:3 · Frete", text);
        Assert.Contains("A pergunta parece estar em português, e o código deste projeto está em inglês: pergunte em inglês, com os termos dos arquivos", text);
        Assert.Equal(CodeLanguages.MismatchNote(new SearchLanguage("en", "pt", true)), result["structuredContent"]!["languageNote"]!.GetValue<string>());
        Assert.Single(result["structuredContent"]!["results"]!.AsArray());
    }

    [Fact]
    public void Sem_resultado_o_aviso_acompanha_a_resposta_porque_e_a_causa_provavel()
    {
        Authorize();

        var result = Call(Server(new FakeLanguage("en", mismatch: true)), "search_project", new JsonObject { ["query"] = Question });

        Assert.Contains("Nada no índice", Text(result));
        Assert.Contains("o código deste projeto está em inglês", Text(result));
        Assert.NotNull(result["structuredContent"]!["languageNote"]);
    }

    [Fact]
    public void Pergunta_em_ingles_sobre_codigo_em_portugues_tambem_avisa()
    {
        Authorize();
        _project.Write("src/Frete.cs", Source);

        var result = Call(Server(new FakeLanguage("pt", mismatch: true, Hit())), "search_project", new JsonObject { ["query"] = "How is the freight calculated?" });

        Assert.Contains("A pergunta parece estar em inglês, e o código deste projeto está em português: pergunte em português", Text(result));
    }

    [Theory]
    [InlineData("pt", false)]
    [InlineData("en", false)]
    [InlineData(null, false)]
    public void Sem_diferenca_de_idioma_ou_sem_estimativa_nada_aparece(string? code, bool mismatch)
    {
        Authorize();
        _project.Write("src/Frete.cs", Source);

        var result = Call(Server(new FakeLanguage(code, mismatch, Hit())), "search_project", new JsonObject { ["query"] = Question });

        Assert.DoesNotContain("A pergunta parece estar em", Text(result));
        Assert.Null(result["structuredContent"]!["languageNote"]);
    }

    [Fact]
    public void Motor_sem_o_campo_de_idioma_segue_sem_aviso()
    {
        Authorize();
        _project.Write("src/Frete.cs", Source);

        var result = Call(Server(new FakeLanguage(null, false, Hit()) { Omit = true }), "search_project", new JsonObject { ["query"] = Question });

        Assert.Null(result["structuredContent"]!["languageNote"]);
        Assert.Contains("## src/Frete.cs:3", Text(result));
    }

    [Fact]
    public void O_resumo_do_projeto_diz_que_o_codigo_esta_em_ingles()
    {
        Authorize();

        var result = Call(Server(new FakeLanguage("en", false)), "project_briefing", new JsonObject());

        Assert.Contains("## Idioma do código\nO código deste projeto está em inglês (identificadores e nomes de arquivo): pergunte em inglês, com os termos dos arquivos.", Text(result));
        Assert.Equal("en", result["structuredContent"]!["codeLanguage"]!.GetValue<string>());
        Assert.Contains(result["structuredContent"]!["sections"]!.AsArray(), section => section!.GetValue<string>().StartsWith("## Idioma do código", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("pt")]
    [InlineData(null)]
    public void O_resumo_de_um_projeto_em_portugues_ou_sem_estimativa_nao_traz_a_secao(string? code)
    {
        Authorize();

        var result = Call(Server(new FakeLanguage(code, false)), "project_briefing", new JsonObject());

        Assert.DoesNotContain("Idioma do código", Text(result));
        Assert.Equal(code, result["structuredContent"]!["codeLanguage"]?.GetValue<string>());
    }

    [Fact]
    public void O_resumo_sem_a_busca_nesta_instalacao_sai_sem_a_secao()
    {
        Authorize();

        var result = Call(Server(null), "project_briefing", new JsonObject());

        Assert.DoesNotContain("Idioma do código", Text(result));
        Assert.Null(result["structuredContent"]!["codeLanguage"]);
    }

    [Fact]
    public void O_resumo_nao_cai_quando_o_motor_esta_fora_do_ar()
    {
        Authorize();

        var result = Call(Server(new FakeLanguage("en", false) { Fails = true }), "project_briefing", new JsonObject());

        Assert.False(result["isError"]!.GetValue<bool>());
        Assert.Null(result["structuredContent"]!["codeLanguage"]);
    }

    [Fact]
    public void A_pergunta_ao_motor_pede_so_o_idioma_e_nao_leva_o_texto_de_nenhuma_busca()
    {
        Authorize();
        var runtime = new FakeLanguage("en", false);

        Call(Server(runtime), "project_briefing", new JsonObject());

        var asked = Assert.Single(runtime.Requests);
        Assert.Equal("language", asked["graph"]!["op"]!.GetValue<string>());
        Assert.Equal(1, asked["limit"]!.GetValue<int>());
    }

    [Fact]
    public void Os_textos_dizem_o_idioma_certo_e_so_o_ingles_entra_no_resumo()
    {
        Assert.Null(CodeLanguages.BriefingLine("pt"));
        Assert.Null(CodeLanguages.BriefingLine(null));
        Assert.Contains("inglês", CodeLanguages.BriefingLine("en"));
        Assert.Null(CodeLanguages.MismatchNote(new SearchLanguage("en", "en", false)));
        Assert.Null(CodeLanguages.MismatchNote(new SearchLanguage(null, "pt", false)));
        Assert.Null(CodeLanguages.MismatchNote(null));
        Assert.Null(CodeLanguages.Parse("fr"));
    }

    // A pasta de dados e o aplicativo não aparecem: o motor só devolve o idioma estimado do que já está no índice.
    private sealed class FakeLanguage(string? code, bool mismatch, params JsonObject[] hits) : IKnowledgeSearchRuntime
    {
        public bool Omit { get; init; }
        public bool Fails { get; init; }
        public List<JsonObject> Requests { get; } = [];

        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            if (Fails) throw new InvalidOperationException("fora do ar");
            Requests.Add(request);
            var reply = new JsonObject { ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = true, ["hits"] = new JsonArray(hits.Select(hit => (JsonNode)hit.DeepClone()).ToArray()) };
            if (request["graph"] is JsonObject { } graph && graph["op"]!.GetValue<string>() == "language")
                reply["graph"] = new JsonObject { ["language"] = code, ["reason"] = "ok" };
            else if (!Omit)
                reply["language"] = new JsonObject { ["code"] = code, ["query"] = mismatch ? (code == "en" ? "pt" : "en") : code, ["mismatch"] = mismatch };
            return Task.FromResult(reply);
        }
    }
}

// De ponta a ponta, com o Python de verdade: um projeto com identificadores e nomes de arquivo em inglês (e comentários em português) e a
// pergunta em português. O idioma sai do índice que o aplicativo montou, sem modelo nem rede.
public sealed class CodeLanguageEndToEndTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private const string Question = "Como funciona o cálculo do desconto para o cliente?";

    private static readonly string[] English =
    [
        "OrderRecord", "CustomerRecord", "PaymentRecord", "InvoiceRecord", "DiscountPolicy", "ShipmentTracker", "CancelOrder", "ApproveRefund",
        "ProductCatalog", "StockBalance", "CalculateTax", "DeliveryWindow", "SupplierContract", "BillingCycle", "InstallmentPlan", "CheckoutSession",
        "CartItem", "AddressBook", "EmployeeRoster", "StudentRecord"
    ];

    private static readonly string[] Portuguese =
    [
        "PedidoRegistro", "ClienteRegistro", "PagamentoRegistro", "FaturaRegistro", "PoliticaDesconto", "RastreadorEntrega", "CancelarPedido",
        "AprovarEstorno", "CatalogoProduto", "SaldoEstoque", "CalcularImposto", "JanelaEntrega", "ContratoFornecedor", "CicloCobranca",
        "PlanoParcelas", "SessaoCarrinho", "LivroEnderecos", "FolhaFuncionarios", "RegistroAluno", "ValidarVencimento"
    ];

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public LoopbackAiRuntime Runtime { get; } = new();
        public string ProjectId { get; }
        public EngineSession Session { get; }
        public McpServer Server { get; }
        private readonly KnowledgeRefreshService _refresh;

        public Setup(IEnumerable<string> names, string comment)
        {
            foreach (var folder in new[] { "Core", "Api" })
                foreach (var name in names)
                    Project.Write($"src/{folder}/{name}.cs", $"namespace App.{folder};\n\npublic class {name}\n{{\n    // {comment}\n    public int Run() => 1;\n}}\n");
            var engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            ProjectId = engine.Workspace.Authorize(Project.Root).Project!.ProjectId;
            var store = new FileKnowledgeRefreshStore(Project.DataDir);
            _refresh = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), Runtime, Runtime, store, Project.DataDir, new FakeClock { UtcNow = Now }, store);
            var search = new ProjectIndexSearch(engine.Files, new FileDecisionStore(Project.DataDir), Runtime, Project.DataDir);
            var profiles = new TechnologyProfileService(engine.Configure, null!, engine.Workspace, null!, new FakeClock());
            Session = new EngineSession("test", profiles: profiles, knowledgeSearch: new ProjectContentSearchService(engine.Workspace, Runtime, search));
            Server = new McpServer("1.2.3", new ProjectContextTools(
                () => engine.Workspace, engine.Files, new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(Project.DataDir),
                new FileDecisionStore(Project.DataDir), Project.Root, McpScope.Of(ProjectId), Runtime, Project.DataDir).Tools());
        }

        public async Task IndexAsync()
        {
            await Runtime.EnsureReadyAsync(CancellationToken.None);
            await _refresh.RefreshAsync(ProjectId, CancellationToken.None);
        }

        public JsonObject Tool(string name, JsonObject arguments) =>
            McpWire.Exchange(Server, McpWire.Initialize(), McpWire.Initialized,
                McpWire.Request(1, "tools/call", new JsonObject { ["name"] = name, ["arguments"] = arguments }))[^1]["result"]!.AsObject();

        public JsonObject ScreenSearch(string query) =>
            Session.Handle(new JsonObject
            {
                ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.EngineeringKnowledgeSearch,
                ["params"] = new JsonObject { ["projectId"] = ProjectId, ["query"] = query }
            }.ToJsonString()).Response["result"]!.AsObject();

        public void Dispose()
        {
            Runtime.ShutdownAsync().GetAwaiter().GetResult();
            Project.Dispose();
        }
    }

    private static string Text(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    [Fact]
    public async Task Indice_em_ingles_e_pergunta_em_portugues_o_resumo_a_ferramenta_e_a_tela_avisam()
    {
        using var s = new Setup(English, "calcula o desconto do pedido quando o cliente paga");
        await s.IndexAsync();

        var briefing = s.Tool("project_briefing", new JsonObject());
        Assert.Contains("O código deste projeto está em inglês", Text(briefing));
        Assert.Equal("en", briefing["structuredContent"]!["codeLanguage"]!.GetValue<string>());

        var search = s.Tool("search_project", new JsonObject { ["query"] = Question });
        Assert.Contains("pergunte em inglês, com os termos dos arquivos", Text(search));
        var note = search["structuredContent"]!["languageNote"]!.GetValue<string>();

        var screen = s.ScreenSearch(Question);
        Assert.Equal("read", screen["state"]!.GetValue<string>());
        Assert.Equal(note, screen["languageNote"]!.GetValue<string>());
    }

    [Fact]
    public async Task Pergunta_em_ingles_sobre_indice_em_ingles_nao_avisa_em_lugar_nenhum()
    {
        using var s = new Setup(English, "calcula o desconto do pedido quando o cliente paga");
        await s.IndexAsync();

        const string question = "How does the discount get calculated for the customer?";
        Assert.DoesNotContain("A pergunta parece estar em", Text(s.Tool("search_project", new JsonObject { ["query"] = question })));
        Assert.Null(s.ScreenSearch(question)["languageNote"]);
    }

    [Fact]
    public async Task Indice_em_portugues_nada_aparece_para_uma_pergunta_em_portugues()
    {
        using var s = new Setup(Portuguese, "calculates the order discount when the customer pays");
        await s.IndexAsync();

        var briefing = s.Tool("project_briefing", new JsonObject());
        Assert.DoesNotContain("Idioma do código", Text(briefing));
        var search = s.Tool("search_project", new JsonObject { ["query"] = Question });
        Assert.Null(search["structuredContent"]!["languageNote"]);
        Assert.Null(s.ScreenSearch(Question)["languageNote"]);
    }

    [Fact]
    public async Task Projeto_pequeno_demais_e_nao_sei_e_nada_aparece()
    {
        using var s = new Setup(English.Take(2), "x");
        await s.IndexAsync();

        Assert.DoesNotContain("Idioma do código", Text(s.Tool("project_briefing", new JsonObject())));
        Assert.Null(s.Tool("project_briefing", new JsonObject())["structuredContent"]!["codeLanguage"]);
        Assert.Null(s.ScreenSearch(Question)["languageNote"]);
    }

    [Fact]
    public async Task Sem_indice_nada_aparece_e_a_busca_nao_quebra()
    {
        using var s = new Setup(English, "x");
        await s.Runtime.EnsureReadyAsync(CancellationToken.None);

        Assert.DoesNotContain("Idioma do código", Text(s.Tool("project_briefing", new JsonObject())));
        Assert.Equal("notIndexed", s.ScreenSearch(Question)["state"]!.GetValue<string>());
    }
}
