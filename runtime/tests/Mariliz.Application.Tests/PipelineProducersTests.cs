using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Engineering;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Pipeline;

namespace Mariliz.Application.Tests;

// Os produtores do ticket de lacunas (risco, conhecimento, mudança, testes, juízes e evals): cada um lê o registro que o Spock já tem. Aqui o git e as
// worktrees são de verdade; as entregas de contexto, as revisões e o diário do Harness são gravados nos mesmos arquivos que os serviços donos gravam, porque o
// que se prova é o que o adaptador faz com eles (artefato, hash, origem, repetição, e o motivo quando não há fonte).
public sealed class PipelineProducersTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly FakeClock _clock = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly FilePipelineStore _store;
    private readonly FileContextDeliveryStore _deliveries;
    private readonly FileReviewStore _reviews;
    private readonly FileRunStore _runs;
    private readonly TaskEnvironmentService _environments;
    private readonly PipelineService _service;
    private readonly PipelineCycle _cycle;

    public PipelineProducersTests()
    {
        _project.Write("src/app.txt", "base\n");
        _project.Git("init", "-q", "-b", "main");
        _project.Git("config", "core.autocrlf", "false");
        _project.Git("add", "-A");
        _project.GitAt("2026-01-01T00:00:00Z", "commit", "-q", "-m", "base");
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _store = new FilePipelineStore(_project.DataDir);
        _deliveries = new FileContextDeliveryStore(_project.DataDir);
        _reviews = new FileReviewStore(_project.DataDir);
        _runs = new FileRunStore(_project.DataDir);
        var runner = new SystemProcessRunner();
        var files = new LocalProjectFilesFactory();
        _environments = new TaskEnvironmentService(_workspace, runner, files, new LocalFileSystem(), _project.DataDir, _clock);
        var git = new GitChangeReader(runner, files);
        var delivery = new DeliveryEvaluationService(_workspace, git, _reviews, new ReviewDecisionService(_workspace, _reviews, _clock, new MemoryAudit()), files);
        var reader = new PipelineEvidenceReader(_deliveries, _reviews, delivery, _environments, null, null, _workspace, git, null, new HarnessEvalService(_workspace, _runs));
        _service = new PipelineService(_workspace, _store, _clock, reader);
        _cycle = new PipelineCycle(_service, _store, new PipelineAttachments(_store, _clock), new PipelineTrail(new MemoryAudit()), _clock);
    }

    public void Dispose() => _project.Dispose();

    private PipelineTaskView Create(string key, string? kind = TaskKinds.Feature, string? risk = TaskRisks.High, string? request = null) =>
        _service.Create(new PipelineCreateRequest(_projectId, key, [], kind, risk, request, null, null, PipelineActors.Person)).View;

    private async Task<CycleSyncItem> Sync(string taskId, string source, string? branch = null)
    {
        var outcome = await _cycle.SyncAsync(_projectId, taskId, null, [source], branch, CancellationToken.None);
        return Assert.Single(outcome.Items);
    }

    private PipelineTask Task(string taskId) => _service.Get(_projectId, taskId, null).Task;

    private static PipelineArtifact Only(PipelineTask task, string kind) => Assert.Single(task.Artifacts, item => item.Kind == kind);

    private ContextDeliveryRecord Deliver(string taskKey, params ContextDeliverySource[] sources)
    {
        var at = _clock.UtcNow;
        var record = new ContextDeliveryRecord(ContextDeliveryIds.New(at), at, _projectId, ContextIntents.Bootstrap, null, new ContextDestination(ContextChannels.Cli),
            ContextConsumer.Ide, "ctx-abc", null, 4000, 1490, "tiktoken", at, false, "0123456789abcdef", sources, 0, TaskKey: taskKey);
        _deliveries.Append(record);
        return record;
    }

    private ReviewRecord SaveReview(string id, string key, IReadOnlyList<JudgeResult>? judges = null, IReadOnlyList<GateResult>? gates = null)
    {
        var at = _clock.UtcNow;
        var origin = new ReviewOrigin("jira", "int-1", key, "Titulo", "Task", $"https://tracker.example/{key}", null);
        var record = new ReviewRecord(ReviewContract.Version, id, _projectId, ReviewModes.WorkingTree, null, null, null, null, at, at.AddSeconds(5), ReviewVerdicts.Approved, "Resumo.",
            new ReviewCounts(1, 1, 0, 0, 0, 0, new Dictionary<string, int>()), [], [], judges ?? [], [], [], [], [], Gates: gates, Origin: origin);
        _reviews.Save(record);
        return record;
    }

    private static JudgeResult Judge(string id, string verdict, bool deterministic = true) => new(id, id, verdict, "motivo", [], [], deterministic);

    private static GateResult TestGate(string state, int exit) => new("test:.:pytest", GateKinds.Test, "pytest", "pytest -q", ".", "declared", state, exit, 10, "resumo", null);

    private async Task RegisterReview(string taskId, string reviewId) =>
        Assert.Equal("registered", (await Sync(taskId, ArtifactSources.Review)).Result.ToString());

    private void SaveEvals(string runId, DateTimeOffset at, params (string Id, string Status, bool Required)[] evals) =>
        _runs.SaveJournal(new RunJournal
        {
            RunId = runId, ProjectId = _projectId, Kind = RunKinds.Validate, State = RunStates.Completed, StartedAt = at, FinishedAt = at.AddMinutes(1),
            Evals = evals.Select(eval => new EvalSummary { Id = eval.Id, Status = eval.Status, Required = eval.Required }).ToList()
        });

    // ------------------------------------------------------------------------------------------------------------------------------
    // Risco
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task O_risco_derivado_do_pedido_vira_artefato_observado_com_a_regra_e_repetir_nao_duplica()
    {
        var view = Create("ABC-1", null, null, "Corrigir o frete que sai errado na tela de pedidos");
        Assert.Equal("derived", view.Task.Classification.Basis);

        var first = await Sync(view.Task.TaskId, ArtifactSources.RiskRules);
        var again = await Sync(view.Task.TaskId, ArtifactSources.RiskRules);

        Assert.Equal(("registered", "unchanged"), (first.Result, again.Result));
        var artifact = Only(Task(view.Task.TaskId), ArtifactKinds.RiskAssessment);
        Assert.Equal((ArtifactBasis.Observed, ArtifactSources.RiskRules, PipelineActors.Engine), (artifact.Basis, artifact.Source, artifact.RegisteredBy));
        Assert.Matches("^[0-9a-f]{64}$", artifact.Hash);
        Assert.Equal(PipelineEvidenceReader.RiskMethod, artifact.Facts["rule"]);
        Assert.Equal((view.Task.Classification.Kind, view.Task.Classification.Risk), (artifact.Facts["kind"], artifact.Facts["risk"]));
    }

    [Fact]
    public async Task Risco_declarado_ou_padrao_nao_e_avaliacao_e_o_passo_fica_pendente_com_o_motivo()
    {
        var declared = Create("ABC-1", TaskKinds.Feature, TaskRisks.High);
        var none = Create("ABC-2", null, null, null);

        var fromDeclared = await Sync(declared.Task.TaskId, ArtifactSources.RiskRules);
        var fromDefault = await Sync(none.Task.TaskId, ArtifactSources.RiskRules);

        Assert.All(new[] { fromDeclared, fromDefault }, item => Assert.Equal(("pending", PipelineErrors.SourceNotFound), (item.Result, item.Code)));
        Assert.Contains("declarados na criação", fromDeclared.Detail);
        Assert.Contains("sem pedido", fromDefault.Detail);
        Assert.Empty(Task(declared.Task.TaskId).Artifacts);
        Assert.Empty(Task(none.Task.TaskId).Artifacts);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Viabilidade e plano técnico
    // ------------------------------------------------------------------------------------------------------------------------------

    private static ContextDeliverySource Evidence(string path) => new("evidence", "file", $"{path}#L1", "0123456789abcdef", ContextClassifications.Discovered, "current", null);

    [Fact]
    public async Task A_viabilidade_so_sai_com_evidencia_do_projeto_e_diz_a_regra_que_usou()
    {
        var view = Create("ABC-1");
        Deliver("ABC-1", new ContextDeliverySource("knowledge", "doc", "docs/frete.md", "aaaaaaaaaaaaaaaa", ContextClassifications.Approved, "current", null));

        var without = await Sync(view.Task.TaskId, ArtifactSources.FeasibilityRules);
        Assert.Equal(("pending", PipelineErrors.SourceNotFound), (without.Result, without.Code));
        Assert.Empty(Task(view.Task.TaskId).Artifacts);

        _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
        var delivery = Deliver("ABC-1", Evidence("src/app.txt"), Evidence("src/outro.txt"));
        var found = await Sync(view.Task.TaskId, ArtifactSources.FeasibilityRules);
        var again = await Sync(view.Task.TaskId, ArtifactSources.FeasibilityRules);

        Assert.Equal(("registered", "unchanged"), (found.Result, again.Result));
        var artifact = Only(Task(view.Task.TaskId), ArtifactKinds.FeasibilityAssessment);
        Assert.Equal((ArtifactBasis.Observed, ArtifactSources.FeasibilityRules, delivery.Id), (artifact.Basis, artifact.Source, artifact.Ref));
        Assert.Equal(("true", "2", PipelineEvidenceReader.FeasibilityMethod), (artifact.Facts["feasible"], artifact.Facts["evidence"], artifact.Facts["rule"]));
        Assert.Equal(PipelineActors.Engine, artifact.RegisteredBy);
    }

    [Fact]
    public async Task O_plano_tecnico_lista_os_arquivos_alvo_da_evidencia_e_muda_de_hash_quando_eles_mudam()
    {
        var view = Create("ABC-1");
        var empty = await Sync(view.Task.TaskId, ArtifactSources.TechPlanRules);
        Assert.Equal(("pending", PipelineErrors.SourceNotFound), (empty.Result, empty.Code));

        Deliver("ABC-1", Evidence("src/app.txt"));
        Assert.Equal("registered", (await Sync(view.Task.TaskId, ArtifactSources.TechPlanRules)).Result);
        var first = Only(Task(view.Task.TaskId), ArtifactKinds.TechnicalPlan);
        Assert.Equal((ArtifactBasis.Observed, "1", PipelineEvidenceReader.TechPlanMethod), (first.Basis, first.Facts["files"], first.Facts["rule"]));

        _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
        Deliver("ABC-1", Evidence("src/app.txt"), Evidence("src/outro.txt"));
        Assert.Equal("registered", (await Sync(view.Task.TaskId, ArtifactSources.TechPlanRules)).Result);
        Assert.NotEqual(first.Hash, PipelineGuard.LatestOf(Task(view.Task.TaskId), ArtifactKinds.TechnicalPlan)!.Hash);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Conhecimento
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task O_conhecimento_aprovado_e_a_decisao_da_entrega_viram_artefato_e_so_isso_conta()
    {
        var view = Create("ABC-1");
        Deliver("ABC-1", new ContextDeliverySource("code", "file", "src/app.txt#L1", "0123456789abcdef", ContextClassifications.Discovered, "current", null));

        var without = await Sync(view.Task.TaskId, ArtifactSources.ContextKnowledge);
        Assert.Equal(("pending", PipelineErrors.SourceNotFound), (without.Result, without.Code));
        Assert.Empty(Task(view.Task.TaskId).Artifacts);

        _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
        var delivery = Deliver("ABC-1",
            new ContextDeliverySource("knowledge", "doc", "docs/frete.md", "aaaaaaaaaaaaaaaa", ContextClassifications.Approved, "current", null),
            new ContextDeliverySource("knowledge", "doc", "docs/rascunho.md", "bbbbbbbbbbbbbbbb", ContextClassifications.Discovered, "current", null),
            new ContextDeliverySource("decisions", "decision", "dec-0123456789ab", "cccccccccccccccc", ContextClassifications.Approved, "current", null));
        var found = await Sync(view.Task.TaskId, ArtifactSources.ContextKnowledge);
        var again = await Sync(view.Task.TaskId, ArtifactSources.ContextKnowledge);

        Assert.Equal(("registered", "unchanged"), (found.Result, again.Result));
        var artifact = Only(Task(view.Task.TaskId), ArtifactKinds.KnowledgeRefs);
        Assert.Equal((ArtifactBasis.Observed, ArtifactSources.ContextKnowledge, delivery.Id), (artifact.Basis, artifact.Source, artifact.Ref));
        Assert.Equal(("1", "1"), (artifact.Facts["knowledge"], artifact.Facts["decisions"]));
        Assert.Matches("^[0-9a-f]{64}$", artifact.Hash);
    }

    [Fact]
    public async Task Sem_entrega_de_contexto_nem_conhecimento_nem_impacto_tem_fonte()
    {
        var view = Create("ABC-1");

        var knowledge = await Sync(view.Task.TaskId, ArtifactSources.ContextKnowledge);
        var impact = await Sync(view.Task.TaskId, ArtifactSources.ContextImpact);

        Assert.Equal(("pending", PipelineErrors.SourceNotFound), (knowledge.Result, knowledge.Code));
        // O leitor deste teste não tem o mapa de dependentes: a fonte fica indisponível, e o motivo diz qual é.
        Assert.Equal("pending", impact.Result);
        Assert.False(string.IsNullOrWhiteSpace(impact.Detail));
        Assert.Empty(Task(view.Task.TaskId).Artifacts);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Mudança
    // ------------------------------------------------------------------------------------------------------------------------------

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

    [Fact]
    public async Task A_mudanca_vem_do_git_da_branch_da_tarefa_commit_e_worktree_e_sem_mudanca_nao_ha_artefato()
    {
        var view = Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);
        const string branch = "spock/fix/abc-1-frete";
        var noBranch = await Sync(view.Task.TaskId, ArtifactSources.BranchChanges);
        Assert.Equal(("pending", PipelineErrors.SourceNotFound), (noBranch.Result, noBranch.Code));

        var env = await _environments.PrepareAsync(_projectId, branch, "TAREFA: ABC-1\n", CancellationToken.None);
        Assert.Equal("registered", (await Sync(view.Task.TaskId, ArtifactSources.TaskEnvironment, branch)).Result);
        var untouched = await Sync(view.Task.TaskId, ArtifactSources.BranchChanges);
        Assert.Equal(("pending", PipelineErrors.SourceNotFound), (untouched.Result, untouched.Code));
        Assert.Contains("não tem mudança", untouched.Detail);

        File.WriteAllText(Path.Combine(env.WorktreePath!, "src", "app.txt"), "feito\n");
        var uncommitted = await Sync(view.Task.TaskId, ArtifactSources.BranchChanges);
        var first = Only(Task(view.Task.TaskId), ArtifactKinds.ChangeSet);
        Assert.Equal("registered", uncommitted.Result);
        Assert.Equal(("0", "1"), (first.Facts["committed"], first.Facts["uncommitted"]));

        GitIn(env.WorktreePath!, "commit", "-q", "-am", "frete");
        var committed = await Sync(view.Task.TaskId, ArtifactSources.BranchChanges);
        var again = await Sync(view.Task.TaskId, ArtifactSources.BranchChanges);

        Assert.Equal(("registered", "unchanged"), (committed.Result, again.Result));
        var latest = PipelineGuard.LatestOf(Task(view.Task.TaskId), ArtifactKinds.ChangeSet)!;
        Assert.Equal(("1", "0"), (latest.Facts["committed"], latest.Facts["uncommitted"]));
        Assert.NotEqual(first.Hash, latest.Hash);
        Assert.Equal((ArtifactBasis.Observed, ArtifactSources.BranchChanges, PipelineActors.Engine, branch), (latest.Basis, latest.Source, latest.RegisteredBy, latest.Ref));
        Assert.Matches("^[0-9a-f]{64}$", latest.Hash);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Testes e juízes
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Sem_a_revisao_da_tarefa_testes_e_juizes_nao_tem_o_que_ler()
    {
        var view = Create("ABC-1");

        var tests = await Sync(view.Task.TaskId, ArtifactSources.ReviewTests);
        var judges = await Sync(view.Task.TaskId, ArtifactSources.ReviewJudges);

        Assert.All(new[] { tests, judges }, item => Assert.Equal("pending", item.Result));
        Assert.All(new[] { tests, judges }, item => Assert.Contains("revisão", item.Detail));
        Assert.Empty(Task(view.Task.TaskId).Artifacts);
    }

    [Fact]
    public async Task Os_testes_so_valem_quando_a_revisao_observou_a_execucao_e_o_resultado_e_o_que_rodou()
    {
        var view = Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);
        SaveReview("rev-000000000001", "ABC-1");
        await RegisterReview(view.Task.TaskId, "rev-000000000001");

        var notRun = await Sync(view.Task.TaskId, ArtifactSources.ReviewTests);
        Assert.Equal(("pending", PipelineErrors.SourceNotFound), (notRun.Result, notRun.Code));
        Assert.Contains("tests_not_observed", notRun.Detail);

        SaveReview("rev-000000000001", "ABC-1", gates: [TestGate(GateStates.Failed, 1)]);
        var failed = await Sync(view.Task.TaskId, ArtifactSources.ReviewTests);
        Assert.Equal("registered", failed.Result);
        Assert.Equal(("failed", "1", "1"), (Only(Task(view.Task.TaskId), ArtifactKinds.TestReport).Facts[FactKeys.Result], Only(Task(view.Task.TaskId), ArtifactKinds.TestReport).Facts["runs"], Only(Task(view.Task.TaskId), ArtifactKinds.TestReport).Facts["failed"]));
    }

    [Fact]
    public async Task Testes_que_passaram_viram_artefato_observado_com_hash_e_repetir_nao_duplica()
    {
        var view = Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);
        SaveReview("rev-000000000001", "ABC-1", gates: [TestGate(GateStates.Passed, 0)]);
        await RegisterReview(view.Task.TaskId, "rev-000000000001");

        var first = await Sync(view.Task.TaskId, ArtifactSources.ReviewTests);
        var again = await Sync(view.Task.TaskId, ArtifactSources.ReviewTests);

        Assert.Equal(("registered", "unchanged"), (first.Result, again.Result));
        var artifact = Only(Task(view.Task.TaskId), ArtifactKinds.TestReport);
        Assert.Equal((ArtifactBasis.Observed, ArtifactSources.ReviewTests, PipelineActors.Engine, "rev-000000000001"), (artifact.Basis, artifact.Source, artifact.RegisteredBy, artifact.Ref));
        Assert.Equal("passed", artifact.Facts[FactKeys.Result]);
        Assert.Matches("^[0-9a-f]{64}$", artifact.Hash);
    }

    [Fact]
    public async Task O_juiz_deterministico_basta_vem_marcado_como_tal_e_o_que_nao_rodou_nao_e_contado()
    {
        var view = Create("ABC-1");
        SaveReview("rev-000000000001", "ABC-1", judges: [Judge(JudgeIds.Final, ReviewVerdicts.NotRun)]);
        await RegisterReview(view.Task.TaskId, "rev-000000000001");
        var none = await Sync(view.Task.TaskId, ArtifactSources.ReviewJudges);
        Assert.Equal(("pending", PipelineErrors.SourceNotFound), (none.Result, none.Code));

        SaveReview("rev-000000000001", "ABC-1", judges: [Judge("security", ReviewVerdicts.Approved), Judge("requirements", ReviewVerdicts.NotRun), Judge(JudgeIds.Final, ReviewVerdicts.Approved)]);
        var first = await Sync(view.Task.TaskId, ArtifactSources.ReviewJudges);
        var again = await Sync(view.Task.TaskId, ArtifactSources.ReviewJudges);

        Assert.Equal(("registered", "unchanged"), (first.Result, again.Result));
        var artifact = Only(Task(view.Task.TaskId), ArtifactKinds.JudgeVerdict);
        Assert.Equal((ArtifactBasis.Observed, ArtifactSources.ReviewJudges, PipelineActors.Engine), (artifact.Basis, artifact.Source, artifact.RegisteredBy));
        Assert.Equal(("deterministic", "2", "1", "0"), (artifact.Facts["independence"], artifact.Facts["ran"], artifact.Facts["not_run"], artifact.Facts["model"]));
        Assert.Matches("^[0-9a-f]{64}$", artifact.Hash);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Evals do Harness
    // ------------------------------------------------------------------------------------------------------------------------------

    private async Task<PipelineTaskView> TaskWithChange()
    {
        var view = Create("ABC-1", TaskKinds.Security, TaskRisks.High);
        await _service.RegisterAsync(new PipelineRegisterRequest(_projectId, view.Task.TaskId, StepIds.Implementation, ArtifactSources.Declared, PipelineActors.Agent, new string('c', 64), "chg-1",
            new Dictionary<string, string>(), null, null, null, null, null, null, null), CancellationToken.None);
        return view;
    }

    [Fact]
    public async Task Sem_validacao_do_harness_o_eval_nao_foi_executado_e_o_motivo_aponta_o_metodo_existente()
    {
        var view = await TaskWithChange();

        var item = await Sync(view.Task.TaskId, ArtifactSources.HarnessEvals);

        Assert.Equal(("pending", PipelineErrors.EvalNotRun), (item.Result, item.Code));
        Assert.Contains("eval não executado", item.Detail);
        Assert.Contains("harness.validate", item.Detail);
        Assert.DoesNotContain(Task(view.Task.TaskId).Artifacts, artifact => artifact.Kind == ArtifactKinds.EvalReport);
    }

    [Fact]
    public async Task Validacao_anterior_a_mudanca_nao_vale_e_depois_dela_vira_artefato_com_o_resultado_dos_evals()
    {
        SaveEvals("run-000000000001", _clock.UtcNow, ("EV-CONFIG-001", "Passed", true));
        _clock.UtcNow = _clock.UtcNow.AddHours(1);
        var view = await TaskWithChange();
        var stale = await Sync(view.Task.TaskId, ArtifactSources.HarnessEvals);
        Assert.Equal(("pending", PipelineErrors.EvalNotRun), (stale.Result, stale.Code));
        Assert.Contains("anterior ao registro da mudança", stale.Detail);

        SaveEvals("run-000000000002", _clock.UtcNow.AddHours(1), ("EV-CONFIG-001", "Passed", true), ("EV-LOCK-001", "Passed", true), ("EV-REG-001", "NotRun", false));
        var first = await Sync(view.Task.TaskId, ArtifactSources.HarnessEvals);
        var again = await Sync(view.Task.TaskId, ArtifactSources.HarnessEvals);

        Assert.Equal(("registered", "unchanged"), (first.Result, again.Result));
        var artifact = Only(Task(view.Task.TaskId), ArtifactKinds.EvalReport);
        Assert.Equal((ArtifactBasis.Observed, ArtifactSources.HarnessEvals, PipelineActors.Engine, "run-000000000002"), (artifact.Basis, artifact.Source, artifact.RegisteredBy, artifact.Ref));
        Assert.Equal(("passed", "project", "2", "0", "0"), (artifact.Facts[FactKeys.Result], artifact.Facts["scope"], artifact.Facts["passed"], artifact.Facts["failed"], artifact.Facts["not_run"]));
        Assert.Matches("^[0-9a-f]{64}$", artifact.Hash);
    }

    [Theory]
    [InlineData("Failed", "failed")]
    [InlineData("Blocked", "failed")]
    [InlineData("NotRun", "incomplete")]
    public async Task Eval_obrigatorio_que_falhou_ou_nao_rodou_nunca_vira_passou(string status, string expected)
    {
        _clock.UtcNow = _clock.UtcNow.AddHours(1);
        var view = await TaskWithChange();
        SaveEvals("run-000000000003", _clock.UtcNow.AddHours(1), ("EV-CONFIG-001", "Passed", true), ("EV-LOCK-001", status, true));

        await Sync(view.Task.TaskId, ArtifactSources.HarnessEvals);

        Assert.Equal(expected, Only(Task(view.Task.TaskId), ArtifactKinds.EvalReport).Facts[FactKeys.Result]);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // O que o agente ainda declara e o mapa do ciclo
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Viabilidade_e_plano_tecnico_tem_fonte_no_spock_e_vem_antes_do_que_depende_deles()
    {
        var feeds = PipelineCycle.Feeds.Select(feed => feed.StepId).ToList();

        Assert.True(feeds.IndexOf(StepIds.Feasibility) < feeds.IndexOf(StepIds.Knowledge));
        Assert.True(feeds.IndexOf(StepIds.Risk) < feeds.IndexOf(StepIds.TechPlan));
        Assert.True(feeds.IndexOf(StepIds.TechPlan) < feeds.IndexOf(StepIds.PlanValidation));
        var withSource = feeds.ToHashSet();
        Assert.All(new[] { StepIds.Feasibility, StepIds.TechPlan, StepIds.Knowledge, StepIds.Impact, StepIds.Risk, StepIds.Implementation, StepIds.Tests, StepIds.Judges, StepIds.Evals }, step => Assert.Contains(step, withSource));
        Assert.Equal(PipelineCycle.Feeds.Count, PipelineCycle.Feeds.Select(feed => feed.Source).Distinct().Count());
    }

    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData("risk_rules; drop")]
    [InlineData("RISK_RULES")]
    [InlineData("")]
    [InlineData("harness_evals\0")]
    public async Task Fonte_hostil_nas_novas_leituras_e_recusada_antes_de_ler_qualquer_coisa(string source)
    {
        var view = Create("ABC-1");

        var error = await Assert.ThrowsAsync<EngineException>(() => _cycle.SyncAsync(_projectId, view.Task.TaskId, null, [source], null, CancellationToken.None));

        Assert.Equal("INVALID_PARAMS", error.Code);
        Assert.Empty(Task(view.Task.TaskId).Artifacts);
    }

    [Fact]
    public async Task Ler_todas_as_fontes_de_um_projeto_vazio_nao_inventa_artefato_e_cada_item_diz_o_motivo()
    {
        var view = Create("ABC-1");

        var outcome = await _cycle.SyncAsync(_projectId, view.Task.TaskId, null, null, null, CancellationToken.None);

        Assert.Equal(PipelineCycle.Feeds.Count, outcome.Items.Count);
        Assert.All(outcome.Items, item => Assert.Equal("pending", item.Result));
        Assert.All(outcome.Items, item => Assert.False(string.IsNullOrWhiteSpace(item.Detail)));
        Assert.Empty(outcome.View.Task.Artifacts);
        Assert.All(outcome.View.Task.Steps, step => Assert.NotEqual(StepStates.Done, step.State));
    }
}
