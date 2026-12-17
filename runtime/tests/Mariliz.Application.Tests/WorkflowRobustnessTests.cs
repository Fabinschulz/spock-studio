using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public class WorkflowRobustnessTests
{
    [Fact]
    public async Task Aprovacao_mais_lenta_que_o_prazo_do_runtime_ainda_conclui()
    {
        using var project = TempProject.Dotnet();
        // O prazo cobre a retomada inteira (estado em disco e eventos), não só o runtime falso: com 150 ms ele estourava
        // quando a suíte rodava em paralelo. A espera da aprovação segue o dobro do prazo, que é o que o teste prova.
        var (workflows, projectId, _) = Build(project, new PausingRuntime(), TimeSpan.FromSeconds(1));

        var run = await workflows.StartAsync(projectId, new JsonObject { ["goal"] = "x", ["requiresApproval"] = true }, CancellationToken.None);
        await WaitUntil(() => run.State == RunStates.AwaitingApproval);
        await Task.Delay(TimeSpan.FromSeconds(2));
        await workflows.ResumeAsync(projectId, run.RunId);
        await run.Completion!;

        Assert.Equal(RunStates.CompletedWithLimitations, run.State);
    }

    [Fact]
    public async Task O_Boot_de_origem_fica_no_diario_da_execucao_e_nao_vai_ao_runtime_de_IA()
    {
        using var project = TempProject.Dotnet();
        var (workflows, projectId, _) = Build(project, new PausingRuntime(), TimeSpan.FromSeconds(5));

        var run = await workflows.StartAsync(projectId, new JsonObject { ["goal"] = "x", ["requiresApproval"] = true, ["bootId"] = "boot-0123456789ab" }, CancellationToken.None);
        await WaitUntil(() => run.State == RunStates.AwaitingApproval);

        Assert.Equal("boot-0123456789ab", new FileRunStore(project.DataDir).LoadJournal(projectId, run.RunId)!.BootId);
        Assert.False(WorkflowInput.Parse(new JsonObject { ["goal"] = "x", ["bootId"] = "boot-0123456789ab" }).ContainsKey("bootId"));
        await workflows.ResumeAsync(projectId, run.RunId);
        await run.Completion!;
    }

    private static (WorkflowService, string, FileBootStore) BuildWithBoots(TempProject project)
    {
        var authorizer = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem());
        var projectId = authorizer.Authorize(project.Root).Project!.ProjectId;
        var boots = new FileBootStore(project.DataDir);
        var workflows = new WorkflowService(authorizer, new PausingRuntime(), new RunTracker(), new SystemClock(), new FileRunStore(project.DataDir),
            WorkflowContextBuilder.WithoutProject, boots: boots) { Deadline = TimeSpan.FromSeconds(5) };
        return (workflows, projectId, boots);
    }

    [Fact]
    public async Task O_Boot_guarda_de_volta_a_execucao_que_nasceu_dele_sem_duplicar_nem_passar_do_teto()
    {
        using var project = TempProject.Dotnet();
        var (workflows, projectId, boots) = BuildWithBoots(project);
        boots.Save(new BootRecord { Id = "boot-0123456789ab", ProjectId = projectId, State = BootStates.Completed, Version = 3 });

        var run = await workflows.StartAsync(projectId, new JsonObject { ["goal"] = "x", ["requiresApproval"] = true, ["bootId"] = "boot-0123456789ab" }, CancellationToken.None);
        await WaitUntil(() => run.State == RunStates.AwaitingApproval);

        var linked = boots.Find(projectId, "boot-0123456789ab")!;
        Assert.Equal([run.RunId], linked.RunIds);
        Assert.Equal(4, linked.Version);
        await workflows.ResumeAsync(projectId, run.RunId);
        await run.Completion!;

        // A retomada da mesma execução não regrava o vínculo.
        Assert.Equal([run.RunId], boots.Find(projectId, "boot-0123456789ab")!.RunIds);

        linked.RunIds = [.. Enumerable.Range(0, BootRecord.MaxRunIds).Select(i => $"run-{i:000000000000}")];
        boots.Save(linked);
        var extra = await workflows.StartAsync(projectId, new JsonObject { ["goal"] = "x", ["requiresApproval"] = true, ["bootId"] = "boot-0123456789ab" }, CancellationToken.None);
        await WaitUntil(() => extra.State == RunStates.AwaitingApproval);
        Assert.DoesNotContain(extra.RunId, boots.Find(projectId, "boot-0123456789ab")!.RunIds!);
        await workflows.ResumeAsync(projectId, extra.RunId);
        await extra.Completion!;
    }

    [Fact]
    public async Task Boot_que_nao_existe_mais_nao_impede_a_execucao_nem_e_recriado()
    {
        using var project = TempProject.Dotnet();
        var (workflows, projectId, boots) = BuildWithBoots(project);

        var run = await workflows.StartAsync(projectId, new JsonObject { ["goal"] = "x", ["requiresApproval"] = true, ["bootId"] = "boot-ffffffffffff" }, CancellationToken.None);
        await WaitUntil(() => run.State == RunStates.AwaitingApproval);

        Assert.Null(boots.Find(projectId, "boot-ffffffffffff"));
        Assert.Equal("boot-ffffffffffff", new FileRunStore(project.DataDir).LoadJournal(projectId, run.RunId)!.BootId);
        await workflows.ResumeAsync(projectId, run.RunId);
        await run.Completion!;
    }

    [Fact]
    public async Task Execucao_sem_Boot_de_origem_fica_sem_o_campo_e_um_id_invalido_e_recusado_sem_gravar_nada()
    {
        using var project = TempProject.Dotnet();
        var (workflows, projectId, _) = Build(project, new PausingRuntime(), TimeSpan.FromSeconds(5));

        var run = await workflows.StartAsync(projectId, new JsonObject { ["goal"] = "x", ["requiresApproval"] = true }, CancellationToken.None);
        await WaitUntil(() => run.State == RunStates.AwaitingApproval);
        Assert.Null(new FileRunStore(project.DataDir).LoadJournal(projectId, run.RunId)!.BootId);
        await workflows.ResumeAsync(projectId, run.RunId);
        await run.Completion!;

        foreach (var invalid in new JsonNode?[] { "boot-xyz", "../boot-0123456789ab", 7 })
        {
            var refused = await Assert.ThrowsAsync<EngineException>(() =>
                workflows.StartAsync(projectId, new JsonObject { ["goal"] = "x", ["bootId"] = invalid }, CancellationToken.None));
            Assert.Equal("INVALID_PARAMS", refused.Code);
        }
        Assert.Single(new FileRunStore(project.DataDir).ListJournals(projectId));
    }

    [Fact]
    public async Task Retomada_disparada_pelo_proprio_evento_de_aprovacao_encontra_a_aprovacao()
    {
        using var project = TempProject.Dotnet();
        WorkflowService? workflows = null;
        string projectId = "";
        Exception? refused = null;
        var tracker = new RunTracker((runId, _, type, _, _) =>
        {
            if (type != "approval.required") return;
            try { workflows!.ResumeAsync(projectId, runId).GetAwaiter().GetResult(); }
            catch (Exception ex) { refused = ex; }
        });
        (workflows, projectId) = Build(project, new PausingRuntime(), tracker);

        var run = await workflows.StartAsync(projectId, new JsonObject { ["goal"] = "x", ["requiresApproval"] = true }, CancellationToken.None);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Null(refused);
        Assert.Equal(RunStates.CompletedWithLimitations, run.State);
    }

    [Theory]
    [InlineData("json", "AI_RUNTIME_INVALID_RESPONSE")]
    [InlineData("argument", "WORKFLOW_FAILED")]
    [InlineData("io", "WORKFLOW_FAILED")]
    [InlineData("invalid-operation", "WORKFLOW_FAILED")]
    public async Task Erro_imprevisto_do_runtime_termina_a_execucao_e_libera_o_projeto(string failure, string code)
    {
        using var project = TempProject.Dotnet();
        var (workflows, projectId, tracker) = Build(project, new FailingRuntime(failure), TimeSpan.FromSeconds(5));

        var run = await workflows.StartAsync(projectId, new JsonObject { ["goal"] = "x" }, CancellationToken.None);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(RunStates.Failed, run.State);
        Assert.Equal(code, run.Result!["error"]!["code"]!.GetValue<string>());
        Assert.DoesNotContain("segredo", run.Result.ToJsonString());
        Assert.True(tracker.TryStart(projectId, WorkflowService.Kind, out _));
    }

    [Fact]
    public async Task Guarda_da_execucao_conclui_como_falha_o_que_escapar_do_servico()
    {
        var run = new RunHandle("run-1", "p-1", "validate", (_, _, _, _, _) => { });
        run.Start(() => throw new IOException("C:/segredo/caminho"));
        await run.Completion!;

        Assert.Equal(RunStates.Failed, run.State);
        Assert.Equal("INTERNAL_ERROR", run.Result!["error"]!["code"]!.GetValue<string>());
        Assert.DoesNotContain("segredo", run.Result.ToJsonString());
    }

    private static (WorkflowService, string, RunTracker) Build(TempProject project, IAiRuntime runtime, TimeSpan deadline)
    {
        var tracker = new RunTracker();
        var (workflows, projectId) = Build(project, runtime, tracker, deadline);
        return (workflows, projectId, tracker);
    }

    private static (WorkflowService, string) Build(TempProject project, IAiRuntime runtime, RunTracker tracker, TimeSpan? deadline = null)
    {
        var authorizer = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem());
        var projectId = authorizer.Authorize(project.Root).Project!.ProjectId;
        var workflows = new WorkflowService(authorizer, runtime, tracker, new SystemClock(), new FileRunStore(project.DataDir), WorkflowContextBuilder.WithoutProject)
        {
            Deadline = deadline ?? TimeSpan.FromSeconds(5)
        };
        return (workflows, projectId);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException();
            await Task.Delay(20);
        }
    }

    private static WorkflowAck Ack(JsonObject request, AckStatus status, string? interruptId = null) => new(
        WorkflowService.WorkflowId, request["runId"]!.GetValue<string>(), request["projectId"]!.GetValue<string>(),
        request["executionId"]!.GetValue<string>(), status,
        new JsonObject { ["summary"] = "", ["stacks"] = new JsonArray(), ["evidence"] = new JsonArray() }, [], [], interruptId);

    // Respeita o cancelamento como o runtime real.
    private sealed class PausingRuntime : FakeRuntime
    {
        public override Task<WorkflowAck> StartAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct) =>
            Task.FromResult(Ack(request, AckStatus.Interrupted, "int-0123456789ab"));

        public override async Task<WorkflowAck> ResumeAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct)
        {
            await Task.Delay(10, ct);
            return Ack(request, AckStatus.Completed);
        }
    }

    private sealed class FailingRuntime(string failure) : FakeRuntime
    {
        public override Task<WorkflowAck> StartAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct) =>
            failure switch
            {
                "json" => throw new JsonException("linha quebrada com C:/segredo"),
                "io" => throw new IOException("C:/segredo/disco"),
                "invalid-operation" => throw new InvalidOperationException("C:/segredo/estado"),
                _ => throw new ArgumentException("C:/segredo/caminho")
            };
    }

    private abstract class FakeRuntime : IAiRuntime
    {
        public Task EnsureReadyAsync(CancellationToken ct) => Task.CompletedTask;
        public string Probe() => "ready";
        public Task<IReadOnlyDictionary<string, string>> IndexedHashesAsync(string projectId, string indexRoot, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
        public Task CancelAsync(string runId, string? projectId = null, string? executionRoot = null) => Task.CompletedTask;
        public Task ShutdownAsync() => Task.CompletedTask;
        public abstract Task<WorkflowAck> StartAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct);
        public virtual Task<WorkflowAck> ResumeAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
