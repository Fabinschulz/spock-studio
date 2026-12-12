using System.Net;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Network;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// A visualização ao vivo: um quadro da página depois de cada passo do navegador, só na memória do motor, só quando a pessoa pede.
public sealed class AssessmentLiveViewTests : IDisposable
{
    private const string Home = """
        { "contract": "quality.plan.v1", "scenarios": [ { "id": "home", "title": "Abrir o painel", "steps": [
            { "kind": "open", "path": "/" },
            { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Painel" } },
            { "kind": "console_clean" } ] } ] }
        """;

    // Bytes que não se parecem com texto: se aparecerem em algum arquivo da pasta de dados, o quadro foi gravado.
    private static readonly byte[] Marker = [0xFF, 0xD8, 0xFF, 0xE0, 0x4D, 0x41, 0x52, 0x4B, 0x45, 0x52, 0x2D, 0x51, 0x41, 0x2D, 0x39, 0x31, 0xFF, 0xD9];

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new();
    private readonly MemoryAudit _audit = new();
    private readonly FakeResolver _resolver = new();
    private readonly FakeBrowserDriver _driver = new();
    private readonly AssessmentSecrets _secrets;
    private readonly FileAssessmentStore _store;
    private readonly FileRunStore _runs;
    private readonly QualityAssessmentService _service;
    private readonly AssessmentExecutionService _execution;
    private readonly RunTracker _tracker = new();
    private readonly ExecutionPauseStore _pauses = new();
    private readonly string _projectId;

