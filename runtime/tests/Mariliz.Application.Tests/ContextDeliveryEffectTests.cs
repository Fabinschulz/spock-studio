using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// P2-6: como terminaram as execuções que receberam contexto e as outras do mesmo tipo. A relação é observada, nunca causa.
public class ContextDeliveryEffectTests : IDisposable
{
    private readonly IntegrationHarness _harness = new();
    private readonly FileContextDeliveryStore _deliveries;
    private readonly FileRunStore _runs;
    private readonly EngineSession _session;
    private readonly DateTimeOffset _start;

    public ContextDeliveryEffectTests()
    {
        _deliveries = new FileContextDeliveryStore(_harness.DataDir);
        _runs = new FileRunStore(_harness.DataDir);
        _start = _harness.Clock.UtcNow;
        _session = new EngineSession("test", workspace: _harness.Workspace, integrations: _harness.Hub,
            contextDeliveryEffect: new ContextDeliveryEffect(_harness.Workspace, _deliveries, _runs));
    }

    public void Dispose() => _harness.Dispose();

    private JsonObject Call(string method, JsonObject parameters) =>
        _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    private JsonObject Effect() => Call("context.deliveries.effect", new JsonObject { ["projectId"] = _harness.ProjectId })["result"]!.AsObject();

    private void Run(string suffix, string kind, string state, TimeSpan after, Action<RunJournal>? shape = null)
    {
        var journal = new RunJournal { RunId = $"run-{suffix}", ProjectId = _harness.ProjectId, Kind = kind, State = state, StartedAt = _start + after };
        shape?.Invoke(journal);
        _runs.SaveJournal(journal);
    }

    private void Deliver(string? runId, TimeSpan after, IReadOnlyList<ContextItem>? items = null, int budgetOmitted = 0)
    {
        var at = _start + after;
        var omitted = Enumerable.Range(0, budgetOmitted).Select(index => new ContextOmission("evidence", $"trecho-{index}", "O orçamento acabou.")).ToList();
        var package = new ContextPackage(_harness.ProjectId, null, ContextIntents.Development, 6000, 900, "o200k_base", "v-1234abcd", at.AddSeconds(-5), items ?? [], omitted, [], "texto", null);
        _deliveries.Append(ContextDeliveryRecord.Of(package, new ContextDestination(ContextChannels.Handoff), ContextConsumer.App, null, at, false) with { RunId = runId });
    }

    private ContextItem Source(string reference, string freshness) =>
        new("evidence", "texto do trecho", "index", reference, ContextClassifications.Discovered, _start, freshness);

    private static Action<RunJournal> Graph(int files) => journal => journal.DependencyGraph = new JsonObject
    {
        ["schema"] = "engineering.impact.graph.v1",
        ["source"] = "index",
        ["indexComplete"] = true,
        ["readAt"] = "2026-12-19T10:00:00.000Z",
        ["files"] = new JsonArray(Enumerable.Range(0, files).Select(index => (JsonNode)new JsonObject { ["file"] = $"src/arquivo-{index}.cs", ["state"] = "read" }).ToArray())
    };

    private static Action<RunJournal> Judged(string outcome, int files = 0)
    {
        var graph = files == 0 ? null : Graph(files);
        return journal =>
        {
            journal.Judgment = new JournalJudgment { Outcome = outcome };
            graph?.Invoke(journal);
        };
    }

    private JsonObject Breakdown(string kind) =>
        Effect()["breakdown"]!["kinds"]!.AsArray().Select(item => item!.AsObject()).Single(item => item["kind"]!.GetValue<string>() == kind);

    private static JsonObject Cell(JsonObject kind, string axis, string key, string value, string cell = "cell") =>
        kind[axis]!.AsArray().Select(item => item!.AsObject()).Single(item => item[key]!.GetValue<string>() == value)[cell]!.AsObject();

    private static string Counts(JsonObject cell) =>
        string.Join(",", new[] { "runs", "completed", "completedWithLimitations", "failed", "open" }.Select(name => cell[name]!.GetValue<int>()))
        + "|" + string.Join(",", cell["verdicts"]!.AsArray().Select(item => $"{item!["status"]!.GetValue<string>()}={item["count"]!.GetValue<int>()}"));

    [Fact]
    public void Sem_nenhuma_entrega_nao_ha_o_que_comparar()
    {
        Run("000000000001", RunKinds.Workflow, RunStates.Completed, TimeSpan.FromMinutes(1));

        var result = Effect();

        Assert.Null(result["since"]?.GetValue<string>());
        Assert.Equal(0, result["withContext"]!["runs"]!.GetValue<int>());
        Assert.Equal(0, result["withoutContext"]!["runs"]!.GetValue<int>());
        Assert.Empty(result["runs"]!.AsArray());
    }

