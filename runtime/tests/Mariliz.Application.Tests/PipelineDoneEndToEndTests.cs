using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Pipeline;

namespace Mariliz.Application.Tests;

// A tarefa chega a "done" só com o que o Spock observa: o git real (branch e worktree da tarefa), a revisão de código de verdade (juízes determinísticos e o teste
// que a pessoa autorizou), os evals do Harness rodados de verdade e a avaliação da entrega do EP-6. O que ainda é declarado (o retrato do ticket, o PR, a
// viabilidade, o plano técnico e a decisão da pessoa sobre o plano) fica declarado e marcado como tal: o teste confere a origem de cada artefato.
// O único processo falso é o do comando de teste do projeto (pytest não existe nesta máquina): o git é o git, e o resultado do teste é o que a revisão gravou.
internal sealed class PipelineWorld : IDisposable
{
    private const string Branch = "spock/fix/abc-1-frete";
    private static readonly string Hash = new('d', 64);

    public TempProject Project => _project;
    public string ProjectId => _projectId;
    public FileRunStore Runs => _runs;
    public FakeClock Clock => _clock;

    private Journey? _journey;

    public Task<System.Text.Json.Nodes.JsonObject> ValidateAsync() => _journey!.ValidateAsync();

    private readonly TempProject _project;
    private readonly string _projectId;
    private readonly FakeClock _clock = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly FilePipelineStore _store;
    private readonly FileContextDeliveryStore _deliveries = null!;
    private readonly FileReviewStore _reviews;
    private readonly FileRunStore _runs;
    private readonly TaskEnvironmentService _environments;
    private readonly CodeReviewService _review;
    private readonly PipelineService _service;
    private readonly PipelineCycle _cycle;
    private readonly string _gateId;

    private sealed class Processes : IProcessRunner
    {
        private readonly SystemProcessRunner _real = new();