    public AssessmentLiveViewTests()
    {
        _secrets = new AssessmentSecrets(_clock);
        _store = new FileAssessmentStore(_project.DataDir);
        _runs = new FileRunStore(_project.DataDir);
        _projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;
        _resolver.Hosts["localhost"] = [IPAddress.Loopback];
        _service = new QualityAssessmentService(Workspace(), new GitRepositoryReader(new InterceptingRunner()), _store, new EnvironmentPolicy(_resolver),
            new EnvironmentChecker(new NetworkScopeGuard(_resolver), new FakeProbe(), _clock), _secrets, _clock, _audit);
        _execution = new AssessmentExecutionService(_service, _store, new ScenarioExecutor(_driver, new NetworkScopeGuard(_resolver), _store, _secrets, _clock),
            _tracker, _runs, _secrets, _clock, _audit, frames: new LiveFrameStore(_clock), pauses: _pauses);
        _driver.PageFactory = page => page.Frame = () => Marker;
    }

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private async Task<(string Id, StoredPlan Plan)> Prepare()
    {
        var id = (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, "http://localhost:3000", [], [], false), CancellationToken.None)).Assessment.Id;
        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(Home));
        Assert.True(submission.Accepted);
        return (id, submission.Stored!);
    }

    private async Task<ExecutionRecord> Run(string id, StoredPlan plan, bool liveView, string? viewport = null)
    {
        var run = _execution.Start(_projectId, id, plan.Hash, [], liveView: liveView, viewport: viewport);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        return _execution.GetExecution(_projectId, id)!;
    }

    [Fact]
    public async Task Sem_pedir_a_visualizacao_nenhum_quadro_e_tirado()
    {
        var (id, plan) = await Prepare();

        var execution = await Run(id, plan, liveView: false);

        Assert.Equal(ExecutionStates.Finished, execution.State);
        Assert.All(_driver.Pages, page => Assert.Equal(0, page.FramesTaken));
        Assert.Null(_execution.GetFrame(_projectId, id, null));
        Assert.DoesNotContain(execution.Limitations, limit => limit.Contains("visualização ao vivo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pedindo_a_visualizacao_sai_um_quadro_por_passo_e_o_ultimo_fica_na_memoria()
    {
        var (id, plan) = await Prepare();

        var execution = await Run(id, plan, liveView: true);

        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
        Assert.Equal(3, _driver.Pages.Sum(page => page.FramesTaken));
        var frame = _execution.GetFrame(_projectId, id, null);
        Assert.NotNull(frame);
        Assert.Equal(Marker, frame.Jpeg);
        Assert.Equal(("home", 0, 2, StepKinds.ConsoleClean), (frame.ScenarioId, frame.ScenarioIndex, frame.StepIndex, frame.StepKind));
        Assert.Contains(execution.Limitations, limit => limit.Contains("visualização ao vivo", StringComparison.Ordinal));
        Assert.Contains(_audit.Entries, entry => entry.Action == Audit.AuditActions.QualityAssessmentRunStarted && entry.Detail.Contains("\"liveView\":true", StringComparison.Ordinal));
    }

    [Fact]
    public async Task O_quadro_nunca_vai_para_o_disco_nem_para_o_diario_e_o_resultado_continua_so_texto()
    {
        var (id, plan) = await Prepare();

        var execution = await Run(id, plan, liveView: true);

        foreach (var file in Directory.EnumerateFiles(_project.DataDir, "*", SearchOption.AllDirectories))
            Assert.False(Contains(File.ReadAllBytes(file), Marker), $"o quadro foi gravado em {file}");
        Assert.All(execution.Scenarios.SelectMany(scenario => scenario.Evidence), item => Assert.Equal("snapshot", item.Kind));
        Assert.All(execution.Scenarios.SelectMany(scenario => scenario.Evidence), item => Assert.EndsWith(".txt", item.File, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Quem_pergunta_so_recebe_um_quadro_mais_novo_que_o_que_ja_tem()
    {
        var (id, plan) = await Prepare();
        await Run(id, plan, liveView: true);

        var frame = _execution.GetFrame(_projectId, id, null)!;

        Assert.Null(_execution.GetFrame(_projectId, id, frame.Seq));
        Assert.NotNull(_execution.GetFrame(_projectId, id, frame.Seq - 1));
    }

    [Fact]
    public async Task Um_quadro_que_nao_saiu_ou_deu_erro_nao_muda_o_resultado_do_cenario()
    {
        var (id, plan) = await Prepare();
        var calls = 0;
        _driver.PageFactory = page => page.Frame = () => ++calls == 1 ? null : throw new IOException("canal caiu");

        var execution = await Run(id, plan, liveView: true);

        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
        Assert.Equal(3, calls);
        Assert.Null(_execution.GetFrame(_projectId, id, null));
    }

    [Fact]
    public async Task Uma_imagem_grande_demais_e_descartada_sem_derrubar_o_passo()
    {
        var (id, plan) = await Prepare();
        _driver.PageFactory = page => page.Frame = () => new byte[LiveFrameStore.MaxFrameBytes + 1];

        var execution = await Run(id, plan, liveView: true);

        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
        Assert.Null(_execution.GetFrame(_projectId, id, null));
    }

    [Fact]
    public async Task Apagar_a_avaliacao_tira_o_quadro_da_memoria()
    {
        var (id, plan) = await Prepare();
        await Run(id, plan, liveView: true);
        Assert.NotNull(_execution.GetFrame(_projectId, id, null));

        _execution.Remove(_projectId, id);

        Assert.Throws<EngineException>(() => _execution.GetFrame(_projectId, id, null));
    }

    [Fact]
    public async Task Uma_execucao_sem_a_visualizacao_depois_de_uma_com_ela_nao_deixa_o_quadro_velho()
    {
        var (id, plan) = await Prepare();
        await Run(id, plan, liveView: true);

        await Run(id, plan, liveView: false);

        Assert.Null(_execution.GetFrame(_projectId, id, null));
    }

    private EngineSession Session() => new("test", workspace: Workspace(), qualityAssessment: _service, qualityExecution: _execution, tracker: _tracker,
        runs: new RunQueries(_tracker, _runs, new RunCatalog(_runs, Workspace(), _tracker, null)));

    private static JsonObject Call(EngineSession session, string method, JsonObject parameters) =>
        session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    [Fact]
    public async Task O_protocolo_pede_a_visualizacao_na_execucao_e_devolve_o_quadro_em_base64()
    {
        var session = Session();
        var (id, plan) = await Prepare();
        var target = new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id };

        var started = Call(session, ProtocolMethods.QualityAssessmentRun, new JsonObject
        {
            ["projectId"] = _projectId, ["assessmentId"] = id, ["planHash"] = plan.Hash, ["liveView"] = true
        });
        await _tracker.Find(started["result"]!["runId"]!.GetValue<string>())!.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        var first = Call(session, ProtocolMethods.QualityAssessmentFrame, target.DeepClone().AsObject());
        var frame = first["result"]!["frame"]!;
        var again = Call(session, ProtocolMethods.QualityAssessmentFrame, new JsonObject
        {
            ["projectId"] = _projectId, ["assessmentId"] = id, ["afterSeq"] = frame["seq"]!.GetValue<long>()
        });

        Assert.Equal("image/jpeg", frame["mime"]!.GetValue<string>());
        Assert.Equal(Marker, Convert.FromBase64String(frame["data"]!.GetValue<string>()));
        Assert.Equal(("home", 2), (frame["scenarioId"]!.GetValue<string>(), frame["stepIndex"]!.GetValue<int>()));
        Assert.Null(again["result"]!["frame"]);
        GoldenFixtures.Check("quality-assessment-frame", first["result"]!.AsObject());
    }

    [Fact]
    public async Task Pelo_protocolo_o_quadro_de_outro_projeto_nao_sai()
    {
        var session = Session();
        var (id, plan) = await Prepare();
        await Run(id, plan, liveView: true);

        var other = Call(session, ProtocolMethods.QualityAssessmentFrame, new JsonObject { ["projectId"] = "p-ffffffffffff", ["assessmentId"] = id });

        Assert.NotNull(other["error"]);
        Assert.Null(other["result"]);
    }

    [Fact]
    public async Task Os_quadros_saem_na_ordem_sem_pular_um_e_trazem_o_endereco_da_pagina()
    {
        var (id, plan) = await Prepare();
        await Run(id, plan, liveView: true);

        var first = _execution.GetFrame(_projectId, id, 0)!;
        var second = _execution.GetFrame(_projectId, id, first.Seq)!;
        var third = _execution.GetFrame(_projectId, id, second.Seq)!;

        Assert.Equal([0, 1, 2], [first.StepIndex, second.StepIndex, third.StepIndex]);
        Assert.Null(_execution.GetFrame(_projectId, id, third.Seq));
        Assert.Equal("http://localhost:3000/entrar", third.Url);
        Assert.Equal(third.Seq, _execution.GetFrame(_projectId, id, null)!.Seq);
    }

    [Fact]
    public async Task O_endereco_do_quadro_passa_pelo_redator_da_senha_de_teste()
    {
        var (id, plan) = await Prepare();
        _service.SetCredentials(_projectId, id, "tester", "s3nha-Segura-91");
        _driver.PageFactory = page =>
        {
            page.Frame = () => Marker;
            page.LastFrameUrl = "http://localhost:3000/reset/s3nha-Segura-91";
        };

        await Run(id, plan, liveView: true);

        var frame = _execution.GetFrame(_projectId, id, null)!;
        Assert.DoesNotContain("s3nha-Segura-91", frame.Url, StringComparison.Ordinal);
    }

    [Fact]
    public void O_armazenamento_guarda_so_os_ultimos_quadros_e_entrega_o_mais_antigo_que_ainda_esta_la()
    {
        var store = new LiveFrameStore(_clock);
        var sink = store.Begin("asm-1");
        for (var step = 0; step < LiveFrameStore.KeptFrames + 3; step++) sink.Publish("home", 0, step, StepKinds.Open, [0xFF, 0xD8, (byte)step]);

        var oldest = store.Next("asm-1", 0)!;

        Assert.Equal(3, oldest.StepIndex);
        Assert.Equal(LiveFrameStore.KeptFrames + 2, store.Next("asm-1", null)!.StepIndex);
        Assert.Null(store.Next("asm-1", store.Latest("asm-1")!.Seq));
        Assert.Null(store.Next("outra", 0));
    }

    // Bloqueia o primeiro passo até a pessoa soltar, para dar tempo de pausar num ponto conhecido.
    private (Task Started, TaskCompletionSource Release) HoldFirstStep()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _driver.OnStep = async (_, step, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            if (step.Kind != StepKinds.Open) return new BrowserStepResult(StepStates.Done);
            started.TrySetResult();
            await release.Task.WaitAsync(ct);
            return new BrowserStepResult(StepStates.Done);
        };
        return (started.Task, release);
    }

    [Fact]
    public async Task Pausar_deixa_o_passo_em_curso_terminar_e_segura_o_seguinte_ate_retomar()
    {
        var (id, plan) = await Prepare();
        var (started, release) = HoldFirstStep();
        var run = _execution.Start(_projectId, id, plan.Hash, [], liveView: true);
        await started.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(_execution.SetPaused(_projectId, id, true));
        release.SetResult();
        await Task.Delay(300);

        Assert.True(_execution.IsPaused(_projectId, id));
        Assert.False(run.Completion!.IsCompleted);
        Assert.Single(_driver.Pages.Single().Steps);

        Assert.False(_execution.SetPaused(_projectId, id, false));
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        var execution = _execution.GetExecution(_projectId, id)!;
        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
        Assert.Equal(3, _driver.Pages.Single().Steps.Count);
        Assert.False(_execution.IsPaused(_projectId, id));
    }

    [Fact]
    public async Task Pausar_e_retomar_entram_na_linha_do_tempo_e_na_auditoria_uma_vez_cada_com_o_horario_do_pedido()
    {
        var (id, plan) = await Prepare();
        var (started, release) = HoldFirstStep();
        var run = _execution.Start(_projectId, id, plan.Hash, [], liveView: true);
        await started.WaitAsync(TimeSpan.FromSeconds(10));
        var pausedAt = _clock.UtcNow = _clock.UtcNow.AddSeconds(5);

        _execution.SetPaused(_projectId, id, true);
        // Pedir de novo a pausa de quem já está pausado não é um fato novo.
        _execution.SetPaused(_projectId, id, true);
        release.SetResult();
        var resumedAt = _clock.UtcNow = _clock.UtcNow.AddSeconds(30);
        await Task.Delay(300);
        _execution.SetPaused(_projectId, id, false);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));

        var timeline = _execution.GetExecution(_projectId, id)!.Timeline!.ToList();
        var paused = Assert.Single(timeline, item => item.Kind == TimelineKinds.Paused);
        var resumed = Assert.Single(timeline, item => item.Kind == TimelineKinds.Resumed);
        Assert.Equal(pausedAt, paused.At);
        Assert.True(resumed.At >= resumedAt);
        Assert.True(timeline.IndexOf(paused) < timeline.IndexOf(resumed));
        // Entre o pedido e a retomada o passo em curso terminou, e o seguinte só veio depois.
        Assert.True(timeline.Where(item => item.Kind == TimelineKinds.StepFinished && item.StepIndex == 1).All(item => item.At >= resumed.At));
        Assert.Equal(1, _audit.Entries.Count(entry => entry.Action == Mariliz.Application.Audit.AuditActions.QualityAssessmentRunPaused));
        Assert.Equal(1, _audit.Entries.Count(entry => entry.Action == Mariliz.Application.Audit.AuditActions.QualityAssessmentRunResumed));
    }

    [Fact]
    public async Task O_tempo_parado_nao_conta_no_prazo_do_cenario()
    {
        var (id, plan) = await Prepare();
        var limits = new ExecutionLimits(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(30), 20 * 1024 * 1024, 200_000);
        var execution = new AssessmentExecutionService(_service, _store, new ScenarioExecutor(_driver, new NetworkScopeGuard(_resolver), _store, _secrets, _clock, limits),
            _tracker, _runs, _secrets, _clock, _audit, frames: new LiveFrameStore(_clock), pauses: _pauses);
        var (started, release) = HoldFirstStep();
        var run = execution.Start(_projectId, id, plan.Hash, [], liveView: true);
        await started.WaitAsync(TimeSpan.FromSeconds(10));
        execution.SetPaused(_projectId, id, true);
        release.SetResult();

        // Bem mais que o prazo do cenário (500 ms): se o relógio não parasse, o cenário acabaria sem conclusão.
        await Task.Delay(1500);
        execution.SetPaused(_projectId, id, false);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.Equal(ScenarioStates.Passed, execution.GetExecution(_projectId, id)!.Scenarios.Single().State);
    }

    [Fact]
    public async Task Parar_uma_execucao_pausada_cancela_sem_esperar_a_retomada()
    {
        var (id, plan) = await Prepare();
        var (started, release) = HoldFirstStep();
        var run = _execution.Start(_projectId, id, plan.Hash, [], liveView: true);
        await started.WaitAsync(TimeSpan.FromSeconds(10));
        _execution.SetPaused(_projectId, id, true);
        release.SetResult();
        await Task.Delay(200);

        _tracker.Cancel(run.RunId);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(10));

        var execution = _execution.GetExecution(_projectId, id)!;
        Assert.Equal(ExecutionStates.Cancelled, execution.State);
        Assert.NotEqual(ScenarioStates.Passed, execution.Scenarios.Single().State);
        Assert.False(_execution.IsPaused(_projectId, id));
    }

    [Fact]
    public async Task Sem_execucao_em_andamento_nao_ha_o_que_pausar()
    {
        var (id, _) = await Prepare();

        var failure = Assert.Throws<EngineException>(() => _execution.SetPaused(_projectId, id, true));

        Assert.Equal(ExecutionErrors.NotRunning, failure.Code);
        Assert.False(_execution.IsPaused(_projectId, id));
    }

    [Fact]
    public async Task A_pausa_de_uma_execucao_nao_passa_para_a_seguinte()
    {
        var (id, plan) = await Prepare();
        var (started, release) = HoldFirstStep();
        var run = _execution.Start(_projectId, id, plan.Hash, [], liveView: true);
        await started.WaitAsync(TimeSpan.FromSeconds(10));
        _execution.SetPaused(_projectId, id, true);
        release.SetResult();
        await Task.Delay(100);
        _tracker.Cancel(run.RunId);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(10));
        _driver.OnStep = (_, _, _) => Task.FromResult(new BrowserStepResult(StepStates.Done));

        var execution = await Run(id, plan, liveView: true);

        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
    }

    [Fact]
    public async Task O_tamanho_de_janela_escolhido_chega_ao_navegador_e_o_relatorio_diz_qual_foi()
    {
        var (id, plan) = await Prepare();

        var execution = await Run(id, plan, liveView: false, viewport: "mobile");

        Assert.Equal(("mobile", 390, 844), (_driver.Launch!.Viewport!.Id, _driver.Launch.Viewport.Width, _driver.Launch.Viewport.Height));
        Assert.Contains(execution.Limitations, limit => limit.Contains("390×844", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Sem_escolher_o_tamanho_vale_o_padrao_e_nada_e_dito_a_mais()
    {
        var (id, plan) = await Prepare();

        var execution = await Run(id, plan, liveView: false);

        Assert.Null(_driver.Launch!.Viewport);
        Assert.DoesNotContain(execution.Limitations, limit => limit.Contains("Janela do navegador", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Um_tamanho_desconhecido_e_recusado_antes_de_qualquer_execucao()
    {
        var (id, plan) = await Prepare();

        var failure = Assert.Throws<EngineException>(() => _execution.Start(_projectId, id, plan.Hash, [], viewport: "8000x8000"));

        Assert.Equal(ExecutionErrors.ViewportUnknown, failure.Code);
        Assert.Equal(0, _driver.Opened);
        Assert.Null(_execution.GetExecution(_projectId, id));
    }

    [Fact]
    public async Task Pelo_protocolo_pausa_e_retoma_e_a_leitura_da_execucao_diz_se_esta_pausada()
    {
        var session = Session();
        var (id, plan) = await Prepare();
        var (started, release) = HoldFirstStep();
        var target = () => new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id };
        var runStarted = Call(session, ProtocolMethods.QualityAssessmentRun, new JsonObject
        {
            ["projectId"] = _projectId, ["assessmentId"] = id, ["planHash"] = plan.Hash, ["liveView"] = true, ["viewport"] = "tablet"
        });
        await started.WaitAsync(TimeSpan.FromSeconds(10));

        var paused = target();
        paused["paused"] = true;
        var response = Call(session, ProtocolMethods.QualityAssessmentPause, paused);
        release.SetResult();
        await Task.Delay(200);
        var reading = Call(session, ProtocolMethods.QualityAssessmentExecution, target());

        Assert.True(response["result"]!["paused"]!.GetValue<bool>());
        Assert.True(reading["result"]!["paused"]!.GetValue<bool>());
        Assert.Equal(("tablet", 768, 1024), (_driver.Launch!.Viewport!.Id, _driver.Launch.Viewport.Width, _driver.Launch.Viewport.Height));

        var resumed = target();
        resumed["paused"] = false;
        Assert.False(Call(session, ProtocolMethods.QualityAssessmentPause, resumed)["result"]!["paused"]!.GetValue<bool>());
        await _tracker.Find(runStarted["result"]!["runId"]!.GetValue<string>())!.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.False(Call(session, ProtocolMethods.QualityAssessmentExecution, target())["result"]!["paused"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Pelo_protocolo_pausar_sem_execucao_em_andamento_e_erro_com_codigo_fechado()
    {
        var session = Session();
        var (id, _) = await Prepare();

        var response = Call(session, ProtocolMethods.QualityAssessmentPause, new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id, ["paused"] = true });

        Assert.Null(response["result"]);
        Assert.Equal(ExecutionErrors.NotRunning, response["error"]!["code"]!.GetValue<string>());
    }

    private static bool Contains(byte[] haystack, byte[] needle) => haystack.AsSpan().IndexOf(needle) >= 0;
}
