using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// EP-4: o recorte da tarefa no pedido ao agente. O registro da entrega diz a execução, a tarefa, o papel e, de cada item que ficou de fora, o motivo;
// o papel tira seções inteiras antes do orçamento; um registro de antes disso continua legível.
public sealed partial class ContextIntentsTests
{
    private FileContextDeliveryStore DeliveryStore() => new(_h.DataDir);

    private ContextEngine DeliveringEngine(IKnowledgeSearchRuntime? search, ContextPackageCache? cache = null, IKnowledgeRefreshStore? index = null) => new(_h.Workspace,
        new HarnessStatusService(_h.Workspace, new TestFilesFactory(), _h.Clock), new FileTechnologyProfileStore(_h.DataDir), new TiktokenTokenizers(), _h.Clock, _h.Hub, _cloud,
        sources: _composition.ContextSources(_h.Workspace, _h.Hub, search, new TestFilesFactory()), index: index, deliveries: DeliveryStore(), cache: cache);

    private static readonly ContextDestination Handoff = new(ContextChannels.Handoff, TaskContextService.Client);

    private JsonObject[] ManyHits(int count) => [.. Enumerable.Range(1, count).Select(n => IndexedHit($"src/Orders/Parte{n}.cs", $"public class Parte{n} {{}}\n", n, $"Parte{n}"))];

    private void SeedOrders(int count = 3)
    {
        _h.Project.Write(OrderFile, OrderCode);
        for (var n = 1; n <= count; n++) _h.Project.Write($"src/Orders/Parte{n}.cs", $"public class Parte{n} {{}}\n");
    }

    [Fact]
    public async Task A_entrega_registra_a_execucao_a_tarefa_e_o_papel_e_a_chave_do_ticket_vira_o_foco()
    {
        JiraLinkWithItem(IdeLevel.Full);
        SeedOrders();
        var index = new FakeIndex(IndexedHit(OrderFile, OrderCode, 1, "OrderService"));

        var package = await DeliveringEngine(index).ComposeAsync(_h.ProjectId, ContextIntents.Development, 3000, "APP-123", default, ContextConsumer.Ide, Handoff,
            "Cobrar frete por região", ContextRole.Implementer, ContextTaskRef.Of("ex-0123456789ab", "APP-123"));

        Assert.Equal(new ContextFocusInfo(ContextFocusKinds.Item, "APP-123"), package.Focus);
        var record = Assert.Single(DeliveryStore().List(_h.ProjectId));
        Assert.Equal((ContextChannels.Handoff, "agent-handoff"), (record.Destination.Channel, record.Destination.Client));
        Assert.Equal(("ex-0123456789ab", "APP-123", "implementer"), (record.RunId, record.TaskKey, record.Role));
        Assert.Equal(new ContextFocusInfo(ContextFocusKinds.Item, "APP-123"), record.Focus);
        Assert.Contains(record.Sources, source => source.Section == "evidence" && source.Ref == $"{OrderFile}#L1");
    }

    [Fact]
    public async Task O_motivo_de_cada_item_que_ficou_de_fora_vai_para_o_registro_com_um_codigo_estavel()
    {
        JiraLinkWithItem(IdeLevel.None);
        SeedOrders(7);
        // Três trechos de arquivos diferentes além do limite de 5, mais um repetido.
        var hits = ManyHits(7).Append(IndexedHit("src/Orders/Parte1.cs", "public class Parte1 {}\n", 1, "Parte1")).ToArray();

        var package = await DeliveringEngine(new FakeIndex(hits)).ComposeAsync(_h.ProjectId, ContextIntents.Development, 3000, "APP-123", default, ContextConsumer.Ide,
            Handoff, null, ContextRole.Implementer, ContextTaskRef.Of("ex-0123456789ab", "APP-123"));

        var record = Assert.Single(DeliveryStore().List(_h.ProjectId));
        var byCode = record.OmittedItems!.GroupBy(item => item.Code).ToDictionary(group => group.Key, group => group.Count());
        Assert.Equal(2, byCode[OmissionCodes.Limit]);
        Assert.Equal(1, byCode[OmissionCodes.Duplicate]);
        Assert.Contains(record.OmittedItems!, item => item.Code == OmissionCodes.Limit && item.Ref == "src/Orders/Parte6.cs#L6" && item.Reason.Contains("até 5 trechos"));
        // A integração fechada à IDE (IdeLevel.None) aparece só como o vínculo que ficou de fora, nunca pelo conteúdo.
        var closed = Assert.Single(record.OmittedItems!, item => item.Code == OmissionCodes.IdeClosed);
        Assert.False(string.IsNullOrEmpty(closed.Ref));
        Assert.Equal(package.Omitted.Count, record.Omitted);
        // O texto do pacote conta só o orçamento: o que saiu por outro motivo não vira "itens ficaram de fora pelo orçamento".
        Assert.DoesNotContain("ficaram de fora pelo orçamento", package.Text);
    }

