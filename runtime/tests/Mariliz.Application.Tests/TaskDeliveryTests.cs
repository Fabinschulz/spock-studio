using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// O pull request que o agente abriu para a tarefa: achado pelo que a sincronização já guardou, pela branch combinada ou pela chave da tarefa.
public class TaskDeliveryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private const string HeadSha = "abc1234";
    private const string HeadCommit = HeadSha + "0123456789abcdef0123456789abcdef0";

    private static PullRequestDetail Detail(string head, bool draft = false, IReadOnlyList<PullRequestCheck>? checks = null,
        IReadOnlyList<PullRequestReview>? reviews = null, string sha = HeadSha) =>
        new(head, "master", sha, "clean", draft, 10, 2, 3, 0, [], reviews ?? [], [], checks, checks?.Count ?? 0, null);

    private static WorkItem Pull(string number, string title, string? head, int updatedDaysAgo = 0, string status = "open", bool draft = false,
        IReadOnlyList<PullRequestCheck>? checks = null, IReadOnlyList<PullRequestReview>? reviews = null, string sha = HeadSha)
    {
        var closed = status is "merged" or "closed";
        return new WorkItem(DataKinds.PullRequests, number, title, "PullRequest", status, closed ? StatusCategories.Done : StatusCategories.InProgress, ["ana"], [],
            Now.AddDays(-10), Now.AddDays(-updatedDaysAgo), closed ? Now.AddDays(-updatedDaysAgo) : null, null, null, "https://example.test/pull/" + number, [],
            PullRequest: head is null ? null : Detail(head, draft, checks, reviews, sha));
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

    // Com `reviews`, a Gestão lê as revisões da Qualidade como a do aplicativo faz; sem ele, usa a do harness, que não as lê.
    private static JsonObject Request(IntegrationHarness h, string? key, string? branch, IReviewReader? reviews = null)
    {
        var parameters = new JsonObject { ["projectId"] = h.ProjectId };
        if (key is not null) parameters["key"] = key;
        if (branch is not null) parameters["branch"] = branch;
        if (reviews is null) return h.Request("management.taskdelivery", parameters);

        var session = new EngineSession("test", integrations: h.Hub, management: new ManagementService(h.Workspace, h.Hub, h.Clock, reviews: reviews));
        return session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = "management.taskdelivery", ["params"] = parameters }.ToJsonString()).Response;
    }

    private static int _reviewSequence;

    // `branch` é a branch em checkout quando a revisão foi feita, não a revisada: nunca serve para casar.
    private static ReviewRecord SaveReview(IntegrationHarness h, FileReviewStore store, string? id, string mode, string? commit, string verdict = ReviewVerdicts.Approved,
        int minutesAgo = 10, string branch = "main")
    {
        var reviewId = id ?? "rev-" + Interlocked.Increment(ref _reviewSequence).ToString("x12");
        var created = Now.AddMinutes(-minutesAgo);
        var record = new ReviewRecord(ReviewContract.Version, reviewId, h.ProjectId, mode, branch, "main", branch, commit, created, created.AddSeconds(20), verdict,
            "Resumo do motor.", new ReviewCounts(3, 2, 0, 0, 0, 0, new Dictionary<string, int>()), [], [], [], [], [], [], []);
        store.Save(record);
        return record;
    }

    private static JsonNode? ReviewOf(JsonObject response, int index = 0) => response["result"]!["pullRequests"]![index]!["review"];

    private const string Branch = "spock/app-1-entrega";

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
    public async Task Revisao_de_branch_da_ponta_do_pull_request_vem_casada()
    {
        using var h = await Seed([Pull("20", "APP-1 entrega", Branch)]);
        var store = new FileReviewStore(h.DataDir);
        var saved = SaveReview(h, store, null, ReviewModes.Branch, HeadCommit, ReviewVerdicts.ApprovedWithWarnings);

        var pr = Request(h, "APP-1", Branch, store)["result"]!["pullRequests"]![0]!;

        Assert.Equal(HeadSha, pr["headSha"]!.GetValue<string>());
        var review = pr["review"]!;
        Assert.Equal((saved.Id, "approved_with_warnings", HeadCommit, true), (review["reviewId"]!.GetValue<string>(), review["verdict"]!.GetValue<string>(),
            review["headCommit"]!.GetValue<string>(), review["matchesHead"]!.GetValue<bool>()));
        Assert.Equal(saved.CreatedAt, review["createdAt"]!.GetValue<DateTimeOffset>());
        Assert.Null(review["deliveryDecision"]);
    }

    [Fact]
    public async Task Revisao_de_outro_commit_nao_casa_nem_aparece_mesmo_com_a_mesma_branch_gravada()
    {
        using var h = await Seed([Pull("20", "APP-1 entrega", Branch)]);
        var store = new FileReviewStore(h.DataDir);
        // A branch gravada na revisão é igual à do pull request, mas o commit é outro: a revisão não prova esta ponta.
        SaveReview(h, store, null, ReviewModes.Branch, "ffffff0" + new string('0', 33), branch: Branch);

        var pr = Request(h, "APP-1", Branch, store)["result"]!["pullRequests"]![0]!;

        Assert.Null(pr["review"]);
        Assert.Equal(HeadSha, pr["headSha"]!.GetValue<string>());
    }

    [Fact]
    public async Task O_nome_da_branch_gravado_na_revisao_nao_importa_so_o_commit()
    {
        using var h = await Seed([Pull("20", "APP-1 entrega", Branch)]);
        var store = new FileReviewStore(h.DataDir);
        var saved = SaveReview(h, store, null, ReviewModes.Branch, HeadCommit, branch: "outra-branch-em-checkout");

        Assert.Equal(saved.Id, ReviewOf(Request(h, "APP-1", Branch, store))!["reviewId"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(ReviewModes.WorkingTree)]
    [InlineData(ReviewModes.Commit)]
    public async Task Revisao_da_pasta_de_trabalho_ou_de_um_commit_avulso_nao_prova_a_ponta_do_pull_request(string mode)
    {
        using var h = await Seed([Pull("20", "APP-1 entrega", Branch)]);
        var store = new FileReviewStore(h.DataDir);
        SaveReview(h, store, null, mode, HeadCommit);

        Assert.Null(ReviewOf(Request(h, "APP-1", Branch, store)));
    }

    [Fact]
    public async Task Com_duas_revisoes_da_mesma_ponta_vale_a_mais_recente_e_o_id_desempata()
    {
        using var h = await Seed([Pull("20", "APP-1 entrega", Branch)]);
        var store = new FileReviewStore(h.DataDir);
        SaveReview(h, store, "rev-0000000000a1", ReviewModes.Branch, HeadCommit, ReviewVerdicts.Approved, minutesAgo: 60);
        SaveReview(h, store, "rev-0000000000a2", ReviewModes.Branch, HeadCommit, ReviewVerdicts.Rejected, minutesAgo: 5);
        // Mesma hora da mais recente: o id maior vence, como na regra de entrega com pendência.
        SaveReview(h, store, "rev-0000000000a3", ReviewModes.Branch, HeadCommit, ReviewVerdicts.Inconclusive, minutesAgo: 5);

        var review = ReviewOf(Request(h, "APP-1", Branch, store))!;

        Assert.Equal(("rev-0000000000a3", "inconclusive"), (review["reviewId"]!.GetValue<string>(), review["verdict"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Revisao_mais_nova_de_outro_commit_nao_apaga_a_que_casa_com_a_ponta()
    {
        using var h = await Seed([Pull("20", "APP-1 entrega", Branch)]);
        var store = new FileReviewStore(h.DataDir);
        SaveReview(h, store, "rev-0000000000b1", ReviewModes.Branch, HeadCommit, minutesAgo: 60);
        SaveReview(h, store, "rev-0000000000b2", ReviewModes.Branch, "eeeeeee" + new string('1', 33), minutesAgo: 1);

        Assert.Equal("rev-0000000000b1", ReviewOf(Request(h, "APP-1", Branch, store))!["reviewId"]!.GetValue<string>());
    }

    [Fact]
    public async Task Sem_revisoes_ou_sem_leitor_de_revisoes_o_pull_request_vem_sem_revisao()
    {
        using var h = await Seed([Pull("20", "APP-1 entrega", Branch)]);

        Assert.Null(ReviewOf(Request(h, "APP-1", Branch, new FileReviewStore(h.DataDir))));
        Assert.Null(ReviewOf(Request(h, "APP-1", Branch)));
    }

    [Theory]
    [InlineData("abc12")]
    [InlineData("")]
    public async Task Sha_curto_ou_vazio_nao_casa_com_nenhuma_revisao(string sha)
    {
        using var h = await Seed([Pull("20", "APP-1 entrega", Branch, sha: sha)]);
        var store = new FileReviewStore(h.DataDir);
        SaveReview(h, store, null, ReviewModes.Branch, HeadCommit);

        Assert.Null(ReviewOf(Request(h, "APP-1", Branch, store)));
    }

    [Fact]
    public async Task Pull_request_sem_detalhe_lido_nao_tem_sha_nem_revisao()
    {
        using var h = await Seed([Pull("20", "APP-1 sem detalhe", head: null)]);
        var store = new FileReviewStore(h.DataDir);
        SaveReview(h, store, null, ReviewModes.Branch, HeadCommit);

        var pr = Request(h, "APP-1", null, store)["result"]!["pullRequests"]![0]!;

        Assert.Null(pr["headSha"]);
        Assert.Null(pr["review"]);
    }

    [Theory]
    [InlineData(DeliveryDecisions.Approved)]
    [InlineData(DeliveryDecisions.Rejected)]
    public async Task Traz_a_decisao_da_pessoa_sobre_a_entrega_da_revisao_casada(string decision)
    {
        using var h = await Seed([Pull("20", "APP-1 entrega", Branch)]);
        var store = new FileReviewStore(h.DataDir);
        var saved = SaveReview(h, store, null, ReviewModes.Branch, HeadCommit);
        // A decisão de outra revisão não conta.
        store.SaveDecisions(h.ProjectId, new DecisionLog([], [new DeliveryDecision("rev-0000000000ff", "rejected", "Outra revisão.", Now), new DeliveryDecision(saved.Id, decision, "Decisão da pessoa.", Now)]));

        Assert.Equal(decision, ReviewOf(Request(h, "APP-1", Branch, store))!["deliveryDecision"]!.GetValue<string>());
    }

    [Fact]
    public async Task Falha_ao_ler_as_revisoes_nao_derruba_a_entrega()
    {
        using var h = await Seed([Pull("20", "APP-1 entrega", Branch)]);

        var response = Request(h, "APP-1", Branch, new BrokenReviews());

        Assert.Null(response["error"]);
        Assert.Equal("20", Numbers(response).Single());
        Assert.Null(ReviewOf(response));
    }

    private sealed class BrokenReviews : IReviewReader
    {
        public IReadOnlyList<ReviewRecord> List(string projectId) => throw new IOException("disco indisponível");

        public DecisionLog LoadDecisions(string projectId) => throw new IOException("disco indisponível");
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
        var store = new FileReviewStore(h.DataDir);
        SaveReview(h, store, "rev-00000000000a", ReviewModes.Branch, HeadCommit, ReviewVerdicts.ApprovedWithWarnings, minutesAgo: 30);

        var text = Request(h, "APP-123", "spock/app-123-corrigir-timeout", store)["result"]!.ToJsonString(new System.Text.Json.JsonSerializerOptions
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
