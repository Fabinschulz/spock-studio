using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// D2: a revisão da Qualidade parte de um item sincronizado. Os critérios saem do texto da descrição, a pessoa os confere, e a revisão
// grava de onde vieram.
public sealed class ItemCriteriaReaderTests
{
    [Fact]
    public void Acha_os_itens_sob_o_titulo_como_o_conversor_do_Jira_os_escreve()
    {
        var criteria = ItemCriteriaReader.Read("Como gerente, quero frete por região.\n\nCritérios de aceite\n- CEP válido calcula o frete\n- Valor sai em reais\n\nNotas\nFalar com a logística");

        Assert.Equal(ItemCriteriaMethods.Section, criteria.Method);
        Assert.Equal(["CEP válido calcula o frete", "Valor sai em reais"], criteria.Items);
        Assert.False(criteria.Truncated);
    }

    [Theory]
    [InlineData("## Critérios de Aceite:\n1. Primeiro critério\n2) Segundo critério")]
    [InlineData("**Acceptance Criteria**\n* Primeiro critério\n* Segundo critério")]
    [InlineData("Definição de pronto\n- [ ] Primeiro critério\n- [x] Segundo critério")]
    [InlineData("AC:\n[ ] Primeiro critério\n[ ] Segundo critério")]
    public void Entende_marcacao_de_markdown_numeracao_e_caixas_de_selecao(string text)
    {
        var criteria = ItemCriteriaReader.Read(text);

        Assert.Equal(["Primeiro critério", "Segundo critério"], criteria.Items);
        Assert.Equal(ItemCriteriaMethods.Section, criteria.Method);
    }

    [Fact]
    public void Linha_em_branco_entre_itens_nao_encerra_a_lista_mas_texto_corrido_encerra()
    {
        var criteria = ItemCriteriaReader.Read("Critérios de aceite\n- Primeiro critério\n\n- Segundo critério\n\nOutra seção com texto solto\n- Fora da lista");

        Assert.Equal(["Primeiro critério", "Segundo critério"], criteria.Items);
    }

    [Fact]
    public void Sem_lista_usa_o_paragrafo_logo_abaixo_do_titulo()
    {
        var criteria = ItemCriteriaReader.Read("Critérios de aceite:\nO frete aparece antes do pagamento\nO valor respeita a região\n\nResto do texto");

        Assert.Equal(["O frete aparece antes do pagamento", "O valor respeita a região"], criteria.Items);
    }

    [Fact]
    public void Sem_titulo_usa_os_cenarios_dado_quando_entao_um_criterio_por_cenario()
    {
        var criteria = ItemCriteriaReader.Read("Cenário: frete\nDado um CEP válido\nQuando o cliente fecha o pedido\nEntão o frete aparece\n\nCenário: CEP inválido\nDado um CEP inexistente\nQuando o cliente fecha o pedido\nEntão vê o aviso");

        Assert.Equal(ItemCriteriaMethods.Gherkin, criteria.Method);
        Assert.Equal(["Dado um CEP válido Quando o cliente fecha o pedido Então o frete aparece", "Dado um CEP inexistente Quando o cliente fecha o pedido Então vê o aviso"], criteria.Items);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Texto qualquer sem critérios nem cenários.\n- um item solto de lista")]
    public void Sem_critérios_reconheciveis_devolve_vazio_em_vez_de_inventar(string? text)
    {
        var criteria = ItemCriteriaReader.Read(text);

        Assert.Empty(criteria.Items);
        Assert.Equal(ItemCriteriaMethods.None, criteria.Method);
    }

    [Fact]
    public void Respeita_o_limite_de_criterios_e_o_tamanho_de_cada_um_e_avisa_que_cortou()
    {
        var many = string.Join('\n', Enumerable.Range(1, ModelReviewer.MaxCriteria + 3).Select(i => $"- Critério número {i}"));
        var capped = ItemCriteriaReader.Read("Critérios de aceite\n" + many);
        Assert.Equal(ModelReviewer.MaxCriteria, capped.Items.Count);
        Assert.True(capped.Truncated);

        var clipped = ItemCriteriaReader.Read("Critérios de aceite\n- " + new string('x', ItemCriteriaReader.MaxCriterionChars + 50));
        Assert.Equal(ItemCriteriaReader.MaxCriterionChars, clipped.Items.Single().Length);
        Assert.True(clipped.Truncated);
    }

    [Fact]
    public void O_que_sai_passa_pela_mesma_separacao_que_a_revisao_usa()
    {
        var criteria = ItemCriteriaReader.Read("Critérios de aceite\n- CEP válido calcula o frete\n- Valor sai em reais");

        Assert.Equal(criteria.Items, ModelReviewer.SplitCriteria(string.Join('\n', criteria.Items)));
    }
}

public sealed class ReviewItemServiceTests : IDisposable
{
    private readonly IntegrationHarness _h = new();
    private readonly TempProject _project;
    private readonly string _projectId;
    private readonly EngineSession _session;
    private ProjectIntegration _integration = null!;

