using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.Quality;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// O histórico das revisões pela IDE: veredito e juízes de cada uma, só do projeto do escopo, sem trecho de código nem justificativa.
public class ReviewHistoryToolTests : IDisposable
{
    private readonly IntegrationHarness _h = new();
    private readonly FileReviewStore _store;
    private readonly ReviewHistoryTool _tool;
    private int _sequence;

    public ReviewHistoryToolTests()
    {
        _store = new FileReviewStore(_h.DataDir);
        _tool = new ReviewHistoryTool(() => _h.Workspace, _store, _h.Project.Root, McpScope.Of(_h.ProjectId));
    }

    public void Dispose() => _h.Dispose();

    private McpServer Server() => new("test", _tool.Tools(), _h.Audit);

    private void Save(string verdict, int minutesAgo, params JudgeResult[] judges)
    {
        var at = _h.Clock.UtcNow.AddMinutes(-minutesAgo);
        _store.Save(new ReviewRecord(ReviewContract.Version, $"rev-{++_sequence:x12}", _h.ProjectId, "working_tree", "main", null, null, "abc123", at, at.AddSeconds(5),
            verdict, "Resumo com justificativa interna.", new ReviewCounts(1, 1, 0, 0, 2, 0, new Dictionary<string, int>()), [], [], judges, [], [], [], []));
    }

    private JsonObject Call(JsonObject? arguments = null) =>
        McpWire.Exchange(Server(), McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = ReviewHistoryTool.Name, ["arguments"] = arguments ?? new JsonObject() }))[^1]["result"]!.AsObject();

    [Fact]
    public void Sem_revisao_gravada_diz_isso()
    {
        var reply = Call();

        Assert.Contains("ainda não tem revisão", reply["content"]![0]!["text"]!.GetValue<string>());
        Assert.Empty(reply["structuredContent"]!["reviews"]!.AsArray());
    }

    [Fact]
    public void Lista_da_mais_nova_para_a_mais_antiga_com_o_resultado_de_cada_juiz_e_respeita_o_limite()
    {
        Save(ReviewVerdicts.Rejected, 30, new JudgeResult("security", "Segurança", "rejected", "motivo interno", [], [], true));
        Save(ReviewVerdicts.Approved, 10, new JudgeResult("security", "Segurança", "approved", "outro motivo", [], [], true), new JudgeResult("model", "Modelo", "not_run", "sem chave", [], [], false));
        Save(ReviewVerdicts.Approved, 20);

        var all = Call()["structuredContent"]!;
        var one = Call(new JsonObject { ["limit"] = 1 })["structuredContent"]!;

        Assert.Equal(3, all["total"]!.GetValue<int>());
        Assert.Equal(["approved", "approved", "rejected"], all["reviews"]!.AsArray().Select(review => review!["verdict"]!.GetValue<string>()));
        Assert.Single(one["reviews"]!.AsArray());
        var judges = one["reviews"]![0]!["judges"]!.AsArray();
        Assert.Equal(2, judges.Count);
        Assert.False(judges[1]!["deterministic"]!.GetValue<bool>());
        Assert.Equal(3, one["total"]!.GetValue<int>());
        Assert.DoesNotContain("motivo", one.ToJsonString());
    }

    [Fact]
    public void Limite_fora_da_faixa_e_projeto_fora_do_escopo_sao_recusados_e_a_ferramenta_e_so_leitura()
    {
        var (_, limitFailed) = McpWire.Call(Server(), ReviewHistoryTool.Name, new JsonObject { ["limit"] = ReviewHistoryTool.MaxLimit + 1 });
        var (text, failed) = McpWire.Call(Server(), ReviewHistoryTool.Name, new JsonObject { ["project"] = _h.OtherProjectId });
        var annotations = McpWire.Tools(Server()).Single(tool => tool!["name"]!.GetValue<string>() == ReviewHistoryTool.Name)!["annotations"]!;

        Assert.True(limitFailed);
        Assert.True(failed);
        Assert.Contains("PROJECT_", text);
        Assert.True(annotations["readOnlyHint"]!.GetValue<bool>());
    }

    [Fact]
    public void Esta_no_catalogo_fixo_no_guia_e_com_o_schema_do_contrato()
    {
        Assert.Contains(ReviewHistoryTool.Name, McpCatalog.Fixed.Select(info => info.Name));
        Assert.Contains(ReviewHistoryTool.Name, McpToolGuide.Entries.Select(entry => entry.Name));
        McpContracts.AssertSchemaIsContract(ReviewHistoryTool.Name, ReviewHistoryTool.Info.OutputSchema!, ReviewHistoryTool.Info.ContractVersion);
    }
}
