using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// A seção "Contexto entregue" da tela Conhecimento lê estas respostas no Zod. O id e o projeto mudam a cada execução; a fixture os troca por valores
// estáveis, e o resto (campos, classificações, atualidade, o que ficou de fora) é o que o motor devolve de fato.
public class ContextDeliveriesContractTests : IDisposable
{
    private readonly IntegrationHarness _harness = new();
    private readonly FileContextDeliveryStore _store;
    private readonly EngineSession _session;
    private readonly Dictionary<string, string> _stable = [];

    public ContextDeliveriesContractTests()
    {
        _store = new FileContextDeliveryStore(_harness.DataDir);
        _session = new EngineSession("test", workspace: _harness.Workspace, integrations: _harness.Hub,
            contextDeliveries: new ContextDeliveryReader(_harness.Workspace, _store));
    }

    public void Dispose() => _harness.Dispose();

    private JsonObject Call(string method, JsonObject parameters)
    {
        var response = _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;
        return response["result"]?.AsObject() ?? throw new InvalidOperationException(response.ToJsonString());
    }

    private ContextDeliveryRecord Deliver(string intent, ContextDestination destination, ContextFocusInfo? focus, bool reused, params ContextItem[] items)
    {
        _harness.Clock.UtcNow = _harness.Clock.UtcNow.AddMinutes(5);
        var package = new ContextPackage(_harness.ProjectId, null, intent, 6000, 1840, "o200k_base", "v-1234abcd", _harness.Clock.UtcNow.AddSeconds(-30), items,
            [new ContextOmission("history", "run-9", "budget")], [], "texto do pacote", focus);
        var record = ContextDeliveryRecord.Of(package, destination, ContextConsumer.Ide, "gen-7", _harness.Clock.UtcNow, reused);
        _store.Append(record);
        return record;
    }

    [Fact]
    public void Fixtures_do_registro_de_entregas_geradas_pelo_motor()
    {
        var observed = _harness.Clock.UtcNow.AddDays(-1);
        Deliver(ContextIntents.Bootstrap, new ContextDestination(ContextChannels.SessionHook, "claude-code"), null, false,
            new ContextItem("identity", "Projeto de exemplo", "spock", "p-1", ContextClassifications.Declared, null, ContextFreshness.Fresh));
        Deliver(ContextIntents.Development, new ContextDestination(ContextChannels.McpTool, "cursor"), new ContextFocusInfo(ContextFocusKinds.Folder, "src/Pedidos"), false,
            new ContextItem("identity", "Projeto de exemplo", "spock", "p-1", ContextClassifications.Declared, null, ContextFreshness.Fresh),
            new ContextItem("relations", "Quem usa: src/Fila.cs", "index", "src/Pedidos#dependents", ContextClassifications.Discovered, observed, ContextFreshness.Fresh),
            new ContextItem("knowledge", "Pedidos entram numa fila.", "knowledge", "kn-000000000001", ContextClassifications.Approved, observed, ContextFreshness.Stale),
            new ContextItem("shared", "Fila para absorver picos.", "shared", "sk-000000000001", ContextClassifications.Reference, observed, ContextFreshness.Fresh));
        var last = Deliver(ContextIntents.Development, new ContextDestination(ContextChannels.Internal, ContextPackageFacts.Client), null, true,
            new ContextItem("identity", "Projeto de exemplo", "spock", "p-1", ContextClassifications.Declared, null, ContextFreshness.Fresh));

        var list = Call("context.deliveries.list", new JsonObject { ["projectId"] = _harness.ProjectId });
        var detail = Call("context.deliveries.get", new JsonObject { ["projectId"] = _harness.ProjectId, ["deliveryId"] = last.Id });

        Assert.Equal(["internal", "ide.mcp", "ide.hook"], list["deliveries"]!.AsArray().Select(item => item!["channel"]!.GetValue<string>()).ToArray());
        Assert.Contains(list["deliveries"]!.AsArray().SelectMany(item => item!["sources"]!.AsArray()), source => source!["classification"]!.GetValue<string>() == "reference");
        // O registro nunca guardou o texto do contexto: nada do que foi entregue pode estar na resposta.
        Assert.DoesNotContain("texto do pacote", list.ToJsonString());
        Assert.DoesNotContain("Pedidos entram numa fila.", list.ToJsonString());

        Golden("context-deliveries-list.json", list);
        Golden("context-delivery.json", detail);
    }

    [Fact]
    public void Entrega_de_outro_projeto_ou_id_fora_do_formato_nao_sai()
    {
        var record = Deliver(ContextIntents.Bootstrap, ContextDestination.Unspecified, null, false);

        var unauthorized = _session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = "context.deliveries.get",
            ["params"] = new JsonObject { ["projectId"] = "p-ffffffffffff", ["deliveryId"] = record.Id }
        }.ToJsonString()).Response;
        Assert.NotNull(unauthorized["error"]);

        var malformed = _session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = "context.deliveries.get",
            ["params"] = new JsonObject { ["projectId"] = _harness.ProjectId, ["deliveryId"] = "../outro" }
        }.ToJsonString()).Response;
        Assert.NotNull(malformed["error"]);
    }

    private void Golden(string name, JsonObject result)
    {
        var text = Stabilize(result.ToJsonString());
        var pretty = JsonNode.Parse(text)!.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).ReplaceLineEndings("\n");
        var path = ContractFiles.Path_("fixtures", "engineering", name);
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, pretty + "\n");
            return;
        }

        Assert.True(pretty == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            $"{name}: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }

    // Os ids seguem a ordem em que aparecem, então a fixture não muda de uma execução para outra. As datas vêm do relógio do teste.
    private string Stabilize(string text)
    {
        text = text.Replace(_harness.ProjectId, "p-000000000001");
        return Regex.Replace(text, @"ctxd-\d{8}T\d{9}Z-[0-9a-f]{8}", match =>
        {
            if (!_stable.TryGetValue(match.Value, out var id)) _stable[match.Value] = id = $"ctxd-20261204T120000000Z-{_stable.Count + 1:x8}";
            return id;
        });
    }
}