        public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct) =>
            spec.Executable == "git" ? _real.RunAsync(spec, ct) : Task.FromResult(new ProcessResult(0, "1 passed", "", false, false));
    }

    public PipelineWorld(bool dotnetWithHarness)
    {
        _project = dotnetWithHarness ? TempProject.Dotnet() : new TempProject();
        Prepare(dotnetWithHarness);
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _store = new FilePipelineStore(_project.DataDir);
        _deliveries = new FileContextDeliveryStore(_project.DataDir);
        _reviews = new FileReviewStore(_project.DataDir);
        _runs = new FileRunStore(_project.DataDir);
        var processes = new Processes();
        var files = new LocalProjectFilesFactory();
        var git = new GitChangeReader(processes, files);
        _environments = new TaskEnvironmentService(_workspace, processes, files, new LocalFileSystem(), _project.DataDir, _clock);
        var gates = new QualityGateRunner(processes, new QualityGateCatalog(files));
        _review = new CodeReviewService(_workspace, git, _reviews, _clock, files, new MemoryAudit(), gateRunner: gates, copies: new Mariliz.Application.Mcp.WorkingCopyResolver(processes));
        _gateId = new QualityGateCatalog(files).Discover(_project.Root).First(gate => gate.Kind == GateKinds.Test).Id;
        var delivery = new DeliveryEvaluationService(_workspace, git, _reviews, new ReviewDecisionService(_workspace, _reviews, _clock, new MemoryAudit()), files);
        var reader = new PipelineEvidenceReader(_deliveries, _reviews, delivery, _environments, null, null, _workspace, git, null, new HarnessEvalService(_workspace, _runs));
        _service = new PipelineService(_workspace, _store, _clock, reader);
        _cycle = new PipelineCycle(_service, new PipelineAttachments(_store, _clock), new PipelineTrail(new MemoryAudit()));
    }

    // O projeto da base: um serviço em Python com pytest declarado e a política de entrega que não depende de modelo (sem critérios inferidos o DG-001 e o DG-005
    // não têm o que medir sem o juiz de requisitos, e o projeto os rebaixa a informativos; os três que o piso protege, DG-002, DG-003 e DG-004, ficam como estão).
    private void Prepare(bool dotnet)
    {
        _project.Write("pyproject.toml", "[project]\nname = \"frete\"\n[project.optional-dependencies]\ndev = [\"pytest>=8\"]\n");
        _project.Write("src/frete.py", "def valor(peso):\n    return peso * 2\n");
        if (dotnet)
        {
            // O Harness aplicado de verdade antes da base: os evals que a tarefa lê depois são os dele, rodados sobre este projeto.
            SpecificationFixture.Install(_project);
            _journey = new Journey(_project, clock: _clock);
            _journey.ApplyAsync(_journey.PlanAsync().GetAwaiter().GetResult()).GetAwaiter().GetResult();
        }
        _project.Write("spock.yaml", "deliveryGates:\n  - id: DG-001\n    mode: informative\n  - id: DG-005\n    mode: informative\n  - id: DG-006\n    mode: informative\n");
        _project.Git("init", "-q", "-b", "main");
        _project.Git("config", "core.autocrlf", "false");
        _project.Git("add", "-A");
        _project.GitAt("2026-01-01T00:00:00Z", "commit", "-q", "-m", "base");
    }

    public void Dispose() => _project.Dispose();

    // ------------------------------------------------------------------------------------------------------------------------------

    public PipelineTaskView Create(string key, string? kind, string? risk, string? request = null) =>
        _service.Create(new PipelineCreateRequest(_projectId, key, [], kind, risk, request, null, null, PipelineActors.Person)).View;

    public static string StateOf(PipelineTask task, string stepId) => task.Steps.Single(step => step.Id == stepId).State;

    public Task<PipelineOutcome> Declare(string taskId, string stepId, string actor = PipelineActors.Agent, Dictionary<string, string>? facts = null, int? prNumber = null) =>
        _service.RegisterAsync(new PipelineRegisterRequest(_projectId, taskId, stepId, ArtifactSources.Declared, actor, Hash, $"{stepId}-1", facts ?? [], prNumber, null, null, null, null, null, null),
            CancellationToken.None);

    // O clique da pessoa na tela do ciclo: a decisão sobre o plano é dela e só ela conclui o passo.
    public PipelineTaskView PersonDecides(string taskId, string stepId) => _service.Advance(_projectId, taskId, stepId, StepStates.Done, null, PipelineActors.Person);

    public Task<CycleSyncOutcome> Sync(string taskId, params string[] sources) =>
        _cycle.SyncAsync(_projectId, taskId, null, sources.Length == 0 ? null : sources, Branch, CancellationToken.None);

    public ContextDeliveryRecord Deliver(string taskKey)
    {
        var at = _clock.UtcNow;
        var record = new ContextDeliveryRecord(ContextDeliveryIds.New(at), at, _projectId, ContextIntents.Bootstrap, null, new ContextDestination(ContextChannels.Cli),
            ContextConsumer.Ide, "ctx-abc", null, 4000, 1490, "tiktoken", at, false, "0123456789abcdef",
            [
                new ContextDeliverySource("code", "file", "src/frete.py#L1", "0123456789abcdef", "inferred", "current", null),
                new ContextDeliverySource("knowledge", "doc", "docs/frete.md", "aaaaaaaaaaaaaaaa", ContextClassifications.Approved, "current", null)
            ], 0, TaskKey: taskKey);
        _deliveries.Append(record);
        return record;
    }

    private static void GitIn(string directory, params string[] args)
    {
        var info = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in new[] { "-c", "user.name=teste", "-c", "user.email=teste@example.com", "-c", "commit.gpgsign=false" }.Concat(args)) info.ArgumentList.Add(arg);
        using var process = System.Diagnostics.Process.Start(info)!;
        var drained = System.Threading.Tasks.Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        process.WaitForExit();
        drained.GetAwaiter().GetResult();
        Assert.Equal(0, process.ExitCode);
    }

    private const string Fixed = "def valor(peso):\n    return peso * 2 + 1\n";

    // A tarefa implementada de verdade: a branch e a worktree que o Spock prepara, o commit nela e o mesmo ajuste na pasta do projeto, que é onde a revisão
    // com verificações autorizadas roda (a revisão de branch não roda comando nenhum do projeto).
    public async Task<TaskEnvironment> Implement(bool alsoInOriginalFolder = true)
    {
        var environment = await _environments.PrepareAsync(_projectId, Branch, "TAREFA: ABC-1\n", CancellationToken.None);
        File.WriteAllText(Path.Combine(environment.WorktreePath!, "src", "frete.py"), Fixed);
        GitIn(environment.WorktreePath!, "commit", "-q", "-am", "frete com ajuste");
        if (alsoInOriginalFolder) _project.Write("src/frete.py", Fixed);
        return environment;
    }

    // O que a tela faz ao pedir as verificações no ambiente da tarefa: a revisão da branch dela, lida e testada na worktree, sem tocar a pasta original.
    public async Task<System.Text.Json.Nodes.JsonObject> ReviewTaskBranch(string taskId, bool authorizeTests)
    {
        var handler = new Mariliz.Application.Protocol.QualityRequestHandler(_review, new ReviewDecisionService(_workspace, _reviews, _clock, new MemoryAudit()), null, _service);
        var request = new System.Text.Json.Nodes.JsonObject { ["projectId"] = _projectId, ["mode"] = "branch", ["base"] = "main", ["taskId"] = taskId };
        if (authorizeTests)
        {
            request["gates"] = new System.Text.Json.Nodes.JsonArray(_gateId);
            request["gatesApproved"] = true;
        }
        return await handler.HandleAsync(Mariliz.Application.Protocol.ProtocolMethods.QualityReviewStart, new Mariliz.Application.Protocol.RequestParams(request), CancellationToken.None);
    }

    public Task<ReviewRecord> ReviewIt(bool authorizeTests) =>
        _review.ReviewWorkingTreeAsync(_projectId,
            new ReviewOptions(GateIds: authorizeTests ? [_gateId] : null, GatesApproved: authorizeTests, Origin: new ReviewOrigin("jira", "int-1", "ABC-1", "Frete", "Bug", "https://tracker.example/ABC-1", null)),
            CancellationToken.None);
}

