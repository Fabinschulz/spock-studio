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
        var data = new SyncedData();
        foreach (var item in items) data.Upsert(item, Now);
        data.Record(new SyncExecution("sync-0000000000aa", Now, Now, status, false, 1, data.Items.Count, data.Items.Count, 0, 0, null));
        new FileSyncedDataStore(h.DataDir).Write(h.ProjectId, integration.Id, data);
        return h;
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

    [Fact]
    public async Task Fixture_de_contrato_das_tarefas_abertas()
    {
        using var h = await Seed(
        [
            Item("APP-2", DataKinds.Issues, StatusCategories.InProgress, 1, priority: "Alta"),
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