    [Fact]
    public void Compara_so_execucoes_do_mesmo_tipo_e_so_depois_que_o_registro_comecou()
    {
        // Antes do registro de entregas e de outro tipo: nenhuma das duas diz que o contexto faltou.
        Run("00000000000a", RunKinds.Workflow, RunStates.Failed, TimeSpan.FromMinutes(-30));
        Run("00000000000b", RunKinds.Apply, RunStates.Failed, TimeSpan.FromMinutes(10));

        Run("000000000001", RunKinds.Workflow, RunStates.Completed, TimeSpan.FromMinutes(1));
        Run("000000000002", RunKinds.Workflow, RunStates.CompletedWithLimitations, TimeSpan.FromMinutes(2));
        Run("000000000003", RunKinds.Workflow, RunStates.Failed, TimeSpan.FromMinutes(3));
        Run("000000000004", RunKinds.Workflow, RunStates.Running, TimeSpan.FromMinutes(4));
        Run("000000000005", RunKinds.Workflow, RunStates.Cancelled, TimeSpan.FromMinutes(5));
        Deliver("run-000000000001", TimeSpan.FromSeconds(30));
        // Duas entregas para a mesma execução contam uma execução só.
        Deliver("run-000000000001", TimeSpan.FromMinutes(1));
        Deliver("run-000000000002", TimeSpan.FromMinutes(2));
        Deliver(null, TimeSpan.FromMinutes(3));
        Deliver("run-ffffffffffff", TimeSpan.FromMinutes(3));

        var result = Effect();

        Assert.Equal(["workflow"], result["kinds"]!.AsArray().Select(item => item!.GetValue<string>()));
        var with = result["withContext"]!;
        Assert.Equal((2, 1, 1, 0, 0), (with["runs"]!.GetValue<int>(), with["completed"]!.GetValue<int>(), with["completedWithLimitations"]!.GetValue<int>(),
            with["failed"]!.GetValue<int>(), with["open"]!.GetValue<int>()));
        var without = result["withoutContext"]!;
        Assert.Equal((3, 0, 0, 1, 2), (without["runs"]!.GetValue<int>(), without["completed"]!.GetValue<int>(), without["completedWithLimitations"]!.GetValue<int>(),
            without["failed"]!.GetValue<int>(), without["open"]!.GetValue<int>()));
        Assert.Equal(ContextDeliveryEffect.MinimumClosedRuns, result["minimumClosedRuns"]!.GetValue<int>());
        Assert.Equal(["run-000000000002", "run-000000000001"], result["runs"]!.AsArray().Select(item => item!["runId"]!.GetValue<string>()));
    }

    // Seis workflows que receberam contexto, de qualidade e tamanho de impacto diferentes, e três do mesmo tipo que não receberam.
    private void SeedWorkflows()
    {
        var fresh = new[] { Source("a", ContextFreshness.Fresh), Source("b", ContextFreshness.Unknown) };
        var withdrawn = new[] { Source("a", ContextFreshness.Fresh), Source("c", ContextFreshness.Stale) };

        Run("000000000001", RunKinds.Workflow, RunStates.CompletedWithLimitations, TimeSpan.FromMinutes(1), Judged("passed", files: 2));
        Run("000000000002", RunKinds.Workflow, RunStates.CompletedWithLimitations, TimeSpan.FromMinutes(2), Judged("failed", files: 5));
        Run("000000000003", RunKinds.Workflow, RunStates.CompletedWithLimitations, TimeSpan.FromMinutes(3), Judged("passed", files: 4));
        Run("000000000004", RunKinds.Workflow, RunStates.Failed, TimeSpan.FromMinutes(4));
        Run("000000000005", RunKinds.Workflow, RunStates.CompletedWithLimitations, TimeSpan.FromMinutes(5), Judged("passed", files: 1));
        Run("000000000006", RunKinds.Workflow, RunStates.CompletedWithLimitations, TimeSpan.FromMinutes(6), Judged("passed", files: 3));
        Deliver("run-000000000001", TimeSpan.FromSeconds(30), fresh);
        Deliver("run-000000000002", TimeSpan.FromMinutes(1), fresh, budgetOmitted: 2);
        Deliver("run-000000000003", TimeSpan.FromMinutes(2), withdrawn);
        // Duas entregas para a mesma execução: basta uma com fonte velha para a execução não valer como "completa e atual".
        Deliver("run-000000000004", TimeSpan.FromMinutes(3), fresh);
        Deliver("run-000000000004", TimeSpan.FromMinutes(3.5), withdrawn);
        // Entrega sem nenhuma fonte: não diz nada sobre completude.
        Deliver("run-000000000005", TimeSpan.FromMinutes(4));
        Deliver("run-000000000006", TimeSpan.FromMinutes(5), fresh);

        Run("0000000000a1", RunKinds.Workflow, RunStates.CompletedWithLimitations, TimeSpan.FromMinutes(7), Judged("passed", files: 2));
        Run("0000000000a2", RunKinds.Workflow, RunStates.Failed, TimeSpan.FromMinutes(8), Judged("failed", files: 6));
        Run("0000000000a3", RunKinds.Workflow, RunStates.CompletedWithLimitations, TimeSpan.FromMinutes(9));
    }