public sealed class PipelineDoneEndToEndTests
{
    [Fact]
    public async Task Uma_correcao_pequena_chega_a_done_com_o_git_a_revisao_e_a_avaliacao_reais_e_o_que_e_declarado_continua_declarado()
    {
        using var w = new PipelineWorld(false);
        var view = w.Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);
        var taskId = view.Task.TaskId;
        await w.Declare(taskId, StepIds.Intake);
        await w.Declare(taskId, StepIds.PullRequest, prNumber: 7);

        // Sem nada para ler, nada avança: os passos continuam pendentes e o motivo vem em cada item.
        var empty = await w.Sync(taskId);
        Assert.DoesNotContain(empty.View.Task.Artifacts, artifact => artifact.Basis == ArtifactBasis.Observed);
        Assert.NotEqual(TaskStatuses.Done, empty.View.Status);

        var delivery = w.Deliver("ABC-1");
        await w.Implement();
        var beforeReview = await w.Sync(taskId);
        Assert.Equal(StepStates.Done, PipelineWorld.StateOf(beforeReview.View.Task, StepIds.Workspace));
        Assert.Equal(StepStates.Done, PipelineWorld.StateOf(beforeReview.View.Task, StepIds.Implementation));
        Assert.Equal(StepStates.Pending, PipelineWorld.StateOf(beforeReview.View.Task, StepIds.CodeReview));
        Assert.Equal(StepStates.Pending, PipelineWorld.StateOf(beforeReview.View.Task, StepIds.Tests));
        Assert.Equal(StepStates.Pending, PipelineWorld.StateOf(beforeReview.View.Task, StepIds.Evidence));
        Assert.NotEqual(TaskStatuses.Done, beforeReview.View.Status);

