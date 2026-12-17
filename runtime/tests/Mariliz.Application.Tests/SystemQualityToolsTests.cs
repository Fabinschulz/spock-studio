using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// Avaliação do sistema e segurança pela IDE: leitura do que a área Qualidade já mostra, só do projeto do escopo.
public class SystemQualityToolsTests : IDisposable
{
    private const string Secret = "AKIAIOSFODNN7EXAMPLE";
    private const string AppUrl = "https://hml.exemplo-interno.test";

    private readonly IntegrationHarness _h = new();
    private readonly FileAssessmentStore _store;
    private readonly SystemQualityTools _tools;

    public SystemQualityToolsTests()
    {
        _store = new FileAssessmentStore(_h.DataDir);
        _tools = new SystemQualityTools(() => _h.Workspace, _store, _store, new LocalProjectFilesFactory(), _h.Clock, _h.Project.Root, McpScope.Of(_h.ProjectId));
    }

    public void Dispose() => _h.Dispose();

    private McpServer Server() => new("test", _tools.Tools(), _h.Audit);

    private JsonObject Call(string tool, JsonObject? arguments = null) =>
        McpWire.Exchange(Server(), McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments ?? new JsonObject() }))[^1]["result"]!.AsObject();

    [Fact]
    public void Sem_avaliacao_gravada_diz_isso()
    {
        var reply = Call(SystemQualityTools.AssessmentsName);

        Assert.Contains("ainda não tem avaliação", reply["content"]![0]!["text"]!.GetValue<string>());
        Assert.Empty(reply["structuredContent"]!["items"]!.AsArray());
    }

    [Fact]
    public void Avaliacao_aberta_sem_execucao_aparece_sem_veredito_e_sem_o_endereco_do_ambiente()
    {
        _store.Save(new AssessmentRecord(AssessmentContract.Version, "asm-000000000001", _h.ProjectId, _h.Clock.UtcNow, _h.Clock.UtcNow, AssessmentStates.Open,
            new AssessmentEnvironment("staging", AppUrl, [], [], false, []), new AssessmentSource("repository", "main", "abc123", false),
            new EnvironmentCheck(_h.Clock.UtcNow, true, 200, AppUrl, [], "none", null, null), [], []));

        var reply = Call(SystemQualityTools.AssessmentsName);

        var result = reply["structuredContent"]!;
        var item = Assert.Single(result["items"]!.AsArray())!;
        Assert.Equal("asm-000000000001", item["id"]!.GetValue<string>());
        Assert.Null(item["verdict"]);
        Assert.Null(item["totals"]);
        Assert.Equal(1, result["counts"]!["open"]!.GetValue<int>());
        Assert.DoesNotContain("exemplo-interno", result.ToJsonString());
    }

    [Fact]
    public void Varredura_acha_a_credencial_com_arquivo_e_linha_sem_devolver_o_valor()
    {
        File.WriteAllText(Path.Combine(_h.Project.Root, "config.js"), $"export const chave = '{Secret}';\n");

        var reply = Call(SystemQualityTools.SecurityName);

        var result = reply["structuredContent"]!;
        Assert.True(result["findingsTotal"]!.GetValue<int>() >= 1);
        var finding = result["findings"]!.AsArray().Select(item => item!.AsObject()).First(item => item["path"]!.GetValue<string>().EndsWith("config.js"));
        Assert.Equal(1, finding["line"]!.GetValue<int>());
        Assert.DoesNotContain(Secret, reply.ToJsonString());
    }

    [Theory]
    [InlineData(SystemQualityTools.AssessmentsName)]
    [InlineData(SystemQualityTools.SecurityName)]
    public void Pelo_fio_o_projeto_fora_do_escopo_e_recusado_e_a_ferramenta_e_so_leitura(string tool)
    {
        var (text, failed) = McpWire.Call(Server(), tool, new JsonObject { ["project"] = _h.OtherProjectId });
        var annotations = McpWire.Tools(Server()).Single(item => item!["name"]!.GetValue<string>() == tool)!["annotations"]!;

        Assert.True(failed);
        Assert.Contains("PROJECT_", text);
        Assert.True(annotations["readOnlyHint"]!.GetValue<bool>());
    }

    [Fact]
    public void Estao_no_catalogo_fixo_no_guia_e_com_o_schema_do_contrato()
    {
        foreach (var info in new[] { SystemQualityTools.Assessments, SystemQualityTools.Security })
        {
            Assert.Contains(info.Name, McpCatalog.Fixed.Select(item => item.Name));
            Assert.Contains(info.Name, McpToolGuide.Entries.Select(entry => entry.Name));
            McpContracts.AssertSchemaIsContract(info.Name, info.OutputSchema!, info.ContractVersion);
        }
    }
}