    [Fact]
    public void Separa_o_contexto_completo_e_atual_do_que_teve_omissao_ou_fonte_velha()
    {
        SeedWorkflows();

        var workflow = Breakdown(RunKinds.Workflow);

        Assert.Equal("judge", workflow["verdictSource"]!.GetValue<string>());
        Assert.Equal("2,0,2,0,0|passed=2", Counts(Cell(workflow, "byQuality", "quality", "complete")));
        // Omissão por orçamento, fonte velha e a execução com uma entrega velha: o veredito de quem falhou é "sem veredito".
        Assert.Equal("3,0,2,1,0|passed=1,below_minimum=1,none=1", Counts(Cell(workflow, "byQuality", "quality", "degraded")));
        Assert.Equal("1,0,1,0,0|passed=1", Counts(Cell(workflow, "byQuality", "quality", "unknown")));
    }

    [Fact]
    public void Separa_pelo_tamanho_do_impacto_e_manda_o_que_nao_tem_grafo_para_sem_dado()
    {
        SeedWorkflows();

        var workflow = Breakdown(RunKinds.Workflow);

        Assert.Equal(ContextDeliveryBreakdown.ManyFilesFrom, Effect()["breakdown"]!["impactManyFilesFrom"]!.GetValue<int>());
        // Poucos: 2, 1 e 3 arquivos. Muitos: 5 e 4. Sem dado: a execução que falhou antes do impacto.
        Assert.Equal("3,0,3,0,0|passed=3", Counts(Cell(workflow, "bySize", "size", "few", "withContext")));
        Assert.Equal("2,0,2,0,0|passed=1,below_minimum=1", Counts(Cell(workflow, "bySize", "size", "many", "withContext")));
        Assert.Equal("1,0,0,1,0|none=1", Counts(Cell(workflow, "bySize", "size", "unknown", "withContext")));
        // Sem contexto, a mesma régua: 2 arquivos é pouco, 6 é muito, e o que não gravou grafo fica sem dado.
        Assert.Equal("1,0,1,0,0|passed=1", Counts(Cell(workflow, "bySize", "size", "few", "withoutContext")));
        Assert.Equal("1,0,0,1,0|none=1", Counts(Cell(workflow, "bySize", "size", "many", "withoutContext")));
        Assert.Equal("1,0,1,0,0|none=1", Counts(Cell(workflow, "bySize", "size", "unknown", "withoutContext")));
    }

    [Fact]
    public void Cruza_qualidade_e_tamanho_so_com_os_dois_eixos_conhecidos()
    {
        SeedWorkflows();

        var workflow = Breakdown(RunKinds.Workflow);
        var cells = workflow["byQualityAndSize"]!.AsArray().Select(item => item!.AsObject()).ToList();

        Assert.Equal(4, cells.Count);
        string Of(string quality, string size) => Counts(cells.Single(item => item["quality"]!.GetValue<string>() == quality && item["size"]!.GetValue<string>() == size)["cell"]!.AsObject());
        Assert.Equal("2,0,2,0,0|passed=2", Of("complete", "few"));
        Assert.Equal("0,0,0,0,0|", Of("complete", "many"));
        Assert.Equal("0,0,0,0,0|", Of("degraded", "few"));
        // A execução degradada que falhou não tem grafo: está nas tabelas de um eixo, não nesta.
        Assert.Equal("2,0,2,0,0|passed=1,below_minimum=1", Of("degraded", "many"));
    }