        await w.ReviewIt(authorizeTests: true);
        var done = await w.Sync(taskId);

        Assert.Equal(TaskStatuses.Done, done.View.Status);
        var task = done.View.Task;
        Assert.All(task.Steps.Where(step => step.Applicability == Applicability.Required), step => Assert.Equal(StepStates.Done, step.State));
        var observed = new[] { StepIds.Context, StepIds.Knowledge, StepIds.Workspace, StepIds.Implementation, StepIds.CodeReview, StepIds.Tests, StepIds.Evidence };
        foreach (var step in observed)
        {
            var artifact = PipelineGuard.LatestOf(task, task.Steps.Single(item => item.Id == step).Output)!;
            Assert.Equal((ArtifactBasis.Observed, PipelineActors.Engine), (artifact.Basis, artifact.RegisteredBy));
        }
        Assert.Equal(delivery.Id, PipelineGuard.LatestOf(task, ArtifactKinds.KnowledgeRefs)!.Ref);
        Assert.Equal("passed", PipelineGuard.LatestOf(task, ArtifactKinds.TestReport)!.Facts[FactKeys.Result]);
        Assert.Equal("1", PipelineGuard.LatestOf(task, ArtifactKinds.ChangeSet)!.Facts["committed"]);
        foreach (var kind in new[] { ArtifactKinds.TicketSnapshot, ArtifactKinds.PullRequest })
            Assert.Equal(ArtifactBasis.Declared, PipelineGuard.LatestOf(task, kind)!.Basis);

        // Sincronizar de novo não duplica nada.
        var count = task.Artifacts.Count;
        var again = await w.Sync(taskId);
        Assert.Equal(count, again.View.Task.Artifacts.Count);
        Assert.DoesNotContain(again.Items, item => item.Result == "registered");
    }

    [Fact]
    public async Task As_verificacoes_rodam_no_ambiente_da_tarefa_sem_tocar_a_pasta_original_e_o_ciclo_as_reconhece()
    {
        using var w = new PipelineWorld(false);
        var view = w.Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);
        var taskId = view.Task.TaskId;
        await w.Declare(taskId, StepIds.Intake);
        await w.Declare(taskId, StepIds.PullRequest, prNumber: 7);
        w.Deliver("ABC-1");
        await w.Implement(alsoInOriginalFolder: false);
        await w.Sync(taskId);

        var started = await w.ReviewTaskBranch(taskId, authorizeTests: true);

        var review = started["review"]!;
        Assert.Equal("branch", review["mode"]!.GetValue<string>());
        Assert.Equal("passed", review["gates"]![0]!["state"]!.GetValue<string>());
        var synced = await w.Sync(taskId);
        Assert.Equal(StepStates.Done, PipelineWorld.StateOf(synced.View.Task, StepIds.CodeReview));
        Assert.Equal(StepStates.Done, PipelineWorld.StateOf(synced.View.Task, StepIds.Tests));
        Assert.Equal("passed", PipelineGuard.LatestOf(synced.View.Task, ArtifactKinds.TestReport)!.Facts[FactKeys.Result]);
    }

    [Fact]
    public async Task Tarefa_sem_ambiente_nao_roda_as_verificacoes_e_diz_o_motivo()
    {
        using var w = new PipelineWorld(false);
        var view = w.Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);

        var error = await Assert.ThrowsAsync<Mariliz.Application.Protocol.ParamException>(() => w.ReviewTaskBranch(view.Task.TaskId, authorizeTests: true));

        Assert.Contains("ambiente", error.Message);
    }

    [Fact]
    public async Task Sem_a_execucao_de_testes_autorizada_a_tarefa_nao_chega_a_done_e_o_motivo_aparece()
    {
        using var w = new PipelineWorld(false);
        var view = w.Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);
        var taskId = view.Task.TaskId;
        await w.Declare(taskId, StepIds.Intake);
        await w.Declare(taskId, StepIds.PullRequest, prNumber: 7);
        w.Deliver("ABC-1");
        await w.Implement();
        await w.ReviewIt(authorizeTests: false);

        var outcome = await w.Sync(taskId);

        Assert.NotEqual(TaskStatuses.Done, outcome.View.Status);
        var tests = outcome.Items.Single(item => item.StepId == StepIds.Tests);
        Assert.Equal(("pending", PipelineErrors.SourceNotFound), (tests.Result, tests.Code));
        Assert.Contains("tests_not_observed", tests.Detail);
        Assert.DoesNotContain(outcome.View.Task.Artifacts, artifact => artifact.Kind == ArtifactKinds.TestReport);
        Assert.Equal(StepStates.Pending, PipelineWorld.StateOf(outcome.View.Task, StepIds.Tests));
        Assert.NotEqual(StepStates.Done, PipelineWorld.StateOf(outcome.View.Task, StepIds.Evidence));
    }
}

