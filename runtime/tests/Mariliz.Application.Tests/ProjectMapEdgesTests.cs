using Mariliz.Application.Integrations;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// PB-4: o pull request aponta para os arquivos que muda, só com o que a sincronização já guardou. O caminho não carrega nome de arquivo
// secreto nem pessoa, e o hash troca quando a lista troca (senão o índice não refaz as arestas).
public sealed class ProjectMapEdgesTests : IDisposable
{
    private readonly IntegrationHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static PullRequestDetail Detail(params string[] files) => new(
        "feature/frete", "main", "c0ffee0", "clean", false, 10, 2, files.Length, 0,
        [.. files.Select(path => new PullRequestFile(path, "modified", 1, 0))], [], [], null, 0, null);

    private WorkItem Pull(string number, PullRequestDetail? detail, string title = "Cobrar frete por região") =>
        new(DataKinds.PullRequests, number, title, "Pull request", "open", StatusCategories.InProgress,
            ["autor-do-pr"], [], _h.Clock.UtcNow.AddDays(-5), _h.Clock.UtcNow.AddDays(-1), null,
            null, null, $"https://github.com/acme/app/pull/{number}", [], PullRequest: detail);

    private async Task SeedAsync(params WorkItem[] items)
    {
        var connection = await _h.ConnectGitHubAsync();
        var integration = await _h.Hub.Projects.LinkAsync(_h.ProjectId, connection.Id, FakeGitHub.Repository, [DataKinds.Issues, DataKinds.PullRequests], CancellationToken.None);
        var data = new SyncedData();
        var at = _h.Clock.UtcNow.AddDays(-1);
        foreach (var item in items) data.Upsert(item, at);
        data.Record(new SyncExecution("sync-0000000000aa", at, at, SyncStatus.Succeeded, false, 1, 1, 1, 0, 0, null));
        new FileSyncedDataStore(_h.DataDir).Write(_h.ProjectId, integration.Id, data);
        _h.Hub.Projects.Configure(_h.ProjectId, integration.Id, null, true);
    }

    private IReadOnlyList<ExternalDocument> Documents() => _h.Hub.ExternalKnowledge.Documents(_h.ProjectId);

    [Fact]
    public async Task O_pull_request_com_o_detalhe_sincronizado_aponta_para_os_arquivos_que_muda_e_o_texto_nao_os_traz()
    {
        await SeedAsync(Pull("45", Detail("src/Frete.cs", "docs/leia-me.md")));

        var pull = Assert.Single(Documents());

        Assert.Equal(["docs/leia-me.md", "src/Frete.cs"], pull.Files);
        Assert.DoesNotContain("Frete.cs", pull.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("autor-do-pr", pull.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Arquivo_com_cara_de_segredo_e_caminho_fora_da_pasta_nao_viram_aresta()
    {
        await SeedAsync(Pull("45", Detail("src/Frete.cs", "deploy/id_rsa_loja", ".env", "../fora/chave.txt", "src\\win.cs")));

        var pull = Assert.Single(Documents());
        var link = KnowledgeSources.Link("changes", pull.Files);

        // O que vai ao índice é o que passou pelo Link: nome bloqueado, caminho que sai da pasta e barra invertida ficam de fora.
        Assert.Equal(["src/Frete.cs"], link!["changes"]);
    }

    [Fact]
    public async Task Sem_detalhe_o_pull_request_nao_tem_aresta_e_o_hash_continua_o_do_texto()
    {
        await SeedAsync(Pull("45", null));

        var pull = Assert.Single(Documents());

        Assert.Empty(pull.Files);
        Assert.Equal(Mariliz.Core.Text.Hashing.Sha256(pull.Text), pull.Hash);
    }

    [Fact]
    public async Task O_hash_troca_quando_a_lista_de_arquivos_troca_no_mesmo_dia_e_nao_troca_quando_ela_e_igual()
    {
        await SeedAsync(Pull("45", Detail("src/Frete.cs")));
        var first = Assert.Single(Documents());
        Assert.Equal(first.Hash, Assert.Single(Documents()).Hash);

        using var other = new IntegrationHarness();
        var connection = await other.ConnectGitHubAsync();
        var integration = await other.Hub.Projects.LinkAsync(other.ProjectId, connection.Id, FakeGitHub.Repository, [DataKinds.Issues, DataKinds.PullRequests], CancellationToken.None);
        var data = new SyncedData();
        var at = other.Clock.UtcNow.AddDays(-1);
        var item = new WorkItem(DataKinds.PullRequests, "45", "Cobrar frete por região", "Pull request", "open", StatusCategories.InProgress,
            ["autor-do-pr"], [], other.Clock.UtcNow.AddDays(-5), other.Clock.UtcNow.AddDays(-1), null, null, null,
            "https://github.com/acme/app/pull/45", [], PullRequest: Detail("src/Frete.cs", "src/Pedido.cs"));
        data.Upsert(item, at);
        data.Record(new SyncExecution("sync-0000000000aa", at, at, SyncStatus.Succeeded, false, 1, 1, 1, 0, 0, null));
        new FileSyncedDataStore(other.DataDir).Write(other.ProjectId, integration.Id, data);
        other.Hub.Projects.Configure(other.ProjectId, integration.Id, null, true);

        var changed = Assert.Single(other.Hub.ExternalKnowledge.Documents(other.ProjectId));

        // Mesmo texto (o dia é o mesmo), arquivos diferentes: o hash precisa ser outro.
        Assert.Equal(first.Text, changed.Text);
        Assert.NotEqual(first.Hash, changed.Hash);
    }
}
