using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// D1 (GitHub), parte da sincronização: o detalhe dos pull requests abertos (arquivos, revisões, checks) fica guardado junto do item.
// O provedor é um dublê com a forma da API real; nenhuma chamada sai para a rede.
public sealed class PullRequestSyncTests : IDisposable
{
    private readonly IntegrationHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static string Day(int number) => $"2026-11-{number:D2}T10:00:00Z";

    private void AddPull(int number, bool open = true, string? updatedAt = null, string? mergedAt = null)
    {
        _h.GitHub.PageSize = 100;
        _h.GitHub.Issues.Add(FakeGitHub.Issue(number, updatedAt ?? Day(Math.Min(number, 28)), open, pullRequest: true, mergedAt: mergedAt));
    }

    private SyncedData Data(ProjectIntegration integration) => _h.Hub.Projects.Data(integration);

    private PullRequestDetail? DetailOf(ProjectIntegration integration, int number) =>
        Data(integration).Items[$"{DataKinds.PullRequests}:{number}"].Item.PullRequest;

    private int PullCalls(string suffix = "") =>
        _h.Transport.Requests.Count(request => request.Url.AbsolutePath.Contains("/pulls/", StringComparison.Ordinal) && request.Url.AbsolutePath.EndsWith(suffix, StringComparison.Ordinal));

