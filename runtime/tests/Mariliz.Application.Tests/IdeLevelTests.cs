using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// F4: a política de contextualização ganha o destino IDE. Fonte fechada para a IDE não entra no pacote de abertura nem nos números
// que o MCP devolve; a tela da pessoa segue vendo tudo.
public sealed class IdeLevelTests : IDisposable
{
    private readonly IntegrationHarness _h = new();

    public void Dispose() => _h.Dispose();

    private ContextEngine Engine() => new(_h.Workspace, new HarnessStatusService(_h.Workspace, new TestFilesFactory(), _h.Clock),
        new FileTechnologyProfileStore(_h.DataDir), new TiktokenTokenizers(), _h.Clock, _h.Hub, null);

    private void Seed(ProjectIntegration integration)
    {
        var data = new SyncedData();
        var at = _h.Clock.UtcNow.AddDays(-1);
        data.Upsert(new WorkItem(DataKinds.Issues, "1", "Titulo sigiloso", "Issue", "open", StatusCategories.Todo, [], [], at, at, null, null, null,
            "https://example.test/1", []), at);
        data.Record(new SyncExecution("sync-0000000000aa", at, at, SyncStatus.Succeeded, false, 1, 1, 1, 0, 0, null));
        new FileSyncedDataStore(_h.DataDir).Write(_h.ProjectId, integration.Id, data);
    }

    [Fact]
    public void Vinculo_novo_nasce_com_o_resumo_para_a_ide()
    {
        Assert.Equal(IdeLevel.Summary, ContextualizationPolicy.Closed.Ide);
        Assert.False(ContextualizationPolicy.Closed.FeedsKnowledge);
    }

    // Arquivos gravados antes do F4 não têm o campo: continuam valendo e dão à IDE o que ela já recebia.
    [Fact]
    public void Arquivo_antigo_sem_o_campo_ide_le_como_resumo_e_a_gravacao_nova_o_inclui()
    {
        var old = JsonSerializer.Deserialize<ContextualizationPolicy>("""{"feedsKnowledge":true}""", IntegrationJson.Options)!;

        Assert.Equal((true, IdeLevel.Summary), (old.FeedsKnowledge, old.Ide));
        Assert.Equal("none", JsonSerializer.SerializeToNode(new ContextualizationPolicy(false, IdeLevel.None), IntegrationJson.Options)!["ide"]!.GetValue<string>());
    }

    [Fact]
    public async Task Configurar_o_nivel_da_ide_nao_mexe_na_politica_de_conhecimento_e_vice_versa()
    {
        var integration = await _h.LinkGitHubAsync();

        var closed = _h.Hub.Projects.Configure(_h.ProjectId, integration.Id, null, null, IdeLevel.None);
        var both = _h.Hub.Projects.Configure(_h.ProjectId, integration.Id, null, true);

        Assert.Equal((false, IdeLevel.None), (closed.Policy.FeedsKnowledge, closed.Policy.Ide));
        Assert.Equal((true, IdeLevel.None), (both.Policy.FeedsKnowledge, both.Policy.Ide));
        Assert.Contains("\"ide\":\"none\"", _h.Audit.Entries.Last(entry => entry.Action == "integration.scope_changed").Detail);
    }

    [Fact]
    public async Task Protocolo_aceita_o_nivel_e_recusa_valor_desconhecido()
    {
        var integration = await _h.LinkGitHubAsync();

        var changed = _h.Request("integration.configure", new JsonObject { ["projectId"] = _h.ProjectId, ["integrationId"] = integration.Id, ["ide"] = "none" });
        var refused = _h.Request("integration.configure", new JsonObject { ["projectId"] = _h.ProjectId, ["integrationId"] = integration.Id, ["ide"] = "tudo" });

        Assert.Equal("none", changed["result"]!["integration"]!["policy"]!["ide"]!.GetValue<string>());
        Assert.Equal("INVALID_PARAMS", refused["error"]!["code"]!.GetValue<string>());
        Assert.Equal(IdeLevel.None, _h.Hub.Projects.List(_h.ProjectId).Single().Policy.Ide);
    }

