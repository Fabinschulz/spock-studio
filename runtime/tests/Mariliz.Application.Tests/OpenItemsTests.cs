using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// As tarefas abertas que o Início oferece para a pessoa escolher em qual trabalhar: só o que já foi sincronizado, só issues, só o que não terminou.
public class OpenItemsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);

    private static WorkItem Item(string id, string kind, string category, int updatedDaysAgo, string? priority = null) =>
        new(kind, id, "Tarefa " + id, "Issue", category == StatusCategories.Done ? "closed" : "open", category, ["ana"], [], Now.AddDays(-30), Now.AddDays(-updatedDaysAgo),
            category == StatusCategories.Done ? Now.AddDays(-updatedDaysAgo) : null, null, null, "https://example.test/" + id, [], Priority: priority);

    private static async Task<IntegrationHarness> Seed(IEnumerable<WorkItem> items, SyncStatus status = SyncStatus.Succeeded)
    {
        var h = new IntegrationHarness();
        h.Clock.UtcNow = Now;
        var integration = await h.LinkGitHubAsync();
        Write(h, integration, items, status);
        return h;
    }

    private static void Write(IntegrationHarness h, ProjectIntegration integration, IEnumerable<WorkItem> items, SyncStatus status = SyncStatus.Succeeded)
    {
        var data = new SyncedData();
        foreach (var item in items) data.Upsert(item, Now);
        data.Record(new SyncExecution("sync-0000000000aa", Now, Now, status, false, 1, data.Items.Count, data.Items.Count, 0, 0, null));
        new FileSyncedDataStore(h.DataDir).Write(h.ProjectId, integration.Id, data);
    }

    private static JsonObject Request(IntegrationHarness h) => h.Request("management.workitems", new JsonObject { ["projectId"] = h.ProjectId });

    [Fact]
    public async Task Traz_so_as_issues_abertas_da_mais_recente_para_a_mais_antiga_e_deixa_pull_request_e_concluidas_de_fora()
    {
        using var h = await Seed(
        [
            Item("1", DataKinds.Issues, StatusCategories.Todo, 5),
            Item("2", DataKinds.Issues, StatusCategories.InProgress, 1),
            Item("3", DataKinds.Issues, StatusCategories.Done, 0),
            Item("4", DataKinds.PullRequests, StatusCategories.Todo, 0)
        ]);

        var result = Request(h)["result"]!;

        Assert.Equal(["2", "1"], result["items"]!.AsArray().Select(item => item!["key"]!.GetValue<string>()));
        Assert.Equal(2, result["total"]!.GetValue<int>());
        Assert.True(result["complete"]!.GetValue<bool>());
        Assert.Empty(result["limitations"]!.AsArray());
    }

    [Fact]
    public async Task Limita_a_lista_e_diz_quantas_existem()
    {
        using var h = await Seed(Enumerable.Range(1, ProjectOpenItems.MaxItems + 5).Select(n => Item("t" + n, DataKinds.Issues, StatusCategories.Todo, n)));

        var result = Request(h)["result"]!;

        Assert.Equal(ProjectOpenItems.MaxItems, result["items"]!.AsArray().Count);
        Assert.Equal(ProjectOpenItems.MaxItems + 5, result["total"]!.GetValue<int>());
        Assert.Contains("mais recentes", result["limitations"]!.AsArray().Single()!.GetValue<string>());
    }

    [Fact]
    public async Task Sincronizacao_que_nao_terminou_avisa_que_a_lista_pode_estar_atrasada()
    {
        using var h = await Seed([Item("1", DataKinds.Issues, StatusCategories.Todo, 1)], SyncStatus.Failed);

        var result = Request(h)["result"]!;

        Assert.False(result["complete"]!.GetValue<bool>());
        Assert.Contains("desatualizada", result["limitations"]!.AsArray().Single()!.GetValue<string>());
    }

    private static WorkItem Ticket(string id) =>
        Item(id, DataKinds.Issues, StatusCategories.Todo, 2, priority: "Alta") with
        {
            Description = "Corrige o total da nota.\nMexe em src/Billing/Invoice.cs.",
            Parent = "APP-1",
            Labels = ["billing"],
            BlockedBy = ["APP-3"],
            Detail = new WorkItemDetail(
                Subtasks: [new WorkItemSubtask("APP-20", "Testar", "To Do", StatusCategories.Todo)],
                Components: ["faturamento"],
                Links: [new WorkItemLink("Blocks", WorkItemDirections.Inward, "is blocked by", "APP-3", "Migrar tabela", "In Progress")],
                AcceptanceCriteriaField: new WorkItemCustomField("customfield_10100", "- a nota sai com o total certo"))
        };

    [Fact]
    public async Task Traz_o_ticket_que_o_planejamento_precisa_sem_chamar_o_provedor()
    {
        using var h = await Seed([Ticket("APP-2"), Item("APP-5", DataKinds.Issues, StatusCategories.Todo, 3)]);

        var items = Request(h)["result"]!["items"]!.AsArray();
        var ticket = items.Single(item => item!["key"]!.GetValue<string>() == "APP-2")!;
        var plain = items.Single(item => item!["key"]!.GetValue<string>() == "APP-5")!;

        Assert.Contains("src/Billing/Invoice.cs", ticket["description"]!.GetValue<string>());
        Assert.Equal("- a nota sai com o total certo", ticket["criteria"]!.GetValue<string>());
        Assert.Equal("APP-1", ticket["parentKey"]!.GetValue<string>());
        Assert.Equal(["billing"], ticket["labels"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal(["faturamento"], ticket["components"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal(["APP-20"], ticket["subtasks"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal(["APP-3"], ticket["blockedBy"]!.AsArray().Select(node => node!.GetValue<string>()));
        var link = ticket["links"]!.AsArray().Single()!;
        Assert.Equal("Blocks", link["type"]!.GetValue<string>());
        Assert.Equal("inward", link["direction"]!.GetValue<string>());
        Assert.Equal("APP-3", link["key"]!.GetValue<string>());
        Assert.Equal("In Progress", link["status"]!.GetValue<string>());

        // Item sincronizado antes de o ticket ser lido: nada é inventado, e "bloqueado por" fica como "não lido".
        Assert.Null(plain["description"]);
        Assert.Null(plain["blockedBy"]);
        Assert.Empty(plain["links"]!.AsArray());
    }

    [Fact]
    public async Task Acha_o_pull_request_pela_chave_na_branch_ou_no_titulo_e_nao_confunde_APP_12_com_APP_123()
    {
        var h = new IntegrationHarness();
        h.Clock.UtcNow = Now;
        var integration = await h.LinkGitHubAsync();
        Write(h, integration,
        [
            Item("APP-12", DataKinds.Issues, StatusCategories.Todo, 1),
            Item("APP-7", DataKinds.Issues, StatusCategories.Todo, 2),
            Item("APP-9", DataKinds.Issues, StatusCategories.Todo, 3),
            Item("101", DataKinds.PullRequests, StatusCategories.Todo, 1) with { Title = "APP-123: outra coisa" },
            Item("102", DataKinds.PullRequests, StatusCategories.Done, 1) with { Title = "Ajusta o total", Status = "merged" },
            Item("103", DataKinds.PullRequests, StatusCategories.Todo, 2) with
            {
                Title = "Ajusta o total",
                PullRequest = new PullRequestDetail("spock/feat/APP-7-total", "main", "abc", null, true, 1, 1, 1, 0, [], [], [], null, 0, null)
            }
        ]);
        using var _ = h;

        var items = Request(h)["result"]!["items"]!.AsArray();
        JsonNode Of(string key) => items.Single(item => item!["key"]!.GetValue<string>() == key)!;

        Assert.Null(Of("APP-12")["pullRequest"]);
        Assert.Null(Of("APP-9")["pullRequest"]);
        var found = Of("APP-7")["pullRequest"]!;
        Assert.Equal("103", found["number"]!.GetValue<string>());
        Assert.Equal("draft", found["state"]!.GetValue<string>());
    }

    [Fact]
    public async Task Limit_pede_mais_tarefas_ate_o_teto_e_o_aviso_acompanha()
    {
        using var h = await Seed(Enumerable.Range(1, 50).Select(n => Item("t" + n, DataKinds.Issues, StatusCategories.Todo, n)));

        var asked = h.Request("management.workitems", new JsonObject { ["projectId"] = h.ProjectId, ["limit"] = 45 })["result"]!;
        var beyond = h.Request("management.workitems", new JsonObject { ["projectId"] = h.ProjectId, ["limit"] = 5000 })["result"]!;

        Assert.Equal(45, asked["items"]!.AsArray().Count);
        Assert.Contains("45 mais recentes de 50", asked["limitations"]!.AsArray().Single()!.GetValue<string>());
        Assert.Equal(50, beyond["items"]!.AsArray().Count);
        Assert.Empty(beyond["limitations"]!.AsArray());
    }

    [Fact]
    public async Task Diz_quem_e_a_pessoa_conectada_para_filtrar_so_as_minhas()
    {
        using var h = await Seed([Item("1", DataKinds.Issues, StatusCategories.Todo, 1)]);

        var viewers = Request(h)["result"]!["viewers"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();

        Assert.Equal([h.Hub.Connections.List().Single().Account], viewers);
        Assert.NotEmpty(viewers[0]);
    }

    // O filtro vale antes do teto: as suas mais antigas não somem atrás das tarefas recentes dos outros.
    [Fact]
    public async Task So_as_minhas_filtra_pela_conta_conectada_antes_do_limite()
    {
        var h = new IntegrationHarness();
        h.Clock.UtcNow = Now;
        var integration = await h.LinkGitHubAsync();
        var account = h.Hub.Connections.List().Single().Account;
        Write(h, integration,
        [
            .. Enumerable.Range(1, ProjectOpenItems.MaxItems).Select(n => Item("o" + n, DataKinds.Issues, StatusCategories.Todo, n) with { Assignees = ["outra"] }),
            Item("m1", DataKinds.Issues, StatusCategories.Todo, 90) with { Assignees = [account] },
            Item("m2", DataKinds.Issues, StatusCategories.InProgress, 95) with { Assignees = ["outra", account] }
        ]);
        using var _ = h;

        var mine = h.Request("management.workitems", new JsonObject { ["projectId"] = h.ProjectId, ["assignee"] = new JsonArray("me") })["result"]!;
        var all = Request(h)["result"]!;

        Assert.Equal(["m1", "m2"], mine["items"]!.AsArray().Select(item => item!["key"]!.GetValue<string>()));
        Assert.Equal(2, mine["total"]!.GetValue<int>());
        Assert.True(mine["mine"]!.GetValue<bool>());
        Assert.Empty(mine["limitations"]!.AsArray());
        Assert.False(all["mine"]!.GetValue<bool>());
        Assert.Equal(ProjectOpenItems.MaxItems + 2, all["total"]!.GetValue<int>());
    }

    [Fact]
    public async Task Valor_de_filtro_desconhecido_nao_filtra()
    {
        using var h = await Seed([Item("1", DataKinds.Issues, StatusCategories.Todo, 1) with { Assignees = ["outra"] }]);

        var result = h.Request("management.workitems", new JsonObject { ["projectId"] = h.ProjectId, ["assignee"] = new JsonArray("todos") })["result"]!;

        Assert.False(result["mine"]!.GetValue<bool>());
        Assert.Single(result["items"]!.AsArray());
    }

    [Fact]
    public async Task Fixture_de_contrato_das_tarefas_abertas()
    {
        using var h = await Seed(
        [
            Ticket("APP-2") with { Status = "In Progress", StatusCategory = StatusCategories.InProgress, UpdatedAt = Now.AddDays(-1) },
            Item("APP-1", DataKinds.Issues, StatusCategories.Todo, 4),
            Item("APP-9", DataKinds.Issues, StatusCategories.Done, 2)
        ]);

        var text = Request(h)["result"]!.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).Replace(h.ProjectId, "p-000000000001").ReplaceLineEndings("\n");

        var path = ContractFiles.Path_("fixtures", "management", "workitems.json");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text + "\n");
            return;
        }

        Assert.True(text == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "workitems: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }
}
