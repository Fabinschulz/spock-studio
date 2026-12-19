using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// Depois de reiniciar o app o motor chega sem nenhuma execução na memória: a tela de Execução pede run.snapshot e o diário e
// os eventos em disco precisam bastar para ela abrir.
public class RunSnapshotFromDiskTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 18, 13, 14, 41, TimeSpan.Zero);
    private static readonly string Hash = new('a', 64);

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly TempProject _other = TempProject.Dotnet();
    private readonly FileRunStore _store;
    private readonly EngineSession _session;

    private readonly string _projectId;
    private readonly string _otherId;

    public RunSnapshotFromDiskTests()
    {
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem());
        _projectId = workspace.Authorize(_project.Root).Project!.ProjectId;
        _otherId = workspace.Authorize(_other.Root).Project!.ProjectId;
        _store = new FileRunStore(_project.DataDir);
        // Um motor novo: o rastreador começa vazio, como depois de um reinício.
        var tracker = new RunTracker();
        _session = new EngineSession("test", workspace: workspace, tracker: tracker,
            runs: new RunQueries(tracker, _store, new RunCatalog(_store, workspace, tracker), new TestFilesFactory(), workspace));
    }

    public void Dispose()
    {
        _project.Dispose();
        _other.Dispose();
    }

    private JsonObject Call(JsonObject parameters) =>
        _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = "run.snapshot", ["params"] = parameters }.ToJsonString()).Response;

    private JsonObject Snapshot(string runId, int? sinceSeq = null, string? projectId = null)
    {
        var parameters = new JsonObject { ["runId"] = runId };
        if (sinceSeq is { } since) parameters["sinceSeq"] = since;
        if (projectId is not null) parameters["projectId"] = projectId;
        return Call(parameters)["result"]!.AsObject();
    }

    private static string ErrorCode(JsonObject response) => response["error"]!["code"]!.GetValue<string>();

    private RunJournal Save(string runId, string state, string kind = RunKinds.Workflow, string? projectId = null, Action<RunJournal>? shape = null)
    {
        var journal = new RunJournal
        {
            RunId = runId,
            ProjectId = projectId ?? _projectId,
            Kind = kind,
            State = state,
            StartedAt = Start,
            FinishedAt = RunStates.IsTerminal(state) ? Start.AddSeconds(3) : null
        };
        shape?.Invoke(journal);
        _store.SaveJournal(journal);
        return journal;
    }

    private void Event(string runId, int seq, string type, JsonObject data, string? projectId = null) =>
        _store.AppendEvent(projectId ?? _projectId, runId, new JsonObject
        {
            ["seq"] = seq,
            ["type"] = type,
            ["at"] = "2026-12-18T13:14:43.000Z",
            ["data"] = data
        });

    private void Retrieved(string runId, int seq, string chunk) =>
        Event(runId, seq, "context.retrieved", new JsonObject
        {
            ["documentId"] = "docs/guia.md",
            ["chunkId"] = chunk,
            ["filePath"] = "docs/guia.md",
            ["hash"] = Hash,
            ["score"] = 0.03
        });

    private void WorkflowHistory(string runId)
    {
        Event(runId, 0, "run.state", new JsonObject { ["state"] = "running", ["detail"] = "Iniciando a execução" });
        Event(runId, 1, "workflow.started", new JsonObject { ["workflowId"] = "engineering.request.v1" });
        Retrieved(runId, 2, "docs/guia.md#a");
        Retrieved(runId, 3, "docs/guia.md#b");
        Retrieved(runId, 4, "docs/guia.md#a");
        Event(runId, 5, "run.completed", new JsonObject { ["state"] = "completed_with_limitations", ["kind"] = "workflow" });
    }

    [Fact]
    public void Execucao_que_so_existe_em_disco_abre_sem_o_projeto_e_traz_estado_eventos_e_trechos()
    {
        Save("run-historica01", RunStates.CompletedWithLimitations);
        WorkflowHistory("run-historica01");

        var snapshot = Snapshot("run-historica01");

        Assert.Equal("completed_with_limitations", snapshot["state"]!.GetValue<string>());
        Assert.Equal(_projectId, snapshot["projectId"]!.GetValue<string>());
        Assert.Equal("workflow", snapshot["kind"]!.GetValue<string>());
        Assert.Equal(5, snapshot["lastSeq"]!.GetValue<int>());
        Assert.Equal([0, 1, 2, 3, 4, 5], snapshot["events"]!.AsArray().Select(e => e!["seq"]!.GetValue<int>()).ToArray());

        var result = snapshot["result"]!.AsObject();
        Assert.Equal("workflow", result["kind"]!.GetValue<string>());
        var evidence = result["evidence"]!.AsArray();
        // O mesmo trecho recuperado duas vezes aparece uma só; o texto não ficou em disco.
        Assert.Equal(["docs/guia.md#a", "docs/guia.md#b"], evidence.Select(e => e!["chunkId"]!.GetValue<string>()).ToArray());
        Assert.All(evidence, e => Assert.Equal("", e!["excerpt"]!.GetValue<string>()));
        Assert.Null(result["error"]);
    }

    [Fact]
    public void Evidencia_do_disco_diz_se_o_arquivo_ainda_e_o_que_o_indice_leu()
    {
        const string guide = "# Guia\nTexto do guia.\n";
        _project.Write("docs/guia.md", guide);
        Save("run-historica11", RunStates.Completed);
        Event("run-historica11", 0, "run.state", new JsonObject { ["state"] = "running" });
        EvidenceOf("run-historica11", 1, "docs/guia.md", Mariliz.Core.Text.Hashing.Sha256(guide));
        EvidenceOf("run-historica11", 2, "docs/editado.md", Hash);
        EvidenceOf("run-historica11", 3, "docs/apagado.md", Hash);
        EvidenceOf("run-historica11", 4, "@reference/guia.md", Hash);
        _project.Write("docs/editado.md", "outro texto\n");

        var states = Snapshot("run-historica11")["result"]!["evidence"]!.AsArray()
            .ToDictionary(item => item!["filePath"]!.GetValue<string>(), item => item!["freshness"]!.GetValue<string>());

        Assert.Equal("current", states["docs/guia.md"]);
        Assert.Equal("changed", states["docs/editado.md"]);
        Assert.Equal("missing", states["docs/apagado.md"]);
        Assert.Equal("unknown", states["@reference/guia.md"]);
    }

    [Fact]
    public void Execucao_sem_evidencia_ou_de_outro_tipo_nao_ganha_frescor()
    {
        Save("run-historica12", RunStates.Completed);
        Save("run-historica13", RunStates.Completed, RunKinds.Apply);

        Assert.Empty(Snapshot("run-historica12")["result"]!["evidence"]!.AsArray());
        Assert.Null(Snapshot("run-historica13")["result"]);
    }

    private void EvidenceOf(string runId, int seq, string path, string hash) =>
        Event(runId, seq, "context.retrieved", new JsonObject
        {
            ["documentId"] = path, ["chunkId"] = path + "#a", ["filePath"] = path, ["hash"] = hash, ["score"] = 0.03
        });

    [Fact]
    public void Com_sinceSeq_traz_so_os_eventos_depois_dele()
    {
        Save("run-historica02", RunStates.Completed);
        WorkflowHistory("run-historica02");

        var snapshot = Snapshot("run-historica02", sinceSeq: 3);

        Assert.Equal([4, 5], snapshot["events"]!.AsArray().Select(e => e!["seq"]!.GetValue<int>()).ToArray());
        Assert.Equal(5, snapshot["lastSeq"]!.GetValue<int>());
    }

    [Fact]
    public void Diario_sem_eventos_abre_com_historico_vazio()
    {
        Save("run-historica03", RunStates.Failed, shape: j => j.Error = "WORKFLOW_FAILED");

        var snapshot = Snapshot("run-historica03");

        Assert.Equal(-1, snapshot["lastSeq"]!.GetValue<int>());
        Assert.Empty(snapshot["events"]!.AsArray());
        Assert.Equal("WORKFLOW_FAILED", snapshot["result"]!["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void Linha_de_evento_cortada_por_uma_queda_nao_impede_abrir()
    {
        Save("run-historica04", RunStates.Completed);
        Event("run-historica04", 0, "run.state", new JsonObject { ["state"] = "running" });
        File.AppendAllText(Path.Combine(_project.DataDir, "projects", _projectId, "runs", "run-historica04", "events.jsonl"), "{\"seq\":1,\"type\":\"run.sta");

        var snapshot = Snapshot("run-historica04");

        Assert.Equal(0, snapshot["lastSeq"]!.GetValue<int>());
    }

    [Fact]
    public void Execucao_que_ficou_andando_quando_o_motor_caiu_nao_fica_em_andamento_para_sempre()
    {
        Save("run-historica05", RunStates.Running);

        Assert.Equal("requires_intervention", Snapshot("run-historica05")["state"]!.GetValue<string>());
    }

    [Fact]
    public void Execucao_aguardando_aprovacao_continua_aguardando()
    {
        Save("run-historica06", RunStates.AwaitingApproval);

        Assert.Equal("awaiting_approval", Snapshot("run-historica06")["state"]!.GetValue<string>());
    }

    [Fact]
    public void Reinicio_do_motor_aparece_com_o_motivo_e_o_uso_do_modelo_e_as_acoes_vem_do_diario()
    {
        Save("run-historica07", RunStates.Failed, shape: j =>
        {
            j.Error = WorkflowRecovery.EngineRestarted;
            j.ModelUsage = new JournalModelUsage { Calls = 2, InputTokens = 10, OutputTokens = 4 };
            j.Actions = [new JournalAction { Id = "act-1", Kind = "git.commit", Summary = "Registrar", Target = "feature/x", Status = JournalAction.Skipped }];
        });

        var result = Snapshot("run-historica07")["result"]!.AsObject();

        Assert.Equal(WorkflowRecovery.EngineRestarted, result["error"]!["code"]!.GetValue<string>());
        Assert.Contains("reiniciado", result["error"]!["message"]!.GetValue<string>());
        Assert.Equal(2, result["usage"]!["modelCalls"]!.GetValue<int>());
        Assert.Equal("act-1", result["actions"]![0]!["id"]!.GetValue<string>());
    }

    [Fact]
    public void Execucao_de_outro_tipo_abre_sem_resultado()
    {
        Save("run-historica08", RunStates.Completed, RunKinds.Apply);

        var snapshot = Snapshot("run-historica08");

        Assert.Equal("apply", snapshot["kind"]!.GetValue<string>());
        Assert.Null(snapshot["result"]);
    }

    [Fact]
    public void Execucao_de_outro_projeto_autorizado_e_achada_sem_o_projeto_e_recusada_com_o_projeto_errado()
    {
        Save("run-historica09", RunStates.Completed, projectId: _otherId);

        Assert.Equal(_otherId, Snapshot("run-historica09")["projectId"]!.GetValue<string>());
        Assert.Equal("RUN_NOT_FOUND", ErrorCode(Call(new JsonObject { ["runId"] = "run-historica09", ["projectId"] = _projectId })));
        Assert.Equal(_otherId, Snapshot("run-historica09", projectId: _otherId)["projectId"]!.GetValue<string>());
    }

    [Fact]
    public void Execucao_de_projeto_nao_autorizado_e_id_invalido_ou_inexistente_sao_nao_encontrados()
    {
        Save("run-historica10", RunStates.Completed, projectId: "p-esquecido0001");

        foreach (var runId in new[] { "run-historica10", "run-naoexiste01", "../fora" })
            Assert.Equal("RUN_NOT_FOUND", ErrorCode(Call(new JsonObject { ["runId"] = runId })));
    }
}