public sealed class PipelineSecurityEndToEndTests
{
    [Fact]
    public async Task Tarefa_de_seguranca_chega_a_done_com_juizes_da_revisao_e_evals_do_harness_rodados_de_verdade_e_sem_eles_o_motivo_e_eval_nao_executado()
    {
        using var w = new PipelineWorld(true);
        var view = w.Create("ABC-1", null, null, "Corrigir a vulnerabilidade de injeção de SQL no login");
        var taskId = view.Task.TaskId;
        Assert.Equal((TaskKinds.Security, TaskRisks.High, "derived"), (view.Task.Classification.Kind, view.Task.Classification.Risk, view.Task.Classification.Basis));
        // O que ainda não tem fonte no Spock, ou é decisão da pessoa, entra declarado.
        foreach (var step in new[] { StepIds.Intake, StepIds.Feasibility, StepIds.Impact, StepIds.TechPlan })
            await w.Declare(taskId, step);
        await w.Declare(taskId, StepIds.PlanValidation, PipelineActors.Person, new Dictionary<string, string> { [FactKeys.Decision] = "approved" });
        await w.Declare(taskId, StepIds.PullRequest, prNumber: 7);

        // A aplicação do Harness (que também roda os evals) foi antes de a tarefa existir: a mudança dela é registrada depois.
        w.Clock.UtcNow = w.Clock.UtcNow.AddHours(1);
        w.Deliver("ABC-1");
        await w.Implement();
        await w.ReviewIt(authorizeTests: true);
        var first = await w.Sync(taskId);
        Assert.Equal(StepStates.Pending, PipelineWorld.StateOf(first.View.Task, StepIds.PlanValidation));
        Assert.Equal(StepStates.Pending, PipelineWorld.StateOf(first.View.Task, StepIds.Workspace));
        w.PersonDecides(taskId, StepIds.PlanValidation);
        var before = await w.Sync(taskId);

        // O Harness ainda não foi validado depois da mudança: o passo diz que o eval não foi executado e a tarefa não termina.
        var evals = before.Items.Single(item => item.StepId == StepIds.Evals);
        Assert.Equal(("pending", PipelineErrors.EvalNotRun), (evals.Result, evals.Code));
        Assert.Contains("eval não executado", evals.Detail);
        Assert.NotEqual(TaskStatuses.Done, before.View.Status);
        var judges = PipelineGuard.LatestOf(before.View.Task, ArtifactKinds.JudgeVerdict)!;
        Assert.Equal((ArtifactBasis.Observed, "deterministic"), (judges.Basis, judges.Facts["independence"]));
        Assert.True(PipelineWorld.StateOf(before.View.Task, StepIds.Judges) == StepStates.Done, string.Join("; ", before.View.Task.Steps.Select(step => $"{step.Id}={step.State}/{step.Applicability}"))
            + " || " + string.Join("; ", before.Items.Select(item => $"{item.StepId}:{item.Result}:{item.Code}:{item.Detail}")));
        Assert.Equal(StepStates.Pending, PipelineWorld.StateOf(before.View.Task, StepIds.Evals));

        w.Clock.UtcNow = w.Clock.UtcNow.AddHours(1);
        await w.ValidateAsync();
        var done = await w.Sync(taskId);

        var report = PipelineGuard.LatestOf(done.View.Task, ArtifactKinds.EvalReport)!;
        Assert.Equal((ArtifactBasis.Observed, ArtifactSources.HarnessEvals, "project"), (report.Basis, report.Source, report.Facts["scope"]));
        Assert.Equal("passed", report.Facts[FactKeys.Result]);
        Assert.True(done.View.Status == TaskStatuses.Done, string.Join("; ", done.View.Task.Steps.Where(step => step.State != StepStates.Done).Select(step => $"{step.Id}={step.State}/{step.Applicability}"))
            + " || " + string.Join("; ", done.Items.Where(item => item.Result != "unchanged").Select(item => $"{item.StepId}:{item.Result}:{item.Code}:{item.Detail}")));
        Assert.All(done.View.Task.Steps.Where(step => step.Applicability == Applicability.Required), step => Assert.Equal(StepStates.Done, step.State));
        foreach (var kind in new[] { ArtifactKinds.RiskAssessment, ArtifactKinds.KnowledgeRefs, ArtifactKinds.JudgeVerdict, ArtifactKinds.EvalReport, ArtifactKinds.DeliveryEvaluation })
            Assert.Equal(ArtifactBasis.Observed, PipelineGuard.LatestOf(done.View.Task, kind)!.Basis);
        foreach (var kind in new[] { ArtifactKinds.FeasibilityAssessment, ArtifactKinds.ImpactMap, ArtifactKinds.TechnicalPlan })
            Assert.Equal(ArtifactBasis.Declared, PipelineGuard.LatestOf(done.View.Task, kind)!.Basis);
    }
}