    public ReviewItemServiceTests()
    {
        _project = _h.Project;
        _project.Write("src/Total.cs", "class Total { }\n");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        _projectId = _h.ProjectId;
        var files = new TestFilesFactory();
        var store = new FileReviewStore(_project.DataDir);
        var quality = new CodeReviewService(_h.Workspace, new GitChangeReader(new SystemProcessRunner(), files), store, _h.Clock, files, _h.Audit);
        _session = new EngineSession("test", workspace: _h.Workspace, integrations: _h.Hub, quality: quality,
            qualityDecisions: new ReviewDecisionService(_h.Workspace, store, _h.Clock, _h.Audit));
    }

    public void Dispose() => _h.Dispose();

    private WorkItem Item(string key, string? description, string status = StatusCategories.InProgress, string kind = DataKinds.Issues, string title = "Cobrar frete por região",
        int updatedDaysAgo = 1) =>
        new(kind, key, title, "Story", "In Progress", status, [], [], _h.Clock.UtcNow.AddDays(-5), _h.Clock.UtcNow.AddDays(-updatedDaysAgo), null, null, null,
            $"https://acme.atlassian.net/browse/{key}", [], null, null, description, null);

    private async Task Seed(params WorkItem[] items)
    {
        _integration = await _h.LinkGitHubAsync();
        var data = new SyncedData();
        var at = _h.Clock.UtcNow.AddDays(-1);
        foreach (var item in items) data.Upsert(item, at);
        data.Record(new SyncExecution("sync-0000000000aa", at, at, SyncStatus.Succeeded, false, items.Length, items.Length, 0, 0, 0, null));
        new FileSyncedDataStore(_h.DataDir).Write(_projectId, _integration.Id, data);
    }

    private JsonObject Response(string method, JsonObject parameters) =>
        _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    private JsonObject Result(string method, JsonObject parameters) =>
        Response(method, parameters)["result"]?.AsObject() ?? throw new InvalidOperationException(Response(method, parameters).ToJsonString());

    private const string WithCriteria = "Como gerente, quero frete por região.\n\nCritérios de aceite\n- CEP válido calcula o frete\n- Valor sai em reais";

    [Fact]
    public async Task A_lista_traz_so_issues_com_os_abertos_primeiro_e_filtra_por_id_ou_titulo()
    {
        await Seed(Item("APP-1", WithCriteria), Item("APP-2", null, StatusCategories.Done, updatedDaysAgo: 0), Item("APP-3", "sem critérios aqui", title: "Corrigir cadastro"),
            Item("45", WithCriteria, kind: DataKinds.PullRequests));

        var all = Result(ProtocolMethods.QualityItemList, new JsonObject { ["projectId"] = _projectId })["result"]!;
        var keys = all["items"]!.AsArray().Select(item => item!["key"]!.GetValue<string>()).ToList();

        Assert.Equal(["APP-1", "APP-3", "APP-2"], keys);
        Assert.Equal(3, all["total"]!.GetValue<int>());
        Assert.True(all["items"]![0]!["hasCriteria"]!.GetValue<bool>());
        Assert.False(all["items"]![1]!["hasCriteria"]!.GetValue<bool>());
        Assert.False(all["items"]![2]!["hasDescription"]!.GetValue<bool>());

        var byTitle = Result(ProtocolMethods.QualityItemList, new JsonObject { ["projectId"] = _projectId, ["query"] = "cadastro" })["result"]!;
        Assert.Equal("APP-3", byTitle["items"]!.AsArray().Single()!["key"]!.GetValue<string>());
    }

