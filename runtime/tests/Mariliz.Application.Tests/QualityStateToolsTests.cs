using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Validation;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// Arquitetura e evals pela IDE: leitura do que o Spock já mostra, só do projeto do escopo, sem rodar nada.
public class QualityStateToolsTests : IDisposable
{
    private readonly IntegrationHarness _harness = new();
    private readonly FileRunStore _store;
    private readonly QualityStateTools _tools;
    private readonly FakeBoundariesEngine _engine = new() { Indexed = false };
    private readonly MemoryArchitectureReportStore _reports = new();

    public QualityStateToolsTests()
    {
        _store = new FileRunStore(_harness.DataDir);
        _tools = new QualityStateTools(() => _harness.Workspace, new LocalProjectFilesFactory(),
            new ArchitectureReportService(new ProjectStructureMap(_engine, _harness.DataDir), _reports, _harness.Clock),
            workspace => new HarnessEvalService(workspace, _store), _harness.Project.Root, McpScope.Of(_harness.ProjectId));
    }

    public void Dispose() => _harness.Dispose();

    private McpServer Server() => new("test", _tools.Tools(), _harness.Audit);

    private JsonObject Call(string tool, JsonObject? arguments = null) =>
        McpWire.Exchange(Server(), McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments ?? new JsonObject() }))[^1]["result"]!.AsObject();

    [Fact]
    public void Evals_sem_execucao_dizem_que_nao_ha_resultado_em_vez_de_inventar_aprovacao()
    {
        var reply = Call(QualityStateTools.EvalsName);

        Assert.Contains("não teve o Harness aplicado", reply["content"]![0]!["text"]!.GetValue<string>());
        var result = reply["structuredContent"]!;
        Assert.Null(result["run"]);
        Assert.Empty(result["evals"]!.AsArray());
    }

    [Fact]
    public void Evals_devolvem_a_ultima_execucao_com_o_estado_gravado()
    {
        _store.SaveJournal(new RunJournal
        {
            RunId = "run-000000000001", ProjectId = _harness.ProjectId, Kind = RunKinds.Validate, State = RunStates.Completed,
            StartedAt = _harness.Clock.UtcNow, FinishedAt = _harness.Clock.UtcNow.AddMinutes(1),
            Evals = [new EvalSummary { Id = EvalIds.Config, Status = "Passed", Required = true }, new EvalSummary { Id = EvalIds.Regression, Status = "NotRun", Required = false }]
        });

        var result = Call(QualityStateTools.EvalsName)["structuredContent"]!;

        Assert.Equal("validate", result["run"]!["kind"]!.GetValue<string>().ToLowerInvariant());
        var evals = result["evals"]!.AsArray().Select(eval => eval!.AsObject()).ToList();
        Assert.Equal(2, evals.Count);
        Assert.Contains(evals, eval => eval["required"]!.GetValue<bool>());
        Assert.Contains(evals, eval => !eval["required"]!.GetValue<bool>() && eval["status"]!.GetValue<string>() != evals.First(other => other["required"]!.GetValue<bool>())["status"]!.GetValue<string>());
    }

    [Fact]
    public void Arquitetura_traz_a_analise_do_codigo_e_avisa_quando_nao_ha_avaliacao_gravada()
    {
        var reply = Call(QualityStateTools.ArchitectureName);

        Assert.Contains("ainda não há avaliação", reply["content"]![0]!["text"]!.GetValue<string>());
        var result = reply["structuredContent"]!;
        Assert.Null(result["assessment"]);
        Assert.True(result["findingsTotal"]!.GetValue<int>() >= result["findings"]!.AsArray().Count);
        Assert.False(string.IsNullOrWhiteSpace(result["assessmentPath"]!.GetValue<string>()));
    }

    [Fact]
    public void Arquitetura_sem_indice_diz_que_veio_do_caminho_sem_mapa_e_nao_grava()
    {
        var result = Call(QualityStateTools.ArchitectureName)["structuredContent"]!;

        Assert.Equal(ArchitectureSources.Fallback, result["source"]!.GetValue<string>());
        Assert.Equal(ArchitectureReportOrigins.Fallback, result["origin"]!.GetValue<string>());
        Assert.Null(result["graphRevision"]);
        Assert.Null(result["storeProblem"]);
        Assert.False(string.IsNullOrWhiteSpace(result["fallbackReason"]!.GetValue<string>()));
        Assert.NotEmpty(result["blindSpots"]!.AsArray());
        Assert.NotEmpty(result["limitations"]!.AsArray());
        Assert.Equal(0, _reports.Writes);
    }

    [Fact]
    public void Arquitetura_com_indice_e_lida_do_disco_na_segunda_chamada()
    {
        _engine.Indexed = true;

        var first = Call(QualityStateTools.ArchitectureName)["structuredContent"]!;
        var second = Call(QualityStateTools.ArchitectureName)["structuredContent"]!;

        Assert.Equal((ArchitectureSources.Index, ArchitectureReportOrigins.Computed, 7), (first["source"]!.GetValue<string>(), first["origin"]!.GetValue<string>(), first["graphRevision"]!.GetValue<int>()));
        Assert.Equal(ArchitectureReportOrigins.Persisted, second["origin"]!.GetValue<string>());
        Assert.Equal(1, _reports.Writes);
        Assert.Equal(first["findingsTotal"]!.GetValue<int>(), second["findingsTotal"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(QualityStateTools.ArchitectureName)]
    [InlineData(QualityStateTools.EvalsName)]
    public void Pelo_fio_o_projeto_fora_do_escopo_e_recusado_e_a_ferramenta_e_so_leitura(string tool)
    {
        var (text, failed) = McpWire.Call(Server(), tool, new JsonObject { ["project"] = _harness.OtherProjectId });
        var annotations = McpWire.Tools(Server()).Single(item => item!["name"]!.GetValue<string>() == tool)!["annotations"]!;

        Assert.True(failed);
        Assert.Contains("PROJECT_", text);
        Assert.True(annotations["readOnlyHint"]!.GetValue<bool>());
    }

    [Fact]
    public void Estao_no_catalogo_fixo_no_guia_e_com_o_schema_do_contrato()
    {
        foreach (var info in new[] { QualityStateTools.Architecture, QualityStateTools.Evals })
        {
            Assert.Contains(info.Name, McpCatalog.Fixed.Select(item => item.Name));
            Assert.Contains(info.Name, McpToolGuide.Entries.Select(entry => entry.Name));
            McpContracts.AssertSchemaIsContract(info.Name, info.OutputSchema!, info.ContractVersion);
        }
    }
}