    [Fact]
    public void Cada_tipo_usa_a_regua_da_sua_fonte_e_o_tipo_sem_veredito_nao_inventa_um()
    {
        Run("000000000001", RunKinds.Apply, RunStates.Completed, TimeSpan.FromMinutes(1),
            journal => journal.Review = new JournalReview { Verdict = ReviewVerdicts.Rejected, Blocking = 1 });
        Run("000000000002", RunKinds.Apply, RunStates.Completed, TimeSpan.FromMinutes(2),
            journal => journal.Review = new JournalReview { Verdict = ReviewVerdicts.Approved });
        Run("000000000003", RunKinds.Investigation, RunStates.Completed, TimeSpan.FromMinutes(3));
        Deliver("run-000000000001", TimeSpan.FromSeconds(30), [Source("a", ContextFreshness.Fresh)]);
        Deliver("run-000000000002", TimeSpan.FromMinutes(1), [Source("a", ContextFreshness.Fresh)]);
        Deliver("run-000000000003", TimeSpan.FromMinutes(2), [Source("a", ContextFreshness.Fresh)]);

        var apply = Breakdown(RunKinds.Apply);
        var investigation = Breakdown(RunKinds.Investigation);

        Assert.Equal("code_review", apply["verdictSource"]!.GetValue<string>());
        Assert.Equal("2,2,0,0,0|approved=1,rejected=1", Counts(Cell(apply, "byQuality", "quality", "complete")));
        // Só o workflow grava o grafo do impacto: em apply todas caem em "sem dado".
        Assert.Equal("2,2,0,0,0|approved=1,rejected=1", Counts(Cell(apply, "bySize", "size", "unknown", "withContext")));
        Assert.Null(investigation["verdictSource"]);
        Assert.Equal("1,1,0,0,0|", Counts(Cell(investigation, "byQuality", "quality", "complete")));
    }

    [Fact]
    public void Execucao_em_aberto_conta_como_aberta_e_nao_entra_no_veredito()
    {
        Run("000000000001", RunKinds.Workflow, RunStates.Running, TimeSpan.FromMinutes(1), Judged("passed", files: 2));
        Deliver("run-000000000001", TimeSpan.FromSeconds(30), [Source("a", ContextFreshness.Fresh)]);

        Assert.Equal("1,0,0,0,1|", Counts(Cell(Breakdown(RunKinds.Workflow), "byQuality", "quality", "complete")));
    }

    [Fact]
    public void Diz_quantas_entregas_leu_e_o_limite_do_registro()
    {
        SeedWorkflows();

        var breakdown = Effect()["breakdown"]!;

        Assert.Equal(7, breakdown["deliveriesRead"]!.GetValue<int>());
        Assert.Equal(ContextDeliveryRetention.Keep, breakdown["retentionLimit"]!.GetValue<int>());
    }

    [Fact]
    public void Sem_entrega_o_detalhamento_vem_vazio()
    {
        Run("000000000001", RunKinds.Workflow, RunStates.Completed, TimeSpan.FromMinutes(1));

        var breakdown = Effect()["breakdown"]!;

        Assert.Equal(0, breakdown["deliveriesRead"]!.GetValue<int>());
        Assert.Empty(breakdown["kinds"]!.AsArray());
    }

    [Fact]
    public void Fixture_do_detalhamento_gerada_pelo_motor()
    {
        SeedWorkflows();
        Run("0000000000b1", RunKinds.Apply, RunStates.Completed, TimeSpan.FromMinutes(10),
            journal => journal.Review = new JournalReview { Verdict = ReviewVerdicts.ApprovedWithWarnings });
        Deliver("run-0000000000b1", TimeSpan.FromMinutes(6), [Source("a", ContextFreshness.Fresh)]);

        Golden("context-deliveries-effect-breakdown.json", Effect());
    }

    [Fact]
    public void Projeto_nao_autorizado_nao_le()
    {
        var response = Call("context.deliveries.effect", new JsonObject { ["projectId"] = "p-ffffffffffff" });

        Assert.NotNull(response["error"]);
    }

    [Fact]
    public void Fixture_gerada_pelo_motor()
    {
        Run("000000000001", RunKinds.Workflow, RunStates.Completed, TimeSpan.FromMinutes(1));
        Run("000000000002", RunKinds.Workflow, RunStates.Failed, TimeSpan.FromMinutes(2));
        Run("000000000003", RunKinds.Workflow, RunStates.Completed, TimeSpan.FromMinutes(3));
        Deliver("run-000000000001", TimeSpan.FromSeconds(30));
        Deliver("run-000000000002", TimeSpan.FromMinutes(1));

        Golden("context-deliveries-effect.json", Effect());
    }

    private void Golden(string name, JsonObject result)
    {
        var text = result.ToJsonString().Replace(_harness.ProjectId, "p-000000000001");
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
}