    [Fact]
    public async Task Os_criterios_do_item_vem_com_o_metodo_a_origem_e_a_data_da_fonte()
    {
        await Seed(Item("APP-1", WithCriteria));

        var result = Result(ProtocolMethods.QualityItemCriteria, new JsonObject { ["projectId"] = _projectId, ["integrationId"] = _integration.Id, ["key"] = "app-1" })["result"]!;

        Assert.Equal(["CEP válido calcula o frete", "Valor sai em reais"], result["criteria"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal("section", result["method"]!.GetValue<string>());
        Assert.Equal(("APP-1", "Cobrar frete por região", "Story"),
            (result["origin"]!["key"]!.GetValue<string>(), result["origin"]!["title"]!.GetValue<string>(), result["origin"]!["type"]!.GetValue<string>()));
        Assert.NotNull(result["origin"]!["syncedAsOf"]);
        Assert.True(result["complete"]!.GetValue<bool>());
        Assert.Null(result["note"]);
    }

    [Fact]
    public async Task Item_sem_descricao_ou_sem_secao_diz_por_que_nao_ha_criterios()
    {
        await Seed(Item("APP-1", null), Item("APP-2", "Só texto corrido, sem seção de critérios."));
        string Note(string key) => Result(ProtocolMethods.QualityItemCriteria,
            new JsonObject { ["projectId"] = _projectId, ["integrationId"] = _integration.Id, ["key"] = key })["result"]!["note"]!.GetValue<string>();

        Assert.Contains("sincronizado antes de ela ser lida", Note("APP-1"));
        Assert.Contains("não traz uma seção", Note("APP-2"));
    }

    [Fact]
    public async Task Item_que_nao_foi_sincronizado_ou_de_outro_projeto_e_recusado()
    {
        await Seed(Item("APP-1", WithCriteria));

        var missing = Response(ProtocolMethods.QualityItemCriteria, new JsonObject { ["projectId"] = _projectId, ["integrationId"] = _integration.Id, ["key"] = "APP-99" });
        Assert.Equal("REVIEW_ITEM_NOT_FOUND", missing["error"]!["code"]!.GetValue<string>());

        var foreign = Response(ProtocolMethods.QualityItemCriteria, new JsonObject { ["projectId"] = _h.OtherProjectId, ["integrationId"] = _integration.Id, ["key"] = "APP-1" });
        Assert.NotNull(foreign["error"]);
    }

    [Fact]
    public async Task A_revisao_grava_a_origem_relida_do_item_e_nao_o_que_a_tela_mandou()
    {
        await Seed(Item("APP-1", WithCriteria));
        _project.Write("src/Total.cs", "class Total { int Frete() => 1; }\n");

        var started = Result(ProtocolMethods.QualityReviewStart, new JsonObject
        {
            ["projectId"] = _projectId,
            ["item"] = new JsonObject { ["integrationId"] = _integration.Id, ["key"] = "APP-1", ["title"] = "Título forjado pela tela" }
        });
        var origin = started["review"]!["origin"]!;

        Assert.Equal(("APP-1", "Cobrar frete por região", _integration.Id), (origin["key"]!.GetValue<string>(), origin["title"]!.GetValue<string>(), origin["integrationId"]!.GetValue<string>()));
        Assert.DoesNotContain("forjado", started.ToJsonString());

        var detail = Result(ProtocolMethods.QualityReviewDetail, new JsonObject { ["projectId"] = _projectId, ["reviewId"] = started["review"]!["id"]!.GetValue<string>() });
        Assert.Equal("APP-1", detail["review"]!["origin"]!["key"]!.GetValue<string>());
    }

    [Fact]
    public async Task Revisao_sem_item_nao_tem_origem_e_item_inexistente_impede_a_revisao()
    {
        await Seed(Item("APP-1", WithCriteria));

        var plain = Result(ProtocolMethods.QualityReviewStart, new JsonObject { ["projectId"] = _projectId });
        Assert.Null(plain["review"]!["origin"]);

        var refused = Response(ProtocolMethods.QualityReviewStart, new JsonObject
        {
            ["projectId"] = _projectId, ["item"] = new JsonObject { ["integrationId"] = _integration.Id, ["key"] = "APP-99" }
        });
        Assert.Equal("REVIEW_ITEM_NOT_FOUND", refused["error"]!["code"]!.GetValue<string>());
    }
}