    [Fact]
    public async Task O_orcamento_que_acaba_vira_omissao_com_o_codigo_budget_e_a_contagem_antiga_continua()
    {
        SeedOrders();
        var package = await DeliveringEngine(new FakeIndex(IndexedHit(OrderFile, OrderCode, 1, "OrderService"))).ComposeAsync(_h.ProjectId, ContextIntents.Development,
            ContextEngine.MinBudget, OrderFile, default, ContextConsumer.Ide, Handoff);

        Assert.NotEmpty(package.Omitted);
        var record = Assert.Single(DeliveryStore().List(_h.ProjectId));
        Assert.Equal(package.Omitted.Count, record.Omitted);
        Assert.All(package.Omitted, omission => Assert.Equal(OmissionCodes.Budget, omission.Code));
        Assert.Equal(package.Omitted.Count, record.OmittedItems!.Count(item => item.Code == OmissionCodes.Budget));
        Assert.All(record.OmittedItems!.Where(item => item.Code == OmissionCodes.Budget), item => Assert.Equal("Não coube no orçamento de tokens.", item.Reason));
    }

    [Fact]
    public async Task O_revisor_nao_recebe_a_evidencia_do_implementador_e_o_motivo_fica_no_registro()
    {
        SeedOrders();
        var index = new FakeIndex(IndexedHit(OrderFile, OrderCode, 1, "OrderService"));
        var engine = DeliveringEngine(index);

        var implementer = await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, 3000, OrderFile, default, ContextConsumer.Ide, Handoff);
        var reviewer = await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, 3000, OrderFile, default, ContextConsumer.Ide, Handoff, null, ContextRole.Reviewer);

        Assert.NotEmpty(Evidence(implementer));
        Assert.Empty(Evidence(reviewer));
        Assert.NotEmpty(In(reviewer, "focus"));
        var omission = Assert.Single(reviewer.Skipped!, item => item.Code == OmissionCodes.OutsideRole && item.Section == "evidence");
        Assert.Equal($"{OrderFile}#L1", omission.Ref);
        Assert.Contains("papel reviewer", omission.Reason);
        var record = DeliveryStore().List(_h.ProjectId).First(delivery => delivery.Role == "reviewer");
        Assert.Contains(record.OmittedItems!, item => item.Code == OmissionCodes.OutsideRole && item.Section == "evidence");
        // O pacote do implementador não muda por causa do papel novo: o padrão é o pacote inteiro.
        Assert.DoesNotContain(implementer.Skipped ?? [], item => item.Code == OmissionCodes.OutsideRole);
    }

    [Fact]
    public async Task O_papel_entra_na_versao_e_no_cache_senao_um_papel_serviria_o_pacote_do_outro()
    {
        SeedOrders();
        var cache = new ContextPackageCache();
        var index = new FakeIndex(IndexedHit(OrderFile, OrderCode, 1, "OrderService"));
        var engine = DeliveringEngine(index, cache, new IndexStore { State = Indexed("resumo-a") });

        var first = await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, 3000, OrderFile, default, ContextConsumer.Ide, Handoff);
        var planner = await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, 3000, OrderFile, default, ContextConsumer.Ide, Handoff, null, ContextRole.Planner);
        var again = await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, 3000, OrderFile, default, ContextConsumer.Ide, Handoff);

        Assert.NotEqual(first.ContextVersion, planner.ContextVersion);
        Assert.Equal(first.ContextVersion, again.ContextVersion);
        Assert.Equal(2, DeliveryStore().List(_h.ProjectId).Count(record => record.Role == "implementer"));
        Assert.Contains(DeliveryStore().List(_h.ProjectId), record => record.Role == "implementer" && record.Reused);
        Assert.DoesNotContain(DeliveryStore().List(_h.ProjectId), record => record.Role == "planner" && record.Reused);
    }

    [Fact]
    public async Task O_planejador_nao_leva_comandos_nem_harness_e_o_implementador_leva()
    {
        SeedOrders();
        var engine = DeliveringEngine(new FakeIndex(IndexedHit(OrderFile, OrderCode, 1, "OrderService")));

        var implementer = await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, 3000, OrderFile, default, ContextConsumer.Ide, Handoff);
        var planner = await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, 3000, OrderFile, default, ContextConsumer.Ide, Handoff, null, ContextRole.Planner);

        Assert.Contains(implementer.Items, item => item.Section == "harness");
        Assert.DoesNotContain(planner.Items, item => item.Section is "harness" or "commands" or "history" or "releases");
        Assert.Contains(planner.Skipped!, item => item.Section == "harness" && item.Code == OmissionCodes.OutsideRole);
        Assert.NotEmpty(Evidence(planner));
    }

    [Fact]
    public void Registro_de_antes_do_papel_e_do_motivo_continua_legivel_e_vale_como_implementer_sem_a_lista_dos_omitidos()
    {
        var id = ContextDeliveryIds.New(_h.Clock.UtcNow);
        var old = new JsonObject
        {
            ["id"] = id, ["deliveredAt"] = "2026-12-01T10:00:00Z", ["projectId"] = _h.ProjectId, ["intent"] = "development",
            ["focus"] = new JsonObject { ["kind"] = "file", ["value"] = OrderFile },
            ["destination"] = new JsonObject { ["channel"] = "ide.mcp", ["client"] = "claude-code" }, ["consumer"] = 0,
            ["contextVersion"] = "ctx-0123456789abcdef", ["indexGeneration"] = null, ["budgetTokens"] = 6000, ["usedTokens"] = 100, ["tokenMethod"] = "tiktoken",
            ["composedAt"] = "2026-12-01T10:00:00Z", ["reused"] = false, ["packageHash"] = "0123456789abcdef",
            ["sources"] = new JsonArray(), ["omitted"] = 4
        };
        var folder = Path.Combine(_h.DataDir, "projects", _h.ProjectId, "context-deliveries");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, id + ".json"), old.ToJsonString());

        var record = Assert.Single(DeliveryStore().List(_h.ProjectId));
        var json = ContextDeliveryReader.ToJson(record);

        Assert.Equal((null, null, null, 4), (record.RunId, record.TaskKey, record.Role, record.Omitted));
        Assert.Equal("implementer", json["role"]!.GetValue<string>());
        Assert.Null(json["runId"]);
        Assert.Empty(json["omittedItems"]!.AsArray());
        Assert.Equal(4, json["omitted"]!.GetValue<int>());
    }

    [Fact]
    public async Task O_recorte_da_tarefa_traz_as_evidencias_com_caminho_e_linha_limitadas_e_sem_o_mapa_manda_chamar_o_impacto()
    {
        JiraLinkWithItem(IdeLevel.Full);
        SeedOrders(7);
        var service = new TaskContextService(_h.Workspace, DeliveringEngine(new FakeIndex(ManyHits(7))));

        var context = await service.ComposeAsync(_h.ProjectId, "ex-0123456789ab", "APP-123", "Atuar na tarefa APP-123: Cobrar frete", ContextRole.Implementer, default);

        Assert.Equal(("APP-123", "ex-0123456789ab", "implementer", true), (context.TaskKey, context.RunId, context.Role, context.TicketFound));
        Assert.Equal(TaskContextService.MaxEvidence, context.Evidence.Count);
        Assert.Equal(("src/Orders/Parte1.cs", 1), (context.Evidence[0].Path, context.Evidence[0].Line));
        Assert.Equal(2, context.OmittedCount);
        Assert.All(context.Omitted, item => Assert.Equal(OmissionCodes.Limit, item.Code));
        Assert.False(context.ImpactChecked);
        Assert.Contains(context.Limitations, text => text.Contains("spock_impact"));
        Assert.Equal(BlindSpotKinds.NotIndexed, Assert.Single(context.BlindSpots).Kind);
        Assert.Equal((0, false), (context.ImpactDepth, context.Stale.Checked));
        var record = Assert.Single(DeliveryStore().List(_h.ProjectId));
        Assert.Equal(("ex-0123456789ab", "APP-123"), (record.RunId, record.TaskKey));
        Assert.Equal(ContextChannels.Handoff, record.Destination.Channel);
    }

    [Fact]
    public async Task O_recorte_recusa_um_papel_que_nao_existe_e_um_pedido_sem_chave_nem_texto()
    {
        var service = new TaskContextService(_h.Workspace, DeliveringEngine(new FakeIndex()));

        await Assert.ThrowsAsync<Mariliz.Application.Protocol.ParamException>(() => service.ComposeAsync(_h.ProjectId, null, null, "  ", ContextRole.Implementer, default));
        Assert.Null(ContextRoles.Parse("chefe"));
        Assert.Equal(ContextRole.Implementer, ContextRoles.Parse(null));
        Assert.Equal(ContextRole.Reviewer, ContextRoles.Parse("reviewer"));
        Assert.Null(ContextTaskRef.Of(null, " "));
    }
}