    [Fact]
    public async Task Grava_o_detalhe_so_do_pull_request_aberto_e_nao_das_issues_nem_dos_fechados()
    {
        var integration = await _h.LinkGitHubAsync();
        _h.GitHub.Issues.Add(FakeGitHub.Issue(1, Day(1)));
        AddPull(2);
        AddPull(3, open: false, mergedAt: Day(3));
        var pull = _h.GitHub.Pull(2);
        pull.Files.Add(("src/Frete.cs", "modified", 10, 2));
        pull.Files.Add(("README.md", "added", 5, 0));
        pull.Reviews.Add(("ana", "APPROVED", Day(5)));
        pull.RequestedReviewers.Add("bruno");
        pull.CheckRuns.Add(("build", "completed", "success"));
        pull.CheckRuns.Add(("testes", "completed", "failure"));
        pull.Statuses.Add(("ci/legado", "pending"));

        var sync = await _h.SyncAsync(integration);

        Assert.Equal(SyncStatus.Succeeded, sync.Status);
        var detail = DetailOf(integration, 2)!;
        Assert.Equal(("feature/frete", "main", "c0ffee0", "clean", false), (detail.HeadBranch, detail.BaseBranch, detail.HeadSha, detail.MergeableState, detail.Draft));
        Assert.Equal((120, 30, 2, 3), (detail.Additions, detail.Deletions, detail.ChangedFiles, detail.ReviewComments));
        Assert.Equal(["src/Frete.cs", "README.md"], detail.Files.Select(file => file.Path));
        Assert.Equal([("ana", "APPROVED")], detail.Reviews.Select(review => (review.Reviewer, review.State)));
        Assert.Equal(["bruno"], detail.RequestedReviewers);
        Assert.Equal(["build", "ci/legado", "testes"], detail.Checks!.Select(check => check.Name));
        Assert.Equal(3, detail.ChecksTotal);
        Assert.Equal("pending", detail.CombinedStatus);
        Assert.Null(Data(integration).Items["issues:1"].Item.PullRequest);
        Assert.Null(DetailOf(integration, 3));
        Assert.Equal(0, PullCalls() - _h.Transport.Requests.Count(request => request.Url.AbsolutePath.Contains("/pulls/2", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Le_o_detalhe_dos_30_pull_requests_abertos_atualizados_mais_recentemente_e_so_deles()
    {
        var integration = await _h.LinkGitHubAsync();
        for (var number = 1; number <= 32; number++) AddPull(number, updatedAt: DateTimeOffset.Parse(Day(1)).AddHours(number).ToString("O"));

        var sync = await _h.SyncAsync(integration);

        Assert.Equal(SyncStatus.Succeeded, sync.Status);
        var withDetail = Data(integration).Items.Values.Where(stored => stored.Item.PullRequest is not null).Select(stored => int.Parse(stored.Item.ExternalId)).Order().ToList();
        Assert.Equal(Enumerable.Range(3, 30), withDetail);
        Assert.Equal(30, SyncService.MaxPullRequestDetails);
        Assert.Equal(30, _h.Transport.Requests.Count(request => request.Url.AbsolutePath.EndsWith("/status", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_falha_de_um_pull_request_nao_derruba_os_outros_e_a_sincronizacao_termina_parcial_com_o_motivo()
    {
        var integration = await _h.LinkGitHubAsync();
        AddPull(4);
        AddPull(5);
        AddPull(6);
        _h.GitHub.Pull(5).Fail = kind => kind == "files" ? new ConnectorResponse(404, FakeConnectorTransport.Headers(), "{}") : null;

        var sync = await _h.SyncAsync(integration);

        Assert.Equal(SyncStatus.Partial, sync.Status);
        Assert.Equal(SyncService.PullRequestDetailErrorCode, sync.Error!.Code);
        Assert.Contains("1 de 3", sync.Error.Message);
        Assert.NotNull(DetailOf(integration, 4));
        Assert.Null(DetailOf(integration, 5));
        Assert.NotNull(DetailOf(integration, 6));
        // Os itens em si chegaram: só o detalhe de um deles falta.
        Assert.Equal(3, Data(integration).Items.Count);
        Assert.Equal(SyncStatus.Partial, Data(integration).History[0].Status);
    }

    [Fact]
    public async Task Limite_de_chamadas_do_provedor_para_a_leitura_dos_detalhes_sem_perder_o_que_ja_veio()
    {
        var integration = await _h.LinkGitHubAsync();
        AddPull(4);
        AddPull(5);
        AddPull(6);
        // Do mais recente (6) para o mais antigo: o 5 estoura o limite e o 4 nem é tentado.
        _h.GitHub.Pull(5).Fail = _ => new ConnectorResponse(429, FakeConnectorTransport.Headers(("retry-after", "1")), "{}");

        var sync = await _h.SyncAsync(integration);

        Assert.Equal(SyncStatus.Partial, sync.Status);
        Assert.Contains("2 de 3", sync.Error!.Message);
        Assert.NotNull(DetailOf(integration, 6));
        Assert.Null(DetailOf(integration, 5));
        Assert.Null(DetailOf(integration, 4));
        Assert.DoesNotContain(_h.Transport.Requests, request => request.Url.AbsolutePath.Contains("/pulls/4", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pull_request_fechado_ou_mesclado_guarda_o_ultimo_detalhe_e_nao_e_buscado_de_novo()
    {
        var integration = await _h.LinkGitHubAsync();
        AddPull(7, updatedAt: Day(7));
        _h.GitHub.Pull(7).Files.Add(("src/A.cs", "modified", 1, 1));
        await _h.SyncAsync(integration);
        var before = DetailOf(integration, 7)!;
        _h.Transport.Requests.Clear();

        _h.GitHub.Issues.Clear();
        AddPull(7, open: false, updatedAt: Day(9), mergedAt: Day(9));
        var sync = await _h.SyncAsync(integration);

        var stored = Data(integration).Items["pullRequests:7"].Item;
        Assert.Equal(SyncStatus.Succeeded, sync.Status);
        Assert.Equal("merged", stored.Status);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(before, IntegrationJson.Options), System.Text.Json.JsonSerializer.Serialize(stored.PullRequest, IntegrationJson.Options));
        Assert.Equal(0, PullCalls());
    }

    [Fact]
    public async Task O_hash_muda_com_check_ou_revisao_novos_e_nao_muda_sem_mudanca()
    {
        var integration = await _h.LinkGitHubAsync();
        AddPull(8);
        var pull = _h.GitHub.Pull(8);
        pull.CheckRuns.Add(("build", "completed", "success"));
        await _h.SyncAsync(integration);
        var first = Data(integration).Items["pullRequests:8"];

        await _h.SyncAsync(integration);
        var same = Data(integration).Items["pullRequests:8"];
        Assert.Equal(first.Hash, same.Hash);
        Assert.Equal(first.FirstSyncedAt, same.FirstSyncedAt);

        pull.CheckRuns.Add(("testes", "in_progress", null));
        await _h.SyncAsync(integration);
        var withCheck = Data(integration).Items["pullRequests:8"];
        Assert.NotEqual(same.Hash, withCheck.Hash);

        pull.Reviews.Add(("ana", "CHANGES_REQUESTED", Day(6)));
        await _h.SyncAsync(integration);
        var withReview = Data(integration).Items["pullRequests:8"];
        Assert.NotEqual(withCheck.Hash, withReview.Hash);
        Assert.Equal(first.FirstSyncedAt, withReview.FirstSyncedAt);
    }

    [Fact]
    public async Task Reler_a_lista_de_issues_nao_apaga_o_detalhe_ja_lido()
    {
        var integration = await _h.LinkGitHubAsync();
        AddPull(9);
        _h.GitHub.Pull(9).Files.Add(("src/B.cs", "added", 3, 0));
        await _h.SyncAsync(integration);

        var item = Data(integration).Items["pullRequests:9"].Item;
        var data = Data(integration);
        var outcome = data.Upsert(item with { PullRequest = null }, _h.Clock.UtcNow);

        Assert.Equal(UpsertOutcome.Unchanged, outcome);
        Assert.NotNull(data.Items["pullRequests:9"].Item.PullRequest);
    }

    [Fact]
    public async Task Sem_o_tipo_pull_requests_no_vinculo_nada_e_buscado()
    {
        var integration = await _h.LinkGitHubAsync(DataKinds.Issues);
        _h.GitHub.Issues.Add(FakeGitHub.Issue(1, Day(1)));
        AddPull(2);

        var sync = await _h.SyncAsync(integration);

        Assert.Equal(SyncStatus.Succeeded, sync.Status);
        Assert.Equal(["issues:1"], Data(integration).Items.Keys);
        Assert.Equal(0, PullCalls());
        Assert.DoesNotContain(_h.Transport.Requests, request => request.Url.AbsolutePath.Contains("/commits/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Arquivos_e_checks_respeitam_os_tetos_e_o_total_real_continua_dito()
    {
        var integration = await _h.LinkGitHubAsync();
        AddPull(10);
        var pull = _h.GitHub.Pull(10);
        for (var index = 0; index < 130; index++) pull.Files.Add(($"src/f{index:D3}.cs", "modified", 1, 0));
        for (var index = 0; index < 60; index++) pull.CheckRuns.Add(($"job-{index:D2}", "completed", "success"));
        pull.Statuses.Add(("ci/legado", "success"));

        await _h.SyncAsync(integration);

        var detail = DetailOf(integration, 10)!;
        Assert.Equal(PullRequestDetail.MaxFiles, detail.Files.Count);
        Assert.Equal(130, detail.ChangedFiles);
        Assert.Equal(PullRequestDetail.MaxChecks, detail.Checks!.Count);
        Assert.Equal(61, detail.ChecksTotal);
        Assert.Equal("success", detail.CombinedStatus);
        Assert.DoesNotContain("nao deve ser lido", JsonSerializer.Serialize(detail, IntegrationJson.Options));
    }

    [Fact]
    public async Task O_estado_efetivo_da_revisao_e_o_do_github_com_paginas_e_sem_rascunhos()
    {
        var integration = await _h.LinkGitHubAsync();
        AddPull(11);
        var pull = _h.GitHub.Pull(11);
        pull.Reviews.Add(("ana", "APPROVED", Day(1)));
        pull.Reviews.Add(("ana", "COMMENTED", Day(2)));
        pull.Reviews.Add(("bruno", "COMMENTED", Day(2)));
        pull.Reviews.Add(("caio", "CHANGES_REQUESTED", Day(3)));
        pull.Reviews.Add(("caio", "DISMISSED", Day(4)));
        pull.Reviews.Add(("dani", "PENDING", Day(4)));
        for (var index = 0; index < 120; index++) pull.Reviews.Add(($"rev-{index:D3}", "APPROVED", Day(5)));

        await _h.SyncAsync(integration);

        var reviews = DetailOf(integration, 11)!.Reviews.ToDictionary(review => review.Reviewer, review => review.State, StringComparer.Ordinal);
        Assert.Equal("APPROVED", reviews["ana"]);
        Assert.Equal("COMMENTED", reviews["bruno"]);
        Assert.Equal("DISMISSED", reviews["caio"]);
        Assert.DoesNotContain("dani", reviews.Keys);
        Assert.Equal(123, reviews.Count);
    }

    [Fact]
    public async Task Credencial_sem_acesso_aos_checks_deixa_os_checks_como_nao_lidos_e_a_sincronizacao_completa()
    {
        var integration = await _h.LinkGitHubAsync();
        AddPull(12);
        _h.GitHub.Pull(12).ChecksForbidden = true;
        _h.GitHub.Pull(12).Files.Add(("src/C.cs", "modified", 1, 1));

        var sync = await _h.SyncAsync(integration);

        Assert.Equal(SyncStatus.Succeeded, sync.Status);
        var detail = DetailOf(integration, 12)!;
        Assert.Null(detail.Checks);
        Assert.Null(detail.CombinedStatus);
        Assert.Single(detail.Files);
    }

    [Fact]
    public async Task Texto_de_terceiros_do_detalhe_entra_numa_linha_e_com_teto()
    {
        var integration = await _h.LinkGitHubAsync();
        AddPull(13);
        var pull = _h.GitHub.Pull(13);
        pull.Branch = "feature/" + new string('x', 400);
        pull.CheckRuns.Add(("linha um\nlinha dois  " + new string('y', 400), "completed", "success"));

        await _h.SyncAsync(integration);

        var detail = DetailOf(integration, 13)!;
        Assert.InRange(detail.HeadBranch.Length, 1, WorkItemText.MaxLineChars + 1);
        var name = detail.Checks![0].Name;
        Assert.DoesNotContain('\n', name);
        Assert.StartsWith("linha um linha dois ", name);
        Assert.InRange(name.Length, 1, WorkItemText.MaxLineChars + 1);
    }

    // O campo é omitido quando nulo: o JSON (e o hash) dos itens sem detalhe é o mesmo de antes de ele existir, e um arquivo antigo lê normalmente.
    [Fact]
    public void Item_antigo_sem_o_campo_le_normalmente_e_item_sem_detalhe_nao_escreve_o_campo()
    {
        var item = new WorkItem(DataKinds.PullRequests, "5", "Antigo", "Pull request", "open", StatusCategories.InProgress, [], [],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, null, null, null, "https://github.com/acme/app/pull/5", []);

        var json = JsonSerializer.Serialize(item, IntegrationJson.Options);
        var back = JsonSerializer.Deserialize<WorkItem>(json, IntegrationJson.Options)!;

        Assert.DoesNotContain("\"pullRequest\":", json);
        Assert.Null(back.PullRequest);
        Assert.Equal("Antigo", back.Title);

        var data = new SyncedData();
        data.Upsert(item, DateTimeOffset.UnixEpoch);
        var file = JsonSerializer.Serialize(data, IntegrationJson.Options);
        Assert.DoesNotContain("\"pullRequest\":", file);
        Assert.Null(JsonSerializer.Deserialize<SyncedData>(file, IntegrationJson.Options)!.Items["pullRequests:5"].Item.PullRequest);
    }

    [Fact]
    public async Task Detalhe_aparece_no_arquivo_e_nunca_a_credencial()
    {
        var integration = await _h.LinkGitHubAsync();
        AddPull(14);
        _h.GitHub.Pull(14).Files.Add(("src/D.cs", "modified", 1, 1));

        await _h.SyncAsync(integration);

        var disk = _h.EverythingOnDisk();
        Assert.Contains("src/D.cs", disk);
        Assert.DoesNotContain(FakeGitHub.Token, disk);
        Assert.DoesNotContain("nao deve ser lido", disk);
    }
}
