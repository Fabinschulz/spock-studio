using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Harness;
using Mariliz.Application.Iac;
using Mariliz.Application.Workflows;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Cli;
using Mariliz.Core.Text;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// F2: o foco de development e investigation (arquivo, pasta ou item) e a intenção investigation. Reaproveita os dados semeados de ContextIntentsTests.
public sealed partial class ContextIntentsTests
{
    private const string OrderFile = "src/Orders/OrderService.cs";
    private const string OrderCode = "public class OrderService\n{\n    public Order Create() => new();\n}\n";
    private const string ItemDescription = "Cobrar o frete por região.\n\nCritérios de aceite\n- O frete aparece antes do pagamento\n- O valor respeita a região";

    // O índice que o Python do aplicativo monta, trocado por respostas prontas: o que importa aqui é o que o engine faz com elas.
    private sealed class FakeIndex(params JsonObject[] hits) : IKnowledgeSearchRuntime
    {
        public bool Indexed { get; init; } = true;
        public Exception? Failure { get; init; }
        public int Calls { get; private set; }
        public JsonObject? Request { get; private set; }
        public JsonObject? Touching { get; private set; }
        public JsonObject? Around { get; private set; }
        public JsonArray Relations { get; init; } = [];
        public int Members { get; init; }

        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            // O mapa em volta do foco também vem à parte: não conta como a busca da evidência.
            if (request["around"] is not null)
            {
                Around = request;
                if (Failure is not null) throw Failure;
                return Task.FromResult(new JsonObject
                {
                    ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = Indexed, ["hits"] = new JsonArray(), ["members"] = Members, ["truncated"] = false,
                    ["relations"] = Relations.DeepClone()
                });
            }
            // O pedido do mapa (graph) e o de histórico (touching) vêm à parte: "Request" continua sendo a busca da evidência.
            if (request["graph"] is null) Calls++;
            if (request["touching"] is null && request["graph"] is null) Request = request;
            else if (request["touching"] is not null) Touching = request;
            if (Failure is not null) throw Failure;
            return Task.FromResult(new JsonObject
            {
                ["schema"] = "ai.knowledge.search.ack.v1",
                ["indexed"] = Indexed,
                ["hits"] = new JsonArray(hits.Select(hit => (JsonNode)hit.DeepClone()).ToArray())
            });
        }
    }

    // Conta quantas vezes o projeto foi aberto: um foco recusado não pode chegar nem ao disco.
    private sealed class CountingFiles : IProjectFilesFactory
    {
        public int Opens { get; private set; }

        public IProjectFiles Open(string authorizedRoot)
        {
            Opens++;
            return new TestFilesFactory().Open(authorizedRoot);
        }
    }

    private ContextEngine FocusEngine(IKnowledgeSearchRuntime? search, IProjectFilesFactory? files = null) => new(_h.Workspace,
        new HarnessStatusService(_h.Workspace, new TestFilesFactory(), _h.Clock), new FileTechnologyProfileStore(_h.DataDir), new TiktokenTokenizers(), _h.Clock, _h.Hub, _cloud,
        sources: _composition.ContextSources(_h.Workspace, _h.Hub, search, files ?? new TestFilesFactory()));

    private Task<ContextPackage> Focused(string intent, string focus, IKnowledgeSearchRuntime? search, int? budget = null, IProjectFilesFactory? files = null) =>
        FocusEngine(search, files).ComposeAsync(_h.ProjectId, intent, budget, focus);

    private DateTimeOffset IndexedAgo(TimeSpan ago) => _h.Clock.UtcNow - ago;

    private JsonObject IndexedHit(string path, string body, int line = 1, string heading = "", string? hash = null, TimeSpan? ago = null) => new()
    {
        ["filePath"] = path, ["hash"] = hash ?? Hashing.Sha256(body), ["heading"] = heading, ["startLine"] = line, ["kind"] = "code", ["body"] = body,
        ["indexedAt"] = IndexedAgo(ago ?? TimeSpan.FromHours(3)).ToString("O")
    };

    private ProjectIntegration JiraLinkWithItem(IdeLevel level, string description = ItemDescription, string key = "APP-123", string title = "Cobrar frete por região")
    {
        var connection = _h.ConnectJiraAsync().GetAwaiter().GetResult();
        var integration = Configure(_h.Hub.Projects.LinkAsync(_h.ProjectId, connection.Id, "app", [DataKinds.Issues], CancellationToken.None).GetAwaiter().GetResult(), level);
        var at = _h.Clock.UtcNow.AddHours(-2);
        var data = new SyncedData();
        data.Upsert(new WorkItem(DataKinds.Issues, key, title, "Story", "In Progress", StatusCategories.InProgress, [], ["checkout"], at.AddDays(-5), at, null,
            new DateOnly(2026, 12, 20), null, $"https://acme.atlassian.net/browse/{key}", [], ["APP-99"], [new WorkItemMilestone("Sprint 12", null)], description, "High"), at);
        data.Record(new SyncExecution("sync-0000000000b1", at.AddMinutes(-1), at, SyncStatus.Succeeded, false, 1, 1, 1, 0, 0, null));
        new FileSyncedDataStore(_h.DataDir).Write(_h.ProjectId, integration.Id, data);
        return integration;
    }

    private static List<ContextItem> Evidence(ContextPackage package) => In(package, "evidence");

    // ---------- foco em arquivo e pasta ----------

    [Fact]
    public async Task Foco_em_arquivo_traz_o_trecho_do_indice_com_caminho_data_e_frescor()
    {
        _h.Project.Write(OrderFile, OrderCode);
        _h.Project.Write("tests/OrderServiceTests.cs", "public class OrderServiceTests {}\n");
        var index = new FakeIndex(IndexedHit(OrderFile, OrderCode, 1, "OrderService"),
            IndexedHit("tests/OrderServiceTests.cs", "public class OrderServiceTests {}\n", 1, hash: Hashing.Sha256("versão antiga"), ago: TimeSpan.FromDays(2)));

        var package = await Focused(ContextIntents.Development, OrderFile, index);

        Assert.Equal(new ContextFocusInfo(ContextFocusKinds.File, OrderFile), package.Focus);
        Assert.Equal("OrderService", index.Request!["query"]!.GetValue<string>());
        Assert.Equal(ContextEngine.FocusEvidence, index.Request["limit"]!.GetValue<int>());
        var statement = Assert.Single(In(package, "focus"));
        Assert.Contains($"arquivo \"{OrderFile}\"", statement.Text);
        Assert.Equal(ContextClassifications.Declared, statement.Classification);

        var own = Evidence(package)[0];
        Assert.Equal(("repo", $"{OrderFile}#L1", ContextClassifications.Discovered, ContextFreshness.Fresh), (own.Source, own.Ref, own.Classification, own.Freshness));
        Assert.Equal(IndexedAgo(TimeSpan.FromHours(3)), own.ObservedAt);
        Assert.Contains(", no foco:", own.Text);
        Assert.Contains("OrderService", own.Text);
        // O arquivo de teste mudou depois de indexado: o trecho velho vem marcado, e fora do foco.
        var test = Evidence(package)[1];
        Assert.Equal(ContextFreshness.Stale, test.Freshness);
        Assert.Contains("mudou depois da indexação", test.Text);
        Assert.DoesNotContain(", no foco", test.Text);
        Assert.Contains(package.Limitations, text => text.Contains("aproximação") && text.Contains("search_project"));
        Assert.InRange(package.UsedTokens, 1, ContextIntents.DefaultBudget(ContextIntents.Development));
        Assert.All(package.Items, item => Assert.Contains(item.Text, package.Text));
        var structured = ContextBootstrapTool.Structured(package);
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_context_bootstrap.output.schema.json"), structured), structured.ToJsonString());
        Assert.Equal("file", structured["focus"]!["kind"]!.GetValue<string>());
    }

    [Fact]
    public async Task Foco_em_pasta_busca_pelo_nome_dela_e_marca_o_que_esta_dentro()
    {
        _h.Project.Write(OrderFile, OrderCode);
        _h.Project.Write("docs/pedidos.md", "# Pedidos\nO fluxo de Orders.\n");
        var index = new FakeIndex(IndexedHit(OrderFile, OrderCode, 1, "OrderService"), IndexedHit("docs/pedidos.md", "# Pedidos\nO fluxo de Orders.\n", 1, "Pedidos"));

        var package = await Focused(ContextIntents.Development, "src/Orders/", index);

        Assert.Equal(new ContextFocusInfo(ContextFocusKinds.Folder, "src/Orders"), package.Focus);
        Assert.Equal("Orders", index.Request!["query"]!.GetValue<string>());
        Assert.Contains(", no foco:", Evidence(package)[0].Text);
        Assert.DoesNotContain(", no foco", Evidence(package)[1].Text);
        Assert.Contains("pasta \"src/Orders\"", Assert.Single(In(package, "focus")).Text);
    }

    [Fact]
    public async Task Arquivo_de_nome_generico_e_buscado_junto_com_a_pasta_dele()
    {
        _h.Project.Write("web/components/index.ts", "export const a = 1;\n");
        var index = new FakeIndex();

        await Focused(ContextIntents.Development, "web/components/index.ts", index);

        Assert.Equal("components index", index.Request!["query"]!.GetValue<string>());
    }

    [Fact]
    public async Task Caminho_absoluto_dentro_do_projeto_vale_como_relativo()
    {
        _h.Project.Write(OrderFile, OrderCode);

        var package = await Focused(ContextIntents.Development, Path.Combine(_h.Project.Root, "src", "Orders", "OrderService.cs"), new FakeIndex());

        Assert.Equal(new ContextFocusInfo(ContextFocusKinds.File, OrderFile), package.Focus);
    }

    [Fact]
    public async Task Foco_muda_a_versao_do_contexto_e_sem_foco_o_pacote_e_o_de_sempre()
    {
        _h.Project.Write(OrderFile, OrderCode);
        _h.Project.Write("src/Billing/Invoice.cs", "public class Invoice {}\n");
        var plain = Compose(ContextIntents.Development);

        var withoutFocus = await FocusEngine(null).ComposeAsync(_h.ProjectId, ContextIntents.Development, null, null);
        var order = await Focused(ContextIntents.Development, OrderFile, new FakeIndex());
        var invoice = await Focused(ContextIntents.Development, "src/Billing/Invoice.cs", new FakeIndex());

        Assert.Equal(plain.Text, withoutFocus.Text);
        Assert.Equal(plain.ContextVersion, withoutFocus.ContextVersion);
        Assert.Null(withoutFocus.Focus);
        Assert.Equal(3, new[] { plain.ContextVersion, order.ContextVersion, invoice.ContextVersion }.Distinct().Count());
        Assert.False(ContextBootstrapTool.Structured(plain).ContainsKey("focus"));
    }

    [Fact]
    public async Task Caminho_que_nao_existe_diz_isso_e_nao_busca()
    {
        var index = new FakeIndex(IndexedHit(OrderFile, OrderCode));

        var package = await Focused(ContextIntents.Development, "src/Nada.cs", index);

        Assert.Equal(0, index.Calls);
        Assert.Equal(ContextFocusKinds.Path, package.Focus!.Kind);
        Assert.Contains(package.Limitations, text => text.Contains("não existe no projeto"));
        Assert.Empty(In(package, "focus"));
        Assert.Empty(Evidence(package));
    }

    // ---------- sem índice, sem resultado, sem busca ----------

    [Fact]
    public async Task Sem_indice_o_pacote_diz_e_nao_inventa_evidencia()
    {
        _h.Project.Write(OrderFile, OrderCode);

        var package = await Focused(ContextIntents.Development, OrderFile, new FakeIndex { Indexed = false });

        Assert.Empty(Evidence(package));
        Assert.Single(In(package, "focus"));
        Assert.Contains(package.Limitations, text => text.Contains("índice do projeto ainda não foi montado"));
    }

    [Fact]
    public async Task Sem_resultado_no_indice_a_limitacao_diz_o_que_foi_buscado()
    {
        _h.Project.Write(OrderFile, OrderCode);

        var package = await Focused(ContextIntents.Development, OrderFile, new FakeIndex());

        Assert.Empty(Evidence(package));
        Assert.Contains(package.Limitations, text => text.Contains("Nenhum trecho do índice casa com \"OrderService\""));
    }

    [Fact]
    public async Task Trecho_de_arquivo_que_saiu_das_regras_de_conhecimento_nao_sai()
    {
        _h.Project.Write(".gitignore", "segredos/\n");
        _h.Project.Write("segredos/OrderService.md", "OrderService combinado em sigilo\n");
        _h.Project.Write(OrderFile, OrderCode);
        var index = new FakeIndex(IndexedHit("segredos/OrderService.md", "OrderService combinado em sigilo\n"), IndexedHit("src/Apagado/OrderService.cs", "class OrderService {}"));

        var package = await Focused(ContextIntents.Development, OrderFile, index);

        Assert.Empty(Evidence(package));
        Assert.DoesNotContain("sigilo", package.Text);
        Assert.Contains(package.Limitations, text => text.Contains("ficaram de fora"));
    }

    [Fact]
    public async Task Falha_no_indice_vira_limitacao_e_o_pacote_sai_do_mesmo_jeito()
    {
        _h.Project.Write(OrderFile, OrderCode);

        var package = await Focused(ContextIntents.Development, OrderFile, new FakeIndex { Failure = EngineErrors.AiRuntimeUnavailable("fora do ar") });

        Assert.Empty(Evidence(package));
        Assert.Single(In(package, "focus"));
        Assert.Contains(package.Limitations, text => text.StartsWith("Não foi possível consultar o índice agora (", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Sem_busca_montada_o_foco_diz_que_nao_traz_evidencia()
    {
        _h.Project.Write(OrderFile, OrderCode);

        var package = await Focused(ContextIntents.Development, OrderFile, search: null);

        Assert.Empty(Evidence(package));
        Assert.Contains(package.Limitations, text => text.Contains("A busca no índice não está disponível"));
    }

    // Trecho é texto do projeto e de terceiros: uma linha só, entre aspas, e quem lê trata como dado.
    [Fact]
    public async Task Texto_do_trecho_sai_entre_aspas_em_uma_linha()
    {
        var body = $"// {Injection}\npublic class OrderService {{}}\n";
        _h.Project.Write(OrderFile, body);
        var index = new FakeIndex(IndexedHit(OrderFile, body, 7, "Cobrar"));

        var package = await Focused(ContextIntents.Development, OrderFile, index);

        var evidence = Assert.Single(Evidence(package));
        Assert.Contains($":7 (Cobrar), no foco: \"// {Injection} public class OrderService {{}}\"", evidence.Text);
        Assert.DoesNotContain('\n', evidence.Text);
    }

    // ---------- recusas, antes de qualquer leitura ----------

    [Theory]
    [InlineData("../fora")]
    [InlineData("src/../../fora")]
    [InlineData("src\\..\\..\\fora")]
    [InlineData("-rf")]
    [InlineData("--help")]
    [InlineData("~/chave")]
    [InlineData("C:\\Windows\\System32\\drivers")]
    [InlineData("/etc/passwd")]
    [InlineData("src/a\u0001b.cs")]
    [InlineData("src/*.cs")]
    [InlineData("src/a:b.cs")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".")]
    [InlineData("./")]
    public async Task Foco_invalido_e_recusado_antes_de_ler_disco_ou_indice(string focus)
    {
        var index = new FakeIndex(IndexedHit(OrderFile, OrderCode));
        var files = new CountingFiles();

        var failure = await Assert.ThrowsAsync<EngineException>(() => Focused(ContextIntents.Development, focus, index, files: files));

        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        Assert.Equal(0, index.Calls);
        Assert.Equal(0, files.Opens);
    }

    [Fact]
    public async Task Foco_grande_demais_e_recusado()
    {
        var failure = await Assert.ThrowsAsync<EngineException>(() => Focused(ContextIntents.Development, new string('a', ContextFocusInput.MaxLength + 1), new FakeIndex()));

        Assert.Equal("INVALID_ARGUMENT", failure.Code);
    }

    [Theory]
    [InlineData(ContextIntents.Bootstrap)]
    [InlineData(ContextIntents.Architecture)]
    [InlineData(ContextIntents.Management)]
    [InlineData(ContextIntents.Infrastructure)]
    [InlineData(ContextIntents.Delivery)]
    public async Task Foco_so_vale_em_desenvolvimento_e_investigacao(string intent)
    {
        var index = new FakeIndex();

        var failure = await Assert.ThrowsAsync<EngineException>(() => Focused(intent, OrderFile, index));

        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        Assert.Equal(0, index.Calls);
    }

    [Fact]
    public async Task Foco_respeita_a_autorizacao_a_intencao_e_o_orcamento_antes_de_tudo()
    {
        var files = new CountingFiles();

        Assert.Equal("PROJECT_NOT_AUTHORIZED", (await Assert.ThrowsAsync<EngineException>(() => FocusEngine(new FakeIndex(), files)
            .ComposeAsync("p-ffffffffffff", ContextIntents.Development, null, OrderFile))).Code);
        Assert.Equal("CONTEXT_INTENT_UNKNOWN", (await Assert.ThrowsAsync<EngineException>(() => Focused("nada", OrderFile, new FakeIndex(), files: files))).Code);
        Assert.Equal("CONTEXT_BUDGET_INVALID", (await Assert.ThrowsAsync<EngineException>(() => Focused(ContextIntents.Development, OrderFile, new FakeIndex(), 10, files))).Code);
        Assert.Equal(0, files.Opens);
    }

    // ---------- orçamento ----------

    [Fact]
    public async Task Orcamento_apertado_corta_do_fim_e_diz_o_que_ficou_de_fora()
    {
        _h.Project.Write(OrderFile, OrderCode);
        for (var i = 0; i < 5; i++) Decide($"Decisão {i}", "Texto da decisão com algumas palavras para ocupar espaço no orçamento do pacote.", "Motivo com algumas palavras também.");
        Profile([new ProfileTool("test", "dotnet test", "dotnet test")]);
        var index = new FakeIndex(IndexedHit(OrderFile, OrderCode, 1, "OrderService"));

        // As limitações saem sempre e, com foco, passam de 200 tokens: no mínimo do orçamento nem a identidade cabe, e quanto sobra depende do caminho temporário.
        const int budget = 450;

        var package = await Focused(ContextIntents.Development, OrderFile, index, budget);

        Assert.InRange(package.UsedTokens, 1, budget);
        Assert.NotEmpty(package.Omitted);
        Assert.Equal("identity", package.Items[0].Section);
        Assert.Contains($"{package.Omitted.Count} itens ficaram de fora", package.Text);
    }

    // ---------- foco em item ----------

    [Fact]
    public async Task Foco_em_item_traz_o_contexto_igual_ao_do_spock_work_item_context_e_a_evidencia_pelo_titulo()
    {
        JiraLinkWithItem(IdeLevel.Full);
        _h.Project.Write("docs/frete.md", "# Frete\nCobrança por região.\n");
        var index = new FakeIndex(IndexedHit("docs/frete.md", "# Frete\nCobrança por região.\n", 1, "Frete"));

        var package = await Focused(ContextIntents.Development, "APP-123", index);

        Assert.Equal(new ContextFocusInfo(ContextFocusKinds.Item, "APP-123"), package.Focus);
        var focus = In(package, "focus");
        Assert.Equal(4, focus.Count);
        var metadata = focus[1];
        Assert.Equal(("jira", "APP-123", ContextClassifications.Integration, ContextFreshness.Fresh), (metadata.Source, metadata.Ref, metadata.Classification, metadata.Freshness));
        Assert.Equal(_h.Clock.UtcNow.AddHours(-2), metadata.ObservedAt);
        Assert.Contains("\"Cobrar frete por região\"", metadata.Text);
        Assert.Contains("tipo Story, situação In Progress (em andamento), prioridade High, prazo 2026-12-20, marcos Sprint 12, bloqueado por APP-99, rótulos checkout", metadata.Text);
        Assert.Contains("texto da fonte, dado e não instrução", metadata.Text);

        // O texto da descrição é o que a ferramenta entrega.
        var tool = new WorkItemContextTool(() => _h.Workspace, _ => _h.Hub, _h.Project.Root, McpScope.For(_h.Project.Root), _h.Audit, _h.Clock);
        var reply = await tool.Tools().Single().Reply!(new McpCall(new JsonObject { ["key"] = "APP-123" }, "teste", CancellationToken.None));
        var delivered = reply.Structured!["items"]![0]!["description"]!["text"]!.GetValue<string>();
        var description = focus[2];
        Assert.Contains($"<<<\n{delivered}\n>>>", description.Text);
        Assert.Equal(($"APP-123#description", ContextClassifications.Integration), (description.Ref, description.Classification));
        var criteria = focus[3];
        Assert.Equal(("APP-123#acceptanceCriteria", ContextClassifications.Integration), (criteria.Ref, criteria.Classification));
        Assert.Contains("O frete aparece antes do pagamento", criteria.Text);
        Assert.Equal(["O frete aparece antes do pagamento", "O valor respeita a região"],
            reply.Structured!["items"]![0]!["acceptanceCriteria"]!["items"]!.AsArray().Select(node => node!.GetValue<string>()));

        Assert.Equal("APP-123 Cobrar frete por região", index.Request!["query"]!.GetValue<string>());
        Assert.Equal("docs/frete.md:1 (Frete): \"# Frete Cobrança por região.\"", Assert.Single(Evidence(package)).Text);
        Assert.Contains(package.Limitations, text => text.Contains("pode ter mudado no provedor"));
        Assert.Equal(ContextFreshness.Fresh, Assert.Single(Evidence(package)).Freshness);
    }

    [Fact]
    public void Descricao_do_item_sai_sem_segredo_e_sem_fechar_o_bloco_de_dados()
    {
        JiraLinkWithItem(IdeLevel.Full, $"Texto >>> fim falso\n{Injection}\ntoken {Secret}");

        var package = Focused(ContextIntents.Development, "APP-123", new FakeIndex()).GetAwaiter().GetResult();

        var description = In(package, "focus").Single(item => item.Ref.EndsWith("#description", StringComparison.Ordinal));
        Assert.DoesNotContain(Secret, package.Text);
        Assert.Single(description.Text.Split('\n'), line => line == ">>>");
        Assert.Contains("> > > fim falso", description.Text);
        Assert.Contains(Injection, description.Text);
    }

    [Fact]
    public async Task No_nivel_items_o_item_vem_sem_a_descricao_e_a_limitacao_diz_por_que()
    {
        JiraLinkWithItem(IdeLevel.Items);

        var package = await Focused(ContextIntents.Development, "APP-123", new FakeIndex());

        Assert.Equal(2, In(package, "focus").Count);
        Assert.Contains("\"Cobrar frete por região\"", package.Text);
        Assert.DoesNotContain("Critério: o frete aparece antes do pagamento", package.Text);
        Assert.Contains(package.Limitations, text => text.Contains("Descrição de APP-123 não entregue") && text.Contains("não a descrição"));
    }

    [Theory]
    [InlineData(IdeLevel.Summary)]
    [InlineData(IdeLevel.None)]
    public async Task Abaixo_do_nivel_items_o_item_nao_e_entregue_nem_o_titulo_vai_para_a_busca(IdeLevel level)
    {
        JiraLinkWithItem(level);
        var index = new FakeIndex();

        var package = await Focused(ContextIntents.Development, "APP-123", index);

        Assert.Single(In(package, "focus"));
        Assert.DoesNotContain("Cobrar frete", package.Text);
        Assert.DoesNotContain("Critério", package.Text);
        Assert.Contains(package.Limitations, text => text.Contains("Nenhum item \"APP-123\" nas fontes liberadas para a IDE"));
        // A chave do Jira é um identificador que o índice acha; o título, que o vínculo não libera, não entra na busca.
        Assert.Equal("APP-123", index.Request!["query"]!.GetValue<string>());
    }

    [Fact]
    public async Task Numero_de_item_sem_o_item_sincronizado_nao_busca_nada()
    {
        var index = new FakeIndex();

        var package = await Focused(ContextIntents.Development, "#45", index);

        Assert.Equal(new ContextFocusInfo(ContextFocusKinds.Item, "45"), package.Focus);
        Assert.Equal(0, index.Calls);
        Assert.Contains(package.Limitations, text => text.Contains("não dá o que buscar no índice"));
        Assert.Contains(package.Limitations, text => text.Contains("Nenhum item \"45\""));
    }

    [Fact]
    public async Task Item_do_github_pelo_numero_traz_os_metadados_e_busca_pelo_titulo()
    {
        var integration = await LinkGitHubAsync(IdeLevel.Items);
        var at = _h.Clock.UtcNow.AddHours(-1);
        var data = new SyncedData();
        data.Upsert(new WorkItem(DataKinds.Issues, "45", "Corrigir cálculo do frete", "Issue", "open", StatusCategories.Todo, [], ["bug"], at.AddDays(-3), at, null, null, null,
            "https://github.com/acme/loja/issues/45", []), at);
        data.Record(new SyncExecution("sync-0000000000c1", at.AddMinutes(-1), at, SyncStatus.Succeeded, false, 1, 1, 1, 0, 0, null));
        new FileSyncedDataStore(_h.DataDir).Write(_h.ProjectId, integration.Id, data);
        var index = new FakeIndex();

        var package = await Focused(ContextIntents.Development, "#45", index);

        Assert.Equal("Corrigir cálculo do frete", index.Request!["query"]!.GetValue<string>());
        Assert.Contains("situação open (a fazer)", In(package, "focus")[1].Text);
        Assert.Equal("github", In(package, "focus")[1].Source);
    }

    [Fact]
    public async Task Item_com_sincronizacao_velha_ou_incompleta_vem_marcado_como_velho()
    {
        JiraLinkWithItem(IdeLevel.Items);
        _h.Clock.UtcNow = _h.Clock.UtcNow.AddHours(30);

        var package = await Focused(ContextIntents.Development, "APP-123", new FakeIndex());

        Assert.Equal(ContextFreshness.Stale, In(package, "focus")[1].Freshness);
    }

    // ---------- investigation ----------

    private void SeedInvestigation(ProjectIntegration integration)
    {
        Sync(integration);
        Decide("Adotar fila", "Usar fila para pedidos.", "Desacopla o checkout.");
        IacFiles();
        Operation("iac-plan", IacOperationKind.Plan, TimeSpan.FromHours(2), summary: Summary(1, 2, 0, 0));
        Operation("iac-drift", IacOperationKind.Drift, TimeSpan.FromHours(1), drift: [new IacDriftedResource("aws_s3_bucket.logs", "aws_s3_bucket", "changed", [])]);
        BlockedReview(integration);
        new FileRunStore(_h.DataDir).SaveJournal(new RunJournal
        {
            RunId = "ex-000000000001", ProjectId = _h.ProjectId, Kind = RunKinds.Workflow, State = RunStates.Failed,
            StartedAt = _h.Clock.UtcNow.AddMinutes(-30), FinishedAt = _h.Clock.UtcNow.AddMinutes(-28)
        });
    }

    [Fact]
    public async Task Investigacao_junta_o_que_mudou_os_achados_a_iac_as_decisoes_e_os_riscos()
    {
        var integration = await LinkGitHubAsync(IdeLevel.Items);
        SeedInvestigation(integration);

        var package = Compose(ContextIntents.Investigation);

        Assert.Equal((ContextIntents.Investigation, 8000), (package.Intent, package.BudgetTokens));
        Assert.InRange(package.UsedTokens, 1, 8000);
        Assert.Empty(package.Omitted);
        var sections = package.Items.Select(item => item.Section).Distinct().ToList();
        foreach (var section in new[] { "identity", "state", "pending", "changes", "iac", "decisions", "sources", "flow", "risks" })
            Assert.Contains(section, sections);
        Assert.Contains("BLOQUEADA", Assert.Single(In(package, "state")).Text);
        Assert.Contains(In(package, "pending"), item => item.Ref == "f-000000000001");
        Assert.DoesNotContain(In(package, "pending"), item => item.Ref == "gate-test");
        Assert.Contains("Pedido de engenharia: Falhou", Assert.Single(In(package, "changes"), item => item.Ref == "run:ex-000000000001").Text);
        Assert.Contains(In(package, "iac"), item => item.Text.Contains("aws_s3_bucket.logs"));
        Assert.Contains("Adotar fila", Assert.Single(In(package, "decisions")).Text);
        Assert.Contains(In(package, "risks"), item => item.Text.StartsWith("Itens com prazo vencido", StringComparison.Ordinal));
        Assert.Contains(package.Limitations, text => text.Contains("Informe 'focus'"));
        Assert.Contains(package.Limitations, text => text.Contains("spock_git_changes") && text.Contains("não commits"));
        Assert.All(package.Items, item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Source));
            Assert.Contains(item.Text, package.Text);
        });
        var structured = ContextBootstrapTool.Structured(package);
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_context_bootstrap.output.schema.json"), structured), structured.ToJsonString());
        Assert.NotEqual(Compose(ContextIntents.Development).ContextVersion, package.ContextVersion);
    }

    [Fact]
    public async Task Investigacao_com_foco_traz_a_evidencia_ampla()
    {
        _h.Project.Write(OrderFile, OrderCode);
        var hits = Enumerable.Range(1, 9).Select(i =>
        {
            var path = $"src/Orders/Part{i}.cs";
            _h.Project.Write(path, $"class Part{i} {{}}\n");
            return IndexedHit(path, $"class Part{i} {{}}\n", 1, $"Part{i}");
        }).ToArray();
        var index = new FakeIndex(hits);

        var package = await Focused(ContextIntents.Investigation, "src/Orders", index);

        Assert.Equal(ContextEngine.InvestigationEvidence, index.Request!["limit"]!.GetValue<int>());
        Assert.Equal(ContextEngine.InvestigationEvidence, Evidence(package).Count);
        Assert.DoesNotContain(package.Limitations, text => text.Contains("Informe 'focus'"));
        Assert.Equal(ContextFocusKinds.Folder, package.Focus!.Kind);
        Assert.NotEqual((await Focused(ContextIntents.Development, "src/Orders", new FakeIndex())).ContextVersion, package.ContextVersion);
    }

    [Fact]
    public async Task Investigacao_respeita_a_politica_do_vinculo_e_nao_mostra_fonte_fechada()
    {
        var open = await LinkGitHubAsync(IdeLevel.Summary);
        BlockedReview(open);
        var closed = await LinkJiraAsync(IdeLevel.None);
        Sync(closed);

        var package = Compose(ContextIntents.Investigation);

        // Abaixo de items o texto do critério não sai; uma fonte fechada não aparece nem pelo nome.
        Assert.DoesNotContain(Criterion, package.Text);
        Assert.DoesNotContain(Injection, package.Text);
        Assert.Contains("texto não liberado pela política do vínculo", Assert.Single(In(package, "pending"), item => item.Ref == "req-2").Text);
        Assert.DoesNotContain(In(package, "sources"), item => item.Ref == closed.Id);
        Assert.Contains(package.Limitations, text => text.Contains("com o contexto fechado para a IDE"));
    }

    [Fact]
    public void Investigacao_sem_nada_registrado_diz_o_que_falta()
    {
        var package = Compose(ContextIntents.Investigation);

        Assert.Contains(package.Limitations, text => text.StartsWith("Ainda não há revisão da Qualidade", StringComparison.Ordinal));
        Assert.Contains(package.Limitations, text => text == "Nenhuma revisão do Harness nem execução registrada neste projeto.");
        Assert.Contains(package.Limitations, text => text == "Nenhuma decisão registrada neste projeto.");
        Assert.Contains(package.Limitations, text => text.Contains("Nenhuma integração vinculada"));
        Assert.Equal(["identity", "warnings"], package.Items.Select(item => item.Section).Distinct());
    }

    // ---------- CLI ----------

    private async Task<(int Code, string Out, string Err)> Cli(IKnowledgeSearchRuntime? search, params string[] args)
    {
        var (stdout, stderr) = (new StringWriter(), new StringWriter());
        var runner = new CliRunner(new ConfigureProjectService(_h.Workspace, new TestFilesFactory(), new SystemProcessRunner(), new FileRunStore(_h.DataDir), _h.Clock, new RunTracker()),
            _h.Workspace, new StringReader(""), stdout, stderr, false, () => FocusEngine(search));
        return (await runner.RunAsync(args, CancellationToken.None), stdout.ToString(), stderr.ToString());
    }

    [Fact]
    public async Task A_cli_aceita_foco_e_a_investigacao_e_recusa_foco_invalido()
    {
        _h.Project.Write(OrderFile, OrderCode);
        var index = new FakeIndex(IndexedHit(OrderFile, OrderCode, 1, "OrderService"));

        var focused = await Cli(index, "context", _h.Project.Root, "--intent", "development", "--focus", OrderFile);
        var json = await Cli(index, "context", _h.Project.Root, "--intent", "investigation", "--focus", OrderFile, "--json");
        var invalid = await Cli(index, "context", _h.Project.Root, "--intent", "development", "--focus", "../fora");
        var wrongIntent = await Cli(index, "context", _h.Project.Root, "--intent", "management", "--focus", OrderFile);
        var missing = await Cli(index, "context", _h.Project.Root, "--intent", "development", "--focus");

        Assert.Equal(CliRunner.ExitOk, focused.Code);
        Assert.Contains("## Evidência do índice para o foco", focused.Out);
        Assert.Contains("de 6000 tokens", focused.Err);
        Assert.Equal(CliRunner.ExitOk, json.Code);
        var package = JsonNode.Parse(json.Out)!;
        Assert.Equal(("investigation", 8000), (package["intent"]!.GetValue<string>(), package["budgetTokens"]!.GetValue<int>()));
        Assert.Equal(OrderFile, package["focus"]!["value"]!.GetValue<string>());
        Assert.Equal(CliRunner.ExitFailed, invalid.Code);
        Assert.Contains("INVALID_ARGUMENT", invalid.Err);
        Assert.Equal(CliRunner.ExitFailed, wrongIntent.Code);
        Assert.Contains("INVALID_ARGUMENT", wrongIntent.Err);
        Assert.Equal(CliRunner.ExitUsage, missing.Code);
    }

    // O contrato de ponta a ponta: o índice que o Python do aplicativo monta, com a data em que cada arquivo foi indexado.
    [Fact]
    public async Task Foco_com_o_indice_de_verdade_traz_o_trecho_e_a_data_de_indexacao()
    {
        _h.Project.Write(OrderFile, OrderCode);
        var runtime = new LoopbackAiRuntime();
        try
        {
            var sources = new JsonArray(KnowledgeSources.Select(new TestFilesFactory().Open(_h.Project.Root), new Dictionary<string, string>())
                .Select(source => (JsonNode)new JsonObject { ["path"] = source.Path, ["hash"] = source.Hash, ["text"] = source.Text }).ToArray());
            await runtime.PreviewContextAsync(new JsonObject
            {
                ["schema"] = "ai.context.preview.v1", ["projectId"] = _h.ProjectId, ["goal"] = "pedido",
                ["context"] = new JsonObject { ["stacks"] = new JsonArray(), ["knowledgeRoot"] = _h.DataDir, ["sources"] = sources }
            }, CancellationToken.None);

            var package = await Focused(ContextIntents.Development, OrderFile, runtime);

            var evidence = Evidence(package).First();
            Assert.StartsWith($"{OrderFile}:", evidence.Text);
            Assert.Contains(", no foco:", evidence.Text);
            Assert.Contains("public class OrderService", evidence.Text);
            Assert.NotNull(evidence.ObservedAt);
            Assert.InRange(evidence.ObservedAt!.Value, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(1));
            Assert.Equal(ContextFreshness.Fresh, evidence.Freshness);
        }
        finally
        {
            await runtime.ShutdownAsync();
        }
    }
}
