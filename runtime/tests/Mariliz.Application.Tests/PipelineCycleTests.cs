using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Planning;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Pipeline;
using Mariliz.Infrastructure.Planning;

namespace Mariliz.Application.Tests;

// O ciclo ligado (EP-15): abrir a tarefa, ler os adaptadores sob demanda, registrar o que o agente declara e carimbar o traceId. Serviços, arquivos e git
// reais (o mesmo FilePipelineStore, o mesmo PipelineService); o que não existe aqui é o agente de verdade e o Jira/GitHub de verdade.
public sealed class PipelineCycleTests : IDisposable
{
    private static readonly string Hash = new('c', 64);

    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly FakeClock _clock = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly FilePipelineStore _store;
    private readonly FileContextDeliveryStore _deliveries;
    private readonly FileReviewStore _reviews;
    private readonly FilePlanStore _plans;
    private readonly MemoryAudit _audit = new();
    private readonly PipelineService _service;
    private readonly PipelineCycle _cycle;
    private readonly PipelineAgentPort _agent;
    private readonly PlanningService _planning;

    public PipelineCycleTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _store = new FilePipelineStore(_project.DataDir);
        _deliveries = new FileContextDeliveryStore(_project.DataDir);
        _reviews = new FileReviewStore(_project.DataDir);
        _plans = new FilePlanStore(_project.DataDir);
        var environments = new TaskEnvironmentService(_workspace, new SystemProcessRunner(), new LocalProjectFilesFactory(), new LocalFileSystem(), _project.DataDir, _clock);
        var delivery = new DeliveryEvaluationService(_workspace, new GitChangeReader(new SystemProcessRunner(), new LocalProjectFilesFactory()), _reviews,
            new ReviewDecisionService(_workspace, _reviews, _clock, new MemoryAudit()), new LocalProjectFilesFactory());
        var reader = new PipelineEvidenceReader(_deliveries, _reviews, delivery, environments, _plans);
        _service = new PipelineService(_workspace, _store, _clock, reader, _plans);
        var trail = new PipelineTrail(_audit);
        _cycle = new PipelineCycle(_service, _store, new PipelineAttachments(_store, _clock), trail, _clock, _plans);
        _agent = new PipelineAgentPort(_service, trail);
        _planning = new PlanningService(_workspace, new ProjectPlanningSignals(_workspace, new TestFilesFactory(), new SystemProcessRunner()), _plans, _clock);
    }

    public void Dispose() => _project.Dispose();

    private static StepFor Step(PipelineTaskView view, string id) => new(view.Task.Steps.Single(step => step.Id == id));

    private readonly record struct StepFor(PipelineStep Value)
    {
        public string State => Value.State;
    }

    private ContextDeliveryRecord Deliver(string taskKey)
    {
        var at = _clock.UtcNow;
        var record = new ContextDeliveryRecord(ContextDeliveryIds.New(at), at, _projectId, ContextIntents.Bootstrap, null, new ContextDestination(ContextChannels.Cli),
            ContextConsumer.Ide, "ctx-abc", null, 4000, 1490, "tiktoken", at, false, "0123456789abcdef",
            [new ContextDeliverySource("code", "file", "ref", "0123456789abcdef", "inferred", "current", null)], 0, TaskKey: taskKey);
        _deliveries.Append(record);
        return record;
    }

    private async Task<PlanRecordHandle> ApprovedPlan(params string[] keys)
    {
        _project.Write("src/Billing/Invoice.cs", "class Invoice {}\n");
        const string text = "Descrição suficiente para o planejamento.\n\nCritérios de aceite:\n- a nota sai certa\n- o total confere\nMexe em src/Billing/Invoice.cs.";
        PlanItemInput Item(string key) => new(key, $"Tarefa {key}", "Task", "Medium", "To Do", StatusCategories.Todo, text, [], [], null, [], [], ["a nota sai certa"]);
        var plan = (await _planning.AnalyzeAsync(_projectId, new PlanInput([.. keys.Select(Item)], new PlanOptions(keys.Length, [])), null, null, CancellationToken.None)).Plan;
        return new PlanRecordHandle(plan.PlanId, plan.ContentHash);
    }

    private sealed record PlanRecordHandle(string PlanId, string ContentHash);

    private List<JsonObject> Progress() => [.. _audit.Entries.Where(entry => entry.Action == AuditActions.PipelineProgress).Select(entry => JsonNode.Parse(entry.Detail)!.AsObject())];

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Criação
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Abrir_o_pedido_a_partir_de_um_Boot_grava_o_bootId_no_rastro_ao_lado_da_execucao()
    {
        var opening = _cycle.Open(_projectId, "ABC-9", "Calcular o frete", "run-1", bootId: "boot-0123456789ab");

        Assert.Null(opening.Warning);
        var progress = Progress().Last();
        Assert.Equal("boot-0123456789ab", progress["bootId"]!.GetValue<string>());
        Assert.Equal("run-1", progress["runId"]!.GetValue<string>());
        Assert.Equal(opening.TaskId, progress["traceId"]!.GetValue<string>());
    }

    [Fact]
    public void Abrir_o_pedido_cria_a_tarefa_uma_vez_e_devolve_a_mesma_depois()
    {
        var first = _cycle.Open(_projectId, "ABC-1", "Calcular o frete", "run-1");
        var again = _cycle.Open(_projectId, "abc-1", "Calcular o frete", "run-2");

        Assert.True(first.Created);
        Assert.False(again.Created);
        Assert.Null(first.Warning);
        Assert.Equal(first.TaskId, again.TaskId);
        Assert.Single(_service.List(_projectId, null));
        Assert.StartsWith("tsk-", first.TaskId);
    }

    [Fact]
    public void Falha_ao_abrir_vira_aviso_e_nunca_excecao_mas_projeto_nao_autorizado_e_recusado()
    {
        var badKey = _cycle.Open(_projectId, "isso não é uma chave", null, null);

        Assert.Null(badKey.TaskId);
        Assert.NotNull(badKey.Warning);
        Assert.Empty(_service.List(_projectId, null));
        Assert.Equal("PROJECT_NOT_AUTHORIZED", Assert.Throws<EngineException>(() => _cycle.Open("p-000000000000", "ABC-1", null, null)).Code);
    }

    [Fact]
    public async Task O_plano_aprovado_abre_uma_tarefa_por_item_ligada_a_versao_e_repetir_nao_duplica()
    {
        var plan = await ApprovedPlan("ABC-1", "ABC-2");

        Assert.Empty(await _cycle.OpenForPlanAsync(_projectId, plan.PlanId, 1, CancellationToken.None));
        Assert.Empty(_service.List(_projectId, null));

        _planning.Approve(_projectId, plan.PlanId, 1, plan.ContentHash);
        var opened = await _cycle.OpenForPlanAsync(_projectId, plan.PlanId, 1, CancellationToken.None);
        var again = await _cycle.OpenForPlanAsync(_projectId, plan.PlanId, 1, CancellationToken.None);

        Assert.Equal(2, opened.Count);
        Assert.All(opened, item => Assert.True(item.Created));
        Assert.All(again, item => Assert.False(item.Created));
        Assert.Equal(opened.Select(item => item.TaskId), again.Select(item => item.TaskId));
        var tasks = _service.List(_projectId, null);
        Assert.Equal(2, tasks.Count);
        foreach (var summary in tasks)
        {
            var view = _service.Get(_projectId, summary.TaskId, null);
            Assert.Equal((plan.PlanId, 1), (view.Task.Plan!.PlanId, view.Task.Plan.Version));
            // O plano aprovado é lido do registro (observado): o passo da pessoa avança com a decisão dela, nada mais.
            var validation = Assert.Single(view.Task.Artifacts, item => item.Kind == ArtifactKinds.PlanApproval);
            Assert.Equal((ArtifactBasis.Observed, ArtifactSources.Plan), (validation.Basis, validation.Source));
        }
    }

    [Fact]
    public async Task Plano_inexistente_ou_com_id_hostil_nao_abre_tarefa()
    {
        Assert.Empty(await _cycle.OpenForPlanAsync(_projectId, "pln-000000000000", 1, CancellationToken.None));
        Assert.Empty(await _cycle.OpenForPlanAsync(_projectId, "../x", 1, CancellationToken.None));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Adaptadores
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Sem_artefato_o_passo_nao_avanca_e_o_que_nao_tem_produtor_fica_pendente()
    {
        var opening = _cycle.Open(_projectId, "ABC-1", null, null);

        var sync = await _cycle.SyncAsync(_projectId, opening.TaskId, null, null, null, CancellationToken.None);

        Assert.All(sync.Items, item => Assert.NotEqual("registered", item.Result));
        Assert.All(sync.Items, item => Assert.False(item.Advanced));
        Assert.All(sync.View.Task.Steps, step => Assert.NotEqual(StepStates.Done, step.State));
        Assert.Empty(sync.View.Task.Artifacts);
        Assert.Equal(PipelineCycle.Feeds.Count, sync.Items.Count);
    }

    [Fact]
    public async Task Tarefa_sem_plano_aprovado_diz_que_falta_o_plano_e_nao_pede_um_id_ao_usuario()
    {
        var opening = _cycle.Open(_projectId, "ABC-1", null, null);

        var sync = await _cycle.SyncAsync(_projectId, opening.TaskId, null, [ArtifactSources.Plan], null, CancellationToken.None);

        var item = Assert.Single(sync.Items);
        Assert.Equal("pending", item.Result);
        Assert.Equal(PipelineErrors.SourceNotFound, item.Code);
        Assert.DoesNotContain("sourceId", item.Detail ?? string.Empty);
        Assert.Contains("plano", item.Detail ?? string.Empty);
    }

    [Fact]
    public async Task A_entrega_de_contexto_vira_artefato_observado_com_o_hash_e_o_passo_anterior_avanca_so_com_o_seu_artefato()
    {
        var opening = _cycle.Open(_projectId, "ABC-1", null, null);
        var delivery = Deliver("ABC-1");

        var sync = await _cycle.SyncAsync(_projectId, opening.TaskId, null, [ArtifactSources.ContextDelivery], null, CancellationToken.None);

        var item = Assert.Single(sync.Items);
        Assert.Equal("registered", item.Result);
        var artifact = Assert.Single(sync.View.Task.Artifacts);
        Assert.Equal((ArtifactBasis.Observed, ArtifactSources.ContextDelivery, delivery.PackageHash, PipelineActors.Engine), (artifact.Basis, artifact.Source, artifact.Hash, artifact.RegisteredBy));
        // A ordem do ciclo vale: sem o intake concluído, o contexto não passa de registrado.
        Assert.Equal(StepStates.Pending, Step(sync.View, StepIds.Context).State);
        Assert.False(item.Advanced);

        var again = await _cycle.SyncAsync(_projectId, opening.TaskId, null, [ArtifactSources.ContextDelivery], null, CancellationToken.None);
        Assert.Equal("unchanged", Assert.Single(again.Items).Result);
        Assert.Single(again.View.Task.Artifacts);
    }

    [Fact]
    public async Task Fonte_invalida_e_branch_hostil_sao_recusadas_antes_de_ler_qualquer_coisa()
    {
        var opening = _cycle.Open(_projectId, "ABC-1", null, null);

        var source = await Assert.ThrowsAsync<EngineException>(() => _cycle.SyncAsync(_projectId, opening.TaskId, null, ["declared"], null, CancellationToken.None));
        var branch = await Assert.ThrowsAsync<EngineException>(() => _cycle.SyncAsync(_projectId, opening.TaskId, null, null, "--upload-pack=x; rm -rf /", CancellationToken.None));
        var missing = await Assert.ThrowsAsync<EngineException>(() => _cycle.SyncAsync(_projectId, "tsk-000000000000", null, null, null, CancellationToken.None));

        Assert.Equal("INVALID_PARAMS", source.Code);
        Assert.Equal("INVALID_PARAMS", branch.Code);
        Assert.Equal(PipelineErrors.NotFound, missing.Code);
    }

    [Fact]
    public async Task O_estado_gravado_sobrevive_a_reabrir_o_app()
    {
        var opening = _cycle.Open(_projectId, "ABC-1", null, null);
        Deliver("ABC-1");
        await _cycle.SyncAsync(_projectId, opening.TaskId, null, [ArtifactSources.ContextDelivery], null, CancellationToken.None);
        var before = _service.Get(_projectId, opening.TaskId, null);

        // Outra instância sobre a mesma pasta de dados: o que o app lê ao abrir.
        var reopened = new PipelineService(_workspace, new FilePipelineStore(_project.DataDir), _clock).Get(_projectId, opening.TaskId, null);

        Assert.Equal(before.Task.Artifacts.Select(item => (item.Id, item.Hash, item.Basis)), reopened.Task.Artifacts.Select(item => (item.Id, item.Hash, item.Basis)));
        Assert.Equal(before.Status, reopened.Status);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Agente (spock_task_status / spock_task_register)
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void O_status_mostra_os_dezesseis_passos_quem_alimenta_cada_um_e_o_que_o_agente_pode_registrar()
    {
        var opening = _cycle.Open(_projectId, "ABC-1", null, null);

        var status = _agent.Status(_projectId, opening.TaskId, null);

        Assert.Equal(PipelineCatalog.All.Count, status.Steps.Count);
        Assert.Equal(StepFeeds.PersonDecides, status.Steps.Single(step => step.Id == StepIds.PlanValidation).Feed);
        Assert.Equal(StepFeeds.SpockObserves, status.Steps.Single(step => step.Id == StepIds.Judges).Feed);
        Assert.Equal(StepFeeds.SpockObserves, status.Steps.Single(step => step.Id == StepIds.Feasibility).Feed);
        Assert.Equal(StepFeeds.SpockObserves, status.Steps.Single(step => step.Id == StepIds.TechPlan).Feed);
        Assert.DoesNotContain(status.Steps, step => step.Feed == StepFeeds.NoProducer);
        Assert.Equal(StepFeeds.SpockObserves, status.Steps.Single(step => step.Id == StepIds.Context).Feed);
        Assert.All(status.Steps.Where(step => step.AgentMayRegister), step => Assert.Contains(step.Id, AgentTaskPolicy.RegistrableSteps));
        Assert.DoesNotContain(StepIds.PlanValidation, status.Next);
        Assert.DoesNotContain(StepIds.Evidence, status.Next);
    }

    [Fact]
    public async Task O_agente_nao_registra_decisao_nem_passo_do_spock_nem_fato_fora_da_lista()
    {
        var opening = _cycle.Open(_projectId, "ABC-1", null, null);
        var none = new Dictionary<string, string>();

        foreach (var step in new[] { StepIds.PlanValidation, StepIds.Evidence, StepIds.Judges, StepIds.Evals, StepIds.Context, StepIds.CodeReview, StepIds.Risk, StepIds.Intake })
        {
            var error = await Assert.ThrowsAsync<EngineException>(() => _agent.RegisterAsync(_projectId, opening.TaskId, null, step, Hash, "r", none, null, null, null, CancellationToken.None));
            Assert.Equal(AgentTaskPolicy.NotAllowed, error.Code);
        }

        var nonexistent = await Assert.ThrowsAsync<EngineException>(() => _agent.RegisterAsync(_projectId, opening.TaskId, null, "passo_que_nao_existe", Hash, "r", none, null, null, null, CancellationToken.None));
        Assert.Equal("INVALID_PARAMS", nonexistent.Code);
        var fact = await Assert.ThrowsAsync<EngineException>(() => _agent.RegisterAsync(_projectId, opening.TaskId, null, StepIds.Feasibility, Hash, "r",
            new Dictionary<string, string> { ["decision"] = "approved" }, null, null, null, CancellationToken.None));
        Assert.Equal("INVALID_PARAMS", fact.Code);
        Assert.Empty(_service.Get(_projectId, opening.TaskId, null).Task.Artifacts);
    }

    [Fact]
    public async Task O_registro_do_agente_nunca_vira_observado_e_o_rastro_leva_o_traceId_sem_conteudo()
    {
        var opening = _cycle.Open(_projectId, "ABC-1", null, null);
        // Os passos da frente precisam estar concluídos para o plano técnico poder fechar: aqui basta ver o artefato declarado.
        var outcome = await _agent.RegisterAsync(_projectId, opening.TaskId, null, StepIds.Feasibility, Hash, "viab-1",
            new Dictionary<string, string> { ["feasible"] = "yes" }, null, null, null, CancellationToken.None);

        var task = _service.Get(_projectId, opening.TaskId, null).Task;
        var artifact = Assert.Single(task.Artifacts);
        Assert.Equal((ArtifactBasis.Declared, PipelineActors.Agent, Hash), (artifact.Basis, artifact.RegisteredBy, artifact.Hash));
        Assert.Equal(opening.TaskId, outcome.TaskId);
        Assert.False(outcome.Advanced);

        var trail = Progress();
        Assert.NotEmpty(trail);
        Assert.All(trail, entry => Assert.Equal(opening.TaskId, entry[PipelineTrail.TraceIdKey]!.GetValue<string>()));
        Assert.Contains(trail, entry => entry["outcome"]?.GetValue<string>() == "registered" && entry["basis"]?.GetValue<string>() == ArtifactBasis.Declared);
        Assert.DoesNotContain(_audit.Entries, entry => entry.Detail.Contains("viab-1", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Passagem ao agente
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void O_handoff_vira_artefato_auxiliar_com_hash_estavel_e_sem_texto_do_pedido()
    {
        var opening = _cycle.Open(_projectId, "ABC-1", "pedido com senha=SEGREDO-123 no texto", null);

        var first = _cycle.RecordHandoff(_projectId, opening.TaskId, null, "claude");
        var again = _cycle.RecordHandoff(_projectId, opening.TaskId, null, "claude");

        Assert.True(first is { Registered: true, Changed: true });
        Assert.True(again is { Registered: true, Changed: false });
        var task = _service.Get(_projectId, opening.TaskId, null).Task;
        var handoff = Assert.Single(task.Artifacts, item => item.Kind == AuxiliaryArtifactKinds.AgentHandoff);
        Assert.Matches("^[0-9a-f]{64}$", handoff.Hash);
        Assert.Equal("claude", handoff.Facts["agent"]);
        Assert.DoesNotContain(task.Artifacts, item => item.Facts.Values.Any(value => value.Contains("SEGREDO", StringComparison.Ordinal)));
        Assert.DoesNotContain(_audit.Entries, entry => entry.Detail.Contains("SEGREDO", StringComparison.Ordinal));
        _cycle.RecordHandoff(_projectId, opening.TaskId, null, "x; rm -rf");
        Assert.DoesNotContain(_service.Get(_projectId, opening.TaskId, null).Task.Artifacts, item => item.Facts.Values.Any(value => value.Contains("rm -rf", StringComparison.Ordinal)));
    }
}