// O mapa de quem usa o arquivo, lido do índice de verdade (o mesmo da entrega de contexto do EP-4), a partir do pacote que o Spock entregou para a tarefa.
public sealed class PipelineImpactEndToEndTests
{
    private const string Frete = "namespace Loja.Frete;\n\npublic class CalculadoraDeFrete\n{\n    // Calcula o valor do frete por região de entrega.\n    public int Valor(int peso) => peso * 2;\n}\n";
    private const string Pedido = "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class FechamentoDoPedido\n{\n    public int Total(int peso) => new CalculadoraDeFrete().Valor(peso) + 1;\n}\n";
    private const string Teste = "using Loja.Frete;\n\nnamespace Loja.Tests;\n\npublic class FreteTests\n{\n    public void Calcula() { new CalculadoraDeFrete().Valor(3); }\n}\n";

    [ToolFact("git")]
    public async Task O_impacto_vem_do_indice_real_a_partir_da_entrega_de_contexto_da_tarefa_e_sem_indice_nao_ha_artefato()
    {
        using var project = new TempProject();
        var runtime = new LoopbackAiRuntime();
        try
        {
            var engine = LocalEngine.Create(project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            project.Write("src/Loja/Frete/CalculadoraDeFrete.cs", Frete);
            project.Write("src/Loja/Pedidos/FechamentoDoPedido.cs", Pedido);
            project.Write("tests/Loja.Tests/FreteTests.cs", Teste);
            project.Git("init", "-q", "-b", "main");
            project.Git("config", "core.autocrlf", "false");
            project.Git("add", "-A");
            project.Git("-c", "user.name=Fulano", "-c", "user.email=fulano@example.com", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "inicio");
            var projectId = engine.Workspace.Authorize(project.Root).Project!.ProjectId;
            var clock = new FakeClock { UtcNow = new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero) };
            var store = new FileKnowledgeRefreshStore(project.DataDir);
            var search = new ProjectIndexSearch(engine.Files, new FileDecisionStore(project.DataDir), runtime, project.DataDir);
            var deliveries = new FileContextDeliveryStore(project.DataDir);
            var context = new ContextEngine(engine.Workspace, new HarnessStatusService(engine.Workspace, engine.Files, clock), new FileTechnologyProfileStore(project.DataDir),
                new TiktokenTokenizers(), clock, sources: new ContextSources(Search: search, Files: engine.Files), index: store, deliveries: deliveries);
            var impact = new ProjectImpact(engine.Files, runtime, project.DataDir, search);
            var composer = new TaskContextService(engine.Workspace, context, impact);
            var reader = new PipelineEvidenceReader(deliveries, null, null, null, null, null, engine.Workspace, null, impact, null);
            var pipeline = new PipelineService(engine.Workspace, new FilePipelineStore(project.DataDir), clock, reader);
            var cycle = new PipelineCycle(pipeline, new PipelineAttachments(new FilePipelineStore(project.DataDir), clock), new PipelineTrail(new MemoryAudit()));
            var view = pipeline.Create(new PipelineCreateRequest(projectId, "APP-123", [], TaskKinds.Feature, TaskRisks.High, null, null, null, PipelineActors.Person)).View;

            // Sem o índice do projeto, o mapa não existe: o passo fica pendente com o motivo, e nada é registrado.
            await composer.ComposeAsync(projectId, "ex-0123456789ab", "APP-123", "Calcular o valor do frete por região de entrega", ContextRole.Implementer, CancellationToken.None);
            var without = await cycle.SyncAsync(projectId, view.Task.TaskId, null, [ArtifactSources.ContextImpact], null, CancellationToken.None);
            Assert.Equal("pending", without.Items.Single().Result);
            Assert.DoesNotContain(without.View.Task.Artifacts, artifact => artifact.Kind == ArtifactKinds.ImpactMap);

            await new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), runtime, runtime, store, project.DataDir, clock).RefreshAsync(projectId, CancellationToken.None);
            clock.UtcNow = clock.UtcNow.AddMinutes(1);
            await composer.ComposeAsync(projectId, "ex-0123456789ab", "APP-123", "Calcular o valor do frete por região de entrega", ContextRole.Implementer, CancellationToken.None);
            var synced = await cycle.SyncAsync(projectId, view.Task.TaskId, null, [ArtifactSources.ContextImpact], null, CancellationToken.None);
            var again = await cycle.SyncAsync(projectId, view.Task.TaskId, null, [ArtifactSources.ContextImpact], null, CancellationToken.None);