    [Fact]
    public async Task A_central_de_conexoes_mostra_o_nivel_de_cada_projeto()
    {
        var integration = await _h.LinkGitHubAsync();
        _h.Hub.Projects.Configure(_h.ProjectId, integration.Id, null, null, IdeLevel.None);

        var reach = _h.Hub.Reach.List().Single().Projects.Single();

        Assert.Equal(IdeLevel.None, reach.Ide);
    }

    [Fact]
    public async Task Pacote_de_abertura_nao_cita_nem_o_nome_da_fonte_fechada_para_a_ide()
    {
        var integration = await _h.LinkGitHubAsync();
        Seed(integration);
        var open = Engine().Compose(_h.ProjectId, ContextIntents.Bootstrap);
        _h.Hub.Projects.Configure(_h.ProjectId, integration.Id, null, null, IdeLevel.None);

        var closed = Engine().Compose(_h.ProjectId, ContextIntents.Bootstrap);

        Assert.Contains(FakeGitHub.Repository, open.Text);
        Assert.DoesNotContain(FakeGitHub.Repository, closed.Text);
        Assert.DoesNotContain(closed.Items, item => item.Section == "connections" && item.Ref == integration.Id);
        Assert.Contains("1 integração vinculada com o contexto fechado para a IDE", closed.Text);
        Assert.DoesNotContain("Nenhuma integração nem conexão cloud vinculada", closed.Text);
        // A política faz parte da versão: quem guardou o pacote antigo sabe que ele não vale mais.
        Assert.NotEqual(open.ContextVersion, closed.ContextVersion);
    }

    // F4 v1: o mesmo vínculo fechado à IDE continua visível no consumidor App (tela/CLI).
    [Fact]
    public async Task Consumidor_app_ve_a_fonte_fechada_para_a_ide()
    {
        var integration = await _h.LinkGitHubAsync();
        Seed(integration);
        _h.Hub.Projects.Configure(_h.ProjectId, integration.Id, null, null, IdeLevel.None);

        var forIde = Engine().Compose(_h.ProjectId, ContextIntents.Bootstrap, consumer: ContextConsumer.Ide);
        var forApp = Engine().Compose(_h.ProjectId, ContextIntents.Bootstrap, consumer: ContextConsumer.App);

        Assert.DoesNotContain(FakeGitHub.Repository, forIde.Text);
        Assert.Contains(FakeGitHub.Repository, forApp.Text);
        Assert.Contains(forApp.Items, item => item.Section == "connections" && item.Ref == integration.Id);
        Assert.DoesNotContain("contexto fechado para a IDE", forApp.Text);
        Assert.Equal(forIde.ContextVersion, forApp.ContextVersion);
    }

    [Fact]
    public async Task Pacote_com_fonte_aberta_diz_que_a_ide_recebe_so_numeros_e_nunca_traz_titulos()
    {
        var integration = await _h.LinkGitHubAsync();
        Seed(integration);

        var package = Engine().Compose(_h.ProjectId, ContextIntents.Bootstrap);

        Assert.Contains("a IDE recebe só números, estados e datas, sem títulos de itens", package.Text);
        Assert.DoesNotContain("Titulo sigiloso", package.Text);
    }

    [Fact]
    public async Task Numeros_de_gestao_para_a_ide_deixam_a_fonte_fechada_de_fora_e_a_tela_continua_vendo_tudo()
    {
        var integration = await _h.LinkGitHubAsync();
        Seed(integration);
        _h.Hub.Projects.Configure(_h.ProjectId, integration.Id, null, null, IdeLevel.None);
        var forIde = new ManagementService(_h.Workspace, _h.Hub, _h.Clock, null, link => link.Policy.Ide != IdeLevel.None);

        var seenByIde = forIde.Metrics(_h.ProjectId, null);
        var seenByScreen = _h.Management.Metrics(_h.ProjectId, null);

        Assert.Empty(seenByIde.Sources);
        Assert.Empty(seenByIde.Kinds);
        Assert.Single(seenByScreen.Sources);
        Assert.NotEmpty(seenByScreen.Kinds);
    }
}
