using System.Diagnostics;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public class AiRuntimeRestartTests
{
    private sealed class KillsOnFirstEvent(LoopbackAiRuntime inner) : IAiRuntime
    {
        public int Kills { get; private set; }
        public bool Armed { get; set; } = true;

        public Task EnsureReadyAsync(CancellationToken ct) => inner.EnsureReadyAsync(ct);
        public string Probe() => inner.Probe();
        public Task<IReadOnlyDictionary<string, string>> IndexedHashesAsync(string projectId, string indexRoot, CancellationToken ct) =>
            inner.IndexedHashesAsync(projectId, indexRoot, ct);
        public Task CancelAsync(string runId, string? projectId = null, string? executionRoot = null) => inner.CancelAsync(runId, projectId, executionRoot);
        public Task ShutdownAsync() => inner.ShutdownAsync();
        public Task<WorkflowAck> ResumeAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct) => inner.ResumeAsync(request, onEvent, ct);

        public Task<WorkflowAck> StartAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct) =>
            inner.StartAsync(request, evt =>
            {
                onEvent(evt);
                if (!Armed || inner.ProcessId is not { } pid) return;
                Armed = false;
                Kills++;
                using var process = Process.GetProcessById(pid);
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }, ct);
    }

    private static (WorkflowService Service, KillsOnFirstEvent Runtime, LoopbackAiRuntime Loopback, string ProjectId, TempProject Project, FileRunStore Store) Build()
    {
        var project = TempProject.Dotnet();
        project.Write("docs/cobranca.md", "# Cobrança\n\nO módulo de cobrança recorrente fatura assinaturas todos os meses.\n");
        var authorizer = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem());
        var projectId = authorizer.Authorize(project.Root).Project!.ProjectId;
        var loopback = new LoopbackAiRuntime();
        var runtime = new KillsOnFirstEvent(loopback);
        var store = new FileRunStore(project.DataDir);
        var service = new WorkflowService(authorizer, runtime, new RunTracker(), new SystemClock(), store,
            new WorkflowContextBuilder(authorizer, runtime, new TestFilesFactory(), new SystemProcessRunner(), project.DataDir),
            actions: new ProjectActionExecutor(authorizer, new TestFilesFactory()));
        return (service, runtime, loopback, projectId, project, store);
    }

    private static RunJournal Journal(string runId, string kind, string state, string projectId = "p-0123456789ab") => new()
    {
        RunId = runId,
        ProjectId = projectId,
        Kind = kind,
        State = state,
        StartedAt = new DateTimeOffset(2026, 11, 5, 12, 0, 0, TimeSpan.Zero)
    };

    [Fact]
    public void Execucao_que_a_queda_deixou_em_andamento_vira_falha_e_so_ela()
    {
        using var project = new TempProject();
        var store = new FileRunStore(project.DataDir);
        store.SaveJournal(Journal("run-aaaaaaaaaaaa", WorkflowService.Kind, RunStates.Running));
        store.SaveJournal(Journal("run-bbbbbbbbbbbb", WorkflowService.Kind, RunStates.AwaitingApproval));
        store.SaveJournal(Journal("run-cccccccccccc", WorkflowService.Kind, RunStates.CompletedWithLimitations));
        store.SaveJournal(Journal("run-dddddddddddd", RunKinds.Apply, RunStates.Running));
        store.SaveJournal(Journal("run-eeeeeeeeeeee", WorkflowService.Kind, RunStates.Running, projectId: "p-ba9876543210"));
        Directory.CreateDirectory(Path.Combine(project.DataDir, "projects", "pasta com espaço"));
        var clock = new SystemClock();

        Assert.Equal(2, WorkflowRecovery.MarkInterrupted(store, clock));

        var interrupted = store.LoadJournal("p-0123456789ab", "run-aaaaaaaaaaaa")!;
        Assert.Equal(RunStates.Failed, interrupted.State);
        Assert.Equal(WorkflowRecovery.EngineRestarted, interrupted.Error);
        Assert.NotNull(interrupted.FinishedAt);
        Assert.Equal(RunStates.Failed, store.LoadJournal("p-ba9876543210", "run-eeeeeeeeeeee")!.State);

        // A pausa de aprovação continua retomável, a concluída segue concluída e a aplicação do harness não é desta rotina.
        Assert.Equal(RunStates.AwaitingApproval, store.LoadJournal("p-0123456789ab", "run-bbbbbbbbbbbb")!.State);
        Assert.Equal(RunStates.CompletedWithLimitations, store.LoadJournal("p-0123456789ab", "run-cccccccccccc")!.State);
        Assert.Equal(RunStates.Running, store.LoadJournal("p-0123456789ab", "run-dddddddddddd")!.State);

        // Uma segunda varredura não encontra mais nada.
        Assert.Equal(0, WorkflowRecovery.MarkInterrupted(store, clock));
    }

    private sealed class RefusesToSave(IRunStore inner, string runId) : IRunStore
    {
        public void SaveJournal(RunJournal journal)
        {
            if (journal.RunId == runId) throw new UnauthorizedAccessException("Arquivo somente leitura.");
            inner.SaveJournal(journal);
        }

        public RunJournal? LoadJournal(string projectId, string id) => inner.LoadJournal(projectId, id);
        public IReadOnlyList<RunJournal> ListJournals(string projectId) => inner.ListJournals(projectId);
        public IReadOnlyList<string> ListProjectIds() => inner.ListProjectIds();
        public IReadOnlyList<string> ListRunIds(string projectId) => inner.ListRunIds(projectId);
        public void SaveBackup(string projectId, string id, string relativePath, byte[] content) => inner.SaveBackup(projectId, id, relativePath, content);
        public byte[]? LoadBackup(string projectId, string id, string relativePath) => inner.LoadBackup(projectId, id, relativePath);
        public void AppendEvent(string projectId, string id, JsonObject evt) => inner.AppendEvent(projectId, id, evt);
        public IReadOnlyList<JsonObject> LoadEvents(string projectId, string id) => inner.LoadEvents(projectId, id);
    }

    [Fact]
    public void Diario_travado_fica_de_fora_da_varredura_e_os_outros_sao_marcados()
    {
        using var project = new TempProject();
        var store = new FileRunStore(project.DataDir);
        store.SaveJournal(Journal("run-aaaaaaaaaaaa", WorkflowService.Kind, RunStates.Running));
        store.SaveJournal(Journal("run-bbbbbbbbbbbb", WorkflowService.Kind, RunStates.Running));
        store.SaveJournal(Journal("run-cccccccccccc", WorkflowService.Kind, RunStates.Running, projectId: "p-ba9876543210"));
        Directory.CreateDirectory(Path.Combine(project.DataDir, "projects", "p-0123456789ab", "runs", "pasta com espaço"));
        var locked = Path.Combine(project.DataDir, "projects", "p-0123456789ab", "runs", "run-aaaaaaaaaaaa", "journal.json");
        var skipped = new List<string>();

        int count;
        using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            count = WorkflowRecovery.MarkInterrupted(store, new SystemClock(), skipped.Add);

        Assert.Equal(2, count);
        Assert.Contains("run-aaaaaaaaaaaa", Assert.Single(skipped), StringComparison.Ordinal);
        Assert.Equal(RunStates.Running, store.LoadJournal("p-0123456789ab", "run-aaaaaaaaaaaa")!.State);
        Assert.Equal(RunStates.Failed, store.LoadJournal("p-0123456789ab", "run-bbbbbbbbbbbb")!.State);
        Assert.Equal(RunStates.Failed, store.LoadJournal("p-ba9876543210", "run-cccccccccccc")!.State);
    }

    [Fact]
    public void Diario_que_nao_aceita_gravacao_fica_de_fora_da_varredura_e_os_outros_sao_marcados()
    {
        using var project = new TempProject();
        var files = new FileRunStore(project.DataDir);
        files.SaveJournal(Journal("run-aaaaaaaaaaaa", WorkflowService.Kind, RunStates.Running));
        files.SaveJournal(Journal("run-bbbbbbbbbbbb", WorkflowService.Kind, RunStates.Running));
        var skipped = new List<string>();

        var count = WorkflowRecovery.MarkInterrupted(new RefusesToSave(files, "run-aaaaaaaaaaaa"), new SystemClock(), skipped.Add);

        Assert.Equal(1, count);
        Assert.Contains("run-aaaaaaaaaaaa", Assert.Single(skipped), StringComparison.Ordinal);
        Assert.Equal(RunStates.Running, files.LoadJournal("p-0123456789ab", "run-aaaaaaaaaaaa")!.State);
        Assert.Equal(RunStates.Failed, files.LoadJournal("p-0123456789ab", "run-bbbbbbbbbbbb")!.State);
    }

    [Fact]
    public void Execucao_interrompida_e_marcada_com_acoes_pendentes_nao_deixa_acao_aprovada()
    {
        using var project = new TempProject();
        var store = new FileRunStore(project.DataDir);
        var journal = Journal("run-aaaaaaaaaaaa", WorkflowService.Kind, RunStates.Running);
        journal.Actions.Add(new JournalAction { Id = "act-decisao-impacto", Kind = "file.write", Status = JournalAction.Approved });
        store.SaveJournal(journal);

        WorkflowRecovery.MarkInterrupted(store, new SystemClock());

        Assert.DoesNotContain(store.LoadJournal("p-0123456789ab", "run-aaaaaaaaaaaa")!.Actions, a => a.Status == JournalAction.Approved);
    }

    [Fact]
    public async Task Execucao_pausada_grava_as_dependencias_do_impacto_no_diario_e_o_retrato_do_disco_as_devolve()
    {
        var (service, runtime, loopback, projectId, project, store) = Build();
        using var _ = project;
        runtime.Armed = false;
        project.Write("src/Loja/Frete/Tabela.cs", "namespace Loja.Frete;\n\npublic class Tabela\n{\n    public int Padrao => 1;\n}\n");
        project.Write("src/Loja/Pedidos/Fechamento.cs",
            "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class Fechamento\n{\n    public int Total() => new Tabela().Padrao;\n}\n");
        try
        {
            var input = new JsonObject { ["goal"] = "Fechamento Tabela", ["impact"] = true, ["requiresApproval"] = true };

            var run = await service.StartAsync(projectId, input, CancellationToken.None);
            for (var i = 0; i < 400 && run.State != RunStates.AwaitingApproval; i++) await Task.Delay(25);
            Assert.Equal(RunStates.AwaitingApproval, run.State);

            // Gravado antes da pausa: o diário já tem o que o mapa registrava, mesmo se o app fechar agora.
            var journal = store.LoadJournal(projectId, run.RunId)!;
            Assert.NotNull(journal.DependencyGraph);
            var restored = StoredRunSnapshot.Of(journal, store.LoadEvents(projectId, run.RunId), null)["result"]!["dependencyGraph"]!;
            var fechamento = restored["files"]!.AsArray().Single(item => item!["file"]!.GetValue<string>() == "src/Loja/Pedidos/Fechamento.cs")!;
            Assert.Equal("read", fechamento["state"]!.GetValue<string>());
            Assert.Equal("src/Loja/Frete/Tabela.cs", fechamento["dependencies"]!["items"]![0]!["file"]!.GetValue<string>());

            await service.ResumeAsync(projectId, run.RunId);
            await run.Completion!;
            Assert.NotNull(run.Result!["dependencyGraph"]);
            Assert.NotNull(store.LoadJournal(projectId, run.RunId)!.DependencyGraph);
        }
        finally
        {
            await runtime.ShutdownAsync();
        }
    }

    [Fact]
    public void Diario_sem_o_campo_segue_funcionando_e_o_grafo_adulterado_no_disco_nao_volta()
    {
        using var project = new TempProject();
        var store = new FileRunStore(project.DataDir);
        var journal = Journal("run-aaaaaaaaaaaa", WorkflowService.Kind, RunStates.CompletedWithLimitations);
        store.SaveJournal(journal);
        var path = Path.Combine(project.DataDir, "projects", "p-0123456789ab", "runs", "run-aaaaaaaaaaaa", "journal.json");
        Assert.DoesNotContain("dependencyGraph", File.ReadAllText(path));
        var events = new List<JsonObject>
        {
            new() { ["seq"] = 0, ["type"] = "context.retrieved", ["data"] = new JsonObject
            {
                ["documentId"] = "src/A.cs", ["chunkId"] = "src/A.cs#1", ["filePath"] = "src/A.cs", ["hash"] = new string('a', 64), ["score"] = 1.0
            } }
        };

        Assert.Null(StoredRunSnapshot.Of(store.LoadJournal("p-0123456789ab", "run-aaaaaaaaaaaa")!, events, null)["result"]!["dependencyGraph"]);

        journal.DependencyGraph = new JsonObject
        {
            ["schema"] = "engineering.impact.graph.v1", ["source"] = "index", ["indexComplete"] = true, ["readAt"] = "2026-11-02T19:00:00.000+00:00",
            ["files"] = new JsonArray(
                Entry("src/A.cs", "read", "src/B.cs"),
                Entry("../fora.cs", "read", "src/B.cs"),
                Entry("src/NaoCitado.cs", "read", "src/B.cs"))
        };
        store.SaveJournal(journal);

        var graph = StoredRunSnapshot.Of(store.LoadJournal("p-0123456789ab", "run-aaaaaaaaaaaa")!, events, null)["result"]!["dependencyGraph"]!;
        Assert.Equal(["src/A.cs"], graph["files"]!.AsArray().Select(item => item!["file"]!.GetValue<string>()));
    }

    private static JsonObject Entry(string file, string state, string dependency) => new()
    {
        ["file"] = file, ["state"] = state, ["indexedAt"] = "2026-11-02T18:59:00.000+00:00",
        ["dependents"] = new JsonObject { ["total"] = 0, ["cut"] = false, ["items"] = new JsonArray() },
        ["dependencies"] = new JsonObject { ["total"] = 1, ["items"] = new JsonArray(new JsonObject { ["file"] = dependency, ["kind"] = "uses" }) }
    };

    [Fact]
    public async Task O_motor_diz_ao_python_quem_ele_e_para_o_python_nao_ficar_orfao()
    {
        using var project = new TempProject();
        var recorded = Path.Combine(project.DataDir, "argv.txt");
        var script = Path.Combine(project.DataDir, "server.py");
        // Grava como foi chamado e sai, o que basta para o motor desistir sem esperar a saúde.
        File.WriteAllText(script, $"import sys\nopen({System.Text.Json.JsonSerializer.Serialize(recorded)}, 'w').write(' '.join(sys.argv[1:]))\n");
        var python = PythonRuntimeLayout.Candidates(AppContext.BaseDirectory, null, null, Environment.GetEnvironmentVariable("PATH")).First();
        var runtime = new LoopbackAiRuntime(scriptPath: script, pythonPath: python);
        try
        {
            await Assert.ThrowsAsync<EngineException>(() => runtime.EnsureReadyAsync(CancellationToken.None));
        }
        finally
        {
            await runtime.ShutdownAsync();
        }

        Assert.Contains($"--parent-pid {Environment.ProcessId}", File.ReadAllText(recorded));
    }

    [Fact]
    public async Task Python_que_cai_no_meio_da_execucao_falha_com_clareza_e_a_proxima_sobe_outro_processo()
    {
        var (service, runtime, loopback, projectId, project, store) = Build();
        using var _ = project;
        try
        {
            var before = project.Fingerprint();
            var input = new JsonObject { ["goal"] = "avaliar o módulo de cobrança recorrente", ["impact"] = true, ["requiresApproval"] = true };

            var run = await service.StartAsync(projectId, input, CancellationToken.None);
            await run.Completion!;

            Assert.Equal(1, runtime.Kills);
            Assert.Equal(RunStates.Failed, run.State);
            Assert.Equal("AI_RUNTIME_UNAVAILABLE", run.Result!["error"]!["code"]!.GetValue<string>());
            var journal = store.LoadJournal(projectId, run.RunId)!;
            Assert.Equal(RunStates.Failed, journal.State);
            Assert.Equal("AI_RUNTIME_UNAVAILABLE", journal.Error);
            Assert.NotNull(journal.FinishedAt);
            Assert.DoesNotContain(journal.Actions, a => a.Status == JournalAction.Approved);
            Assert.Equal(before, project.Fingerprint());
            Assert.False(loopback.IsRunning);

            // A pessoa tenta de novo: o motor sobe um Python novo e a execução segue até a pausa de aprovação.
            var again = await service.StartAsync(projectId, input, CancellationToken.None);
            for (var i = 0; i < 400 && again.State != RunStates.AwaitingApproval; i++) await Task.Delay(25);
            Assert.Equal(RunStates.AwaitingApproval, again.State);
            Assert.True(loopback.IsRunning);
            await service.ResumeAsync(projectId, again.RunId);
            await again.Completion!;
            Assert.Equal(RunStates.CompletedWithLimitations, again.State);
        }
        finally
        {
            await runtime.ShutdownAsync();
        }
    }
}