            Assert.True(synced.Items.Single().Result == "registered", synced.Items.Single().Detail);
            Assert.Equal("unchanged", again.Items.Single().Result);
            var artifact = Assert.Single(again.View.Task.Artifacts, item => item.Kind == ArtifactKinds.ImpactMap);
            Assert.Equal((ArtifactBasis.Observed, ArtifactSources.ContextImpact, PipelineActors.Engine), (artifact.Basis, artifact.Source, artifact.RegisteredBy));
            Assert.Matches("^[0-9a-f]{64}$", artifact.Hash);
            // O mapa de dois saltos separa o teste dos dependentes e leva a lista concreta e os pontos cegos, não só contagens. A menção por texto (Pedido cita o nome)
            // não é aresta do mapa e não entra: o ponto de partida do plano técnico é o que o mapa liga.
            Assert.Equal("1", artifact.Facts["tests"]);
            Assert.Equal("2", artifact.Facts["depth"]);
            var detail = Assert.IsType<Mariliz.Application.Planning.ItemImpact>(artifact.Impact);
            Assert.Equal("tests/Loja.Tests/FreteTests.cs", Assert.Single(detail.Tests).Path);
            Assert.Equal(detail.BlindSpots.Count, int.Parse(artifact.Facts["blind_spots"]));
            Assert.Contains(detail.BlindSpots, spot => spot.Kind == Mariliz.Application.Context.BlindSpotKinds.Approximation);
            Assert.DoesNotContain(detail.Reach.Dependents, file => file.Path == detail.Tests[0].Path);
        }
        finally
        {
            await runtime.ShutdownAsync();
        }
    }
}
