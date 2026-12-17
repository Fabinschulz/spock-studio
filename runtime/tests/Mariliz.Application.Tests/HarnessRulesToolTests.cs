using System.Text.Json.Nodes;
using Mariliz.Application.Engineering;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// "Que regras valem aqui?": a IDE lê o estado do Harness e a política dos agentes em texto, só leitura e só do projeto do escopo.
public class HarnessRulesToolTests : IDisposable
{
    private readonly IntegrationHarness _harness = new();
    private readonly HarnessRulesTool _tool;

    public HarnessRulesToolTests() =>
        _tool = new HarnessRulesTool(() => _harness.Workspace, workspace => new HarnessStatusService(workspace, new TestFilesFactory(), _harness.Clock),
            _harness.Project.Root, McpScope.Of(_harness.ProjectId));

    public void Dispose() => _harness.Dispose();

    private McpServer Server() => new("test", _tool.Tools(), _harness.Audit);

    [Fact]
    public void Sem_Harness_aplicado_diz_isso_e_ainda_entrega_a_politica_que_o_hook_faz_cumprir()
    {
        var reply = McpWire.Exchange(Server(), McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = HarnessRulesTool.Name, ["arguments"] = new JsonObject() }))[^1]["result"]!;

        Assert.False(reply["isError"]?.GetValue<bool>() ?? false);
        Assert.Contains("não está aplicado", reply["content"]![0]!["text"]!.GetValue<string>());
        var result = reply["structuredContent"]!.AsObject();
        Assert.False(result["applied"]!.GetValue<bool>());
        Assert.Null(result["specificationVersion"]);
        var rules = result["policyRules"]!.AsArray().Select(rule => rule!.AsObject()).ToList();
        Assert.NotEmpty(rules);
        Assert.All(rules, rule =>
        {
            Assert.Contains(rule["decision"]!.GetValue<string>(), new[] { "deny", "ask", "allow" });
            Assert.False(string.IsNullOrWhiteSpace(rule["text"]!.GetValue<string>()));
        });
        Assert.Contains(rules, rule => rule["decision"]!.GetValue<string>() == "deny");
    }

    [Fact]
    public void Pelo_fio_o_projeto_fora_do_escopo_e_recusado_e_a_ferramenta_e_so_leitura()
    {
        var (text, failed) = McpWire.Call(Server(), HarnessRulesTool.Name, new JsonObject { ["project"] = _harness.OtherProjectId });
        var annotations = McpWire.Tools(Server()).Single(tool => tool!["name"]!.GetValue<string>() == HarnessRulesTool.Name)!["annotations"]!;

        Assert.True(failed);
        Assert.Contains("PROJECT_", text);
        Assert.True(annotations["readOnlyHint"]!.GetValue<bool>());
    }

    [Fact]
    public void Esta_no_catalogo_fixo_no_guia_e_com_o_schema_do_contrato()
    {
        Assert.Contains(HarnessRulesTool.Name, McpCatalog.Fixed.Select(info => info.Name));
        Assert.Contains(HarnessRulesTool.Name, McpToolGuide.Entries.Select(entry => entry.Name));
        Assert.Null(HarnessRulesTool.Info.InputSchema["required"]);
        McpContracts.AssertSchemaIsContract(HarnessRulesTool.Name, HarnessRulesTool.Info.OutputSchema!, HarnessRulesTool.Info.ContractVersion);
    }
}
