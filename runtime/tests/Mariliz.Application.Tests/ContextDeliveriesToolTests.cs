using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// "Com base em quê você respondeu?": a IDE lê o registro de entregas, só leitura, sem o texto entregue e só do projeto do escopo.
public class ContextDeliveriesToolTests : IDisposable
{
    private readonly IntegrationHarness _harness = new();
    private readonly FileContextDeliveryStore _store;
    private readonly ContextDeliveriesTool _tool;

    public ContextDeliveriesToolTests()
    {
        _store = new FileContextDeliveryStore(_harness.DataDir);
        _tool = new ContextDeliveriesTool(() => _harness.Workspace, workspace => new ContextDeliveryReader(workspace, _store),
            _harness.Project.Root, McpScope.Of(_harness.ProjectId));
    }

    public void Dispose() => _harness.Dispose();

    private McpTool Tool => _tool.Tools().Single();

    private McpServer Server() => new("test", _tool.Tools(), _harness.Audit);

    private ContextDeliveryRecord Deliver(string channel = ContextChannels.McpTool, string client = "cursor", string? projectId = null)
    {
        _harness.Clock.UtcNow = _harness.Clock.UtcNow.AddMinutes(1);
        var package = new ContextPackage(projectId ?? _harness.ProjectId, null, ContextIntents.Development, 6000, 900, "o200k_base", "v-1234abcd", _harness.Clock.UtcNow,
            [new ContextItem("knowledge", "Texto que nunca sai pelo registro.", "knowledge", "kn-000000000001", ContextClassifications.Approved, null, ContextFreshness.Fresh)],
            [], [], "texto do pacote", null);
        var record = ContextDeliveryRecord.Of(package, new ContextDestination(channel, client), ContextConsumer.Ide, "gen-1", _harness.Clock.UtcNow, false);
        _store.Append(record);
        return record;
    }

    private Task<McpReply> Read(JsonObject? args = null) => McpContracts.ReplyAsync(Tool, new McpCall(args ?? new JsonObject(), "claude-code", CancellationToken.None));

    [Fact]
    public async Task Lista_da_mais_nova_para_a_mais_antiga_sem_o_texto_entregue()
    {
        var first = Deliver(ContextChannels.SessionHook, "claude-code");
        var second = Deliver();

        var reply = await Read();

        var deliveries = reply.Structured!["deliveries"]!.AsArray();
        Assert.Equal([second.Id, first.Id], deliveries.Select(item => item!["id"]!.GetValue<string>()));
        Assert.Equal(_harness.ProjectId, reply.Structured["projectId"]!.GetValue<string>());
        Assert.Equal("approved", deliveries[0]!["sources"]![0]!["classification"]!.GetValue<string>());
        Assert.DoesNotContain("Texto que nunca sai", reply.Structured.ToJsonString());
        Assert.DoesNotContain("texto do pacote", reply.Text);
        Assert.Contains("2 entrega(s)", reply.Text);
    }

    [Fact]
    public async Task Pelo_id_vem_uma_so_e_o_limite_corta_a_lista()
    {
        var oldest = Deliver();
        Deliver();
        Deliver();

        var one = await Read(new JsonObject { ["delivery"] = oldest.Id });
        var limited = await Read(new JsonObject { ["limit"] = 2 });

        Assert.Equal([oldest.Id], one.Structured!["deliveries"]!.AsArray().Select(item => item!["id"]!.GetValue<string>()));
        Assert.Equal(2, limited.Structured!["deliveries"]!.AsArray().Count);
    }

    [Fact]
    public async Task Sem_entrega_diz_que_nada_foi_entregue_e_id_inexistente_ou_malformado_e_erro_que_o_modelo_corrige()
    {
        var empty = await Read();
        var missing = await Assert.ThrowsAsync<McpToolException>(() => Read(new JsonObject { ["delivery"] = "ctxd-20200101T000000000Z-00000000" }));
        var malformed = await Assert.ThrowsAsync<McpToolException>(() => Read(new JsonObject { ["delivery"] = "../outro" }));

        Assert.Empty(empty.Structured!["deliveries"]!.AsArray());
        Assert.Contains("ainda não recebeu", empty.Text);
        Assert.NotEmpty(missing.Message);
        Assert.NotEmpty(malformed.Message);
        await Assert.ThrowsAsync<McpToolException>(() => Read(new JsonObject { ["limit"] = 0 }));
        await Assert.ThrowsAsync<McpToolException>(() => Read(new JsonObject { ["limit"] = ContextDeliveryReader.MaxLimit + 1 }));
    }

    [Fact]
    public void Pelo_fio_o_projeto_fora_do_escopo_e_recusado_e_a_ferramenta_e_so_leitura()
    {
        Deliver();
        var outside = new JsonObject { ["project"] = _harness.OtherProjectId };

        var (text, failed) = McpWire.Call(Server(), ContextDeliveriesTool.Name, outside);
        var (ownText, ownFailed) = McpWire.Call(Server(), ContextDeliveriesTool.Name, new JsonObject());
        var annotations = McpWire.Tools(Server()).Single(tool => tool!["name"]!.GetValue<string>() == ContextDeliveriesTool.Name)!["annotations"]!;

        Assert.True(failed);
        Assert.Contains("PROJECT_", text);
        Assert.False(ownFailed);
        Assert.Contains("1 entrega(s)", ownText);
        Assert.True(annotations["readOnlyHint"]!.GetValue<bool>());
    }

    [Fact]
    public void Esta_no_catalogo_fixo_com_o_schema_do_contrato_e_sem_argumento_obrigatorio()
    {
        Assert.Contains(ContextDeliveriesTool.Name, McpCatalog.Fixed.Select(info => info.Name));
        Assert.Null(ContextDeliveriesTool.Info.InputSchema["required"]);
        Assert.True(ContextDeliveriesTool.Info.ReadOnly);
        McpContracts.AssertSchemaIsContract(ContextDeliveriesTool.Name, ContextDeliveriesTool.Info.OutputSchema!, ContextDeliveriesTool.Info.ContractVersion);
    }
}
