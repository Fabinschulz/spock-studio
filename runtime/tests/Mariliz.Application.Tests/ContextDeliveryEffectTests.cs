using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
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

    private void Run(string suffix, string kind, string state, TimeSpan after)
    {
        _runs.SaveJournal(new RunJournal { RunId = $"run-{suffix}", ProjectId = _harness.ProjectId, Kind = kind, State = state, StartedAt = _start + after });
    }

    private void Deliver(string? runId, TimeSpan after)
    {
        var at = _start + after;
        var package = new ContextPackage(_harness.ProjectId, null, ContextIntents.Development, 6000, 900, "o200k_base", "v-1234abcd", at.AddSeconds(-5), [], [], [], "texto", null);
        _deliveries.Append(ContextDeliveryRecord.Of(package, new ContextDestination(ContextChannels.Handoff), ContextConsumer.App, null, at, false) with { RunId = runId });
    }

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
