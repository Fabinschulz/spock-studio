using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// O pull request que o agente abriu para a tarefa: achado pelo que a sincronização já guardou, pela branch combinada ou pela chave da tarefa.
public class TaskDeliveryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static PullRequestDetail Detail(string head, bool draft = false, IReadOnlyList<PullRequestCheck>? checks = null,
        IReadOnlyList<PullRequestReview>? reviews = null) =>
        new(head, "master", "abc1234", "clean", draft, 10, 2, 3, 0, [], reviews ?? [], [], checks, checks?.Count ?? 0, null);

    private static WorkItem Pull(string number, string title, string? head, int updatedDaysAgo = 0, string status = "open", bool draft = false,
        IReadOnlyList<PullRequestCheck>? checks = null, IReadOnlyList<PullRequestReview>? reviews = null)
    {
        var closed = status is "merged" or "closed";
        return new WorkItem(DataKinds.PullRequests, number, title, "PullRequest", status, closed ? StatusCategories.Done : StatusCategories.InProgress, ["ana"], [],
            Now.AddDays(-10), Now.AddDays(-updatedDaysAgo), closed ? Now.AddDays(-updatedDaysAgo) : null, null, null, "https://example.test/pull/" + number, [],
            PullRequest: head is null ? null : Detail(head, draft, checks, reviews));
    }

    private static async Task<IntegrationHarness> Seed(IEnumerable<WorkItem> items, SyncStatus status = SyncStatus.Succeeded, params string[] kinds)
    {
        var h = new IntegrationHarness();
        h.Clock.UtcNow = Now;
        var integration = await h.LinkGitHubAsync(kinds);
        var data = new SyncedData();
        foreach (var item in items) data.Upsert(item, Now);
        data.Record(new SyncExecution("sync-0000000000aa", Now, Now, status, false, 1, data.Items.Count, data.Items.Count, 0, 0, null));
        new FileSyncedDataStore(h.DataDir).Write(h.ProjectId, integration.Id, data);
        return h;
    }

    private static JsonObject Request(IntegrationHarness h, string? key, string? branch)
    {
        var parameters = new JsonObject { ["projectId"] = h.ProjectId };
        if (key is not null) parameters["key"] = key;
        if (branch is not null) parameters["branch"] = branch;
        return h.Request("management.taskdelivery", parameters);
    }

    private static IEnumerable<string> Numbers(JsonObject response) =>
        response["result"]!["pullRequests"]!.AsArray().Select(pr => pr!["number"]!.GetValue<string>());

    [Fact]
    public async Task Acha_pela_branch_combinada_e_a_branch_vale_mais_que_a_chave_solta()
    {
        using var h = await Seed(
        [
            Pull("10", "APP-123 ajuste antigo", "feature/outra", updatedDaysAgo: 0),
            Pull("11", "Corrigir timeout", "spock/app-123-corrigir-o-timeout", updatedDaysAgo: 3)
        ]);

        var response = Request(h, "APP-123", "spock/app-123-corrigir-o-timeout");

        Assert.Equal(["11", "10"], Numbers(response));
        Assert.Equal("branch", response["result"]!["pullRequests"]![0]!["matchedBy"]!.GetValue<string>());
        Assert.Equal("key", response["result"]!["pullRequests"]![1]!["matchedBy"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_chave_nao_casa_com_outra_chave_que_so_a_contem()
    {
        using var h = await Seed(
        [
            Pull("1", "APP-12 outra tarefa", "feature/x"),
            Pull("2", "XAPP-123 de outro projeto", "feature/y"),
            Pull("3", "app-123: corrigir (em minúsculas)", "feature/z"),
            Pull("4", "APP-1234 tarefa vizinha", "feature/w")
        ]);

        Assert.Equal(["3"], Numbers(Request(h, "APP-123", null)));
    }

    [Fact]
    public async Task Diz_o_estado_e_conta_checks_e_revisoes()
    {
        PullRequestCheck Check(string name, string status, string? conclusion) => new(name, status, conclusion, null);
        using var h = await Seed(
        [
            Pull("5", "APP-5 rascunho", "spock/app-5", draft: true),
            Pull("6", "APP-5 mesclado", "spock/app-5-b", updatedDaysAgo: 2, status: "merged"),
            Pull("7", "APP-5 aberto", "spock/app-5-c", updatedDaysAgo: 1,
                checks: [Check("build", "completed", "success"), Check("test", "completed", "failure"), Check("lint", "in_progress", null), Check("fmt", "completed", "skipped")],
                reviews: [new PullRequestReview("bia", "APPROVED", null), new PullRequestReview("caio", "CHANGES_REQUESTED", null)])
        ]);

        var prs = Request(h, "APP-5", null)["result"]!["pullRequests"]!.AsArray().ToDictionary(pr => pr!["number"]!.GetValue<string>(), pr => pr!);

        Assert.Equal("draft", prs["5"]["state"]!.GetValue<string>());
        Assert.Equal("merged", prs["6"]["state"]!.GetValue<string>());
        Assert.Equal("open", prs["7"]["state"]!.GetValue<string>());
        var checks = prs["7"]["checks"]!;
        Assert.Equal((4, 2, 1, 1), (checks["total"]!.GetValue<int>(), checks["passed"]!.GetValue<int>(), checks["failed"]!.GetValue<int>(), checks["running"]!.GetValue<int>()));
        Assert.Equal((1, 1), (prs["7"]["reviews"]!["approved"]!.GetValue<int>(), prs["7"]["reviews"]!["changesRequested"]!.GetValue<int>()));
        // Detalhe lido sem checks: a credencial não os alcança, o que não é "nenhum check".
        Assert.False(prs["5"]["checks"]!["read"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Pull_request_sem_detalhe_so_e_achado_pela_chave_no_titulo_e_vem_sem_checks()
    {
        using var h = await Seed([Pull("8", "APP-8 sem detalhe lido", head: null)]);

        var response = Request(h, "APP-8", "spock/app-8");
        var pr = response["result"]!["pullRequests"]![0]!;

        Assert.Equal("key", pr["matchedBy"]!.GetValue<string>());
        Assert.Null(pr["headBranch"]);
        Assert.Null(pr["checks"]);
    }

    [Fact]
    public async Task Sem_achar_diz_o_que_a_busca_nao_alcanca()
    {
        using var h = await Seed([Pull("9", "Outra coisa", "feature/x")]);

        var result = Request(h, "APP-77", "spock/app-77")["result"]!;

        Assert.Empty(result["pullRequests"]!.AsArray());
        Assert.True(result["hasPullRequestSource"]!.GetValue<bool>());
        Assert.Contains("abertos atualizados mais recentemente", result["limitations"]!.AsArray().Single()!.GetValue<string>());
    }

    [Fact]
    public async Task Sincronizacao_que_nao_terminou_avisa_que_o_pull_request_pode_nao_ter_chegado()
    {
        using var h = await Seed([Pull("9", "Outra coisa", "feature/x")], SyncStatus.Failed);

        var result = Request(h, "APP-77", null)["result"]!;

        Assert.False(result["complete"]!.GetValue<bool>());
        Assert.Contains(result["limitations"]!.AsArray(), item => item!.GetValue<string>().Contains("ainda não ter chegado"));
    }

    [Fact]
    public async Task Fonte_sem_pull_requests_nao_conta_como_fonte()
    {
        using var h = await Seed([], SyncStatus.Succeeded, DataKinds.Issues);

        var result = Request(h, "APP-1", null)["result"]!;

        Assert.False(result["hasPullRequestSource"]!.GetValue<bool>());
        Assert.Equal("Nenhuma fonte com pull requests está ligada a este projeto.", result["limitations"]!.AsArray().Single()!.GetValue<string>());
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("123", null)]
    [InlineData("APP-1; drop", null)]
    [InlineData(null, "spock/../x")]
    [InlineData(null, "spock/com espaço")]
    public async Task Parametros_fora_do_formato_nao_passam(string? key, string? branch)
    {
        using var h = await Seed([]);

        Assert.Equal("INVALID_PARAMS", Request(h, key, branch)["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Fixture_de_contrato_da_entrega_da_tarefa()
    {
        using var h = await Seed(
        [
            Pull("11", "APP-123 Corrigir timeout", "spock/app-123-corrigir-timeout", updatedDaysAgo: 1,
                checks: [new PullRequestCheck("build", "completed", "success", null), new PullRequestCheck("test", "in_progress", null, null)],
                reviews: [new PullRequestReview("bia", "APPROVED", null)])
        ]);

        var text = Request(h, "APP-123", "spock/app-123-corrigir-timeout")["result"]!.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).Replace(h.ProjectId, "p-000000000001").ReplaceLineEndings("\n");

        var path = ContractFiles.Path_("fixtures", "management", "taskdelivery.json");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text + "\n");
            return;
        }

        Assert.True(text == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "taskdelivery: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }
}
