using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Protocol;
using Mariliz.Application.Readiness;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Pipeline;
using Mariliz.Infrastructure.Readiness;

namespace Mariliz.Application.Tests;

// O serviço de ponta a ponta no motor: o ticket vem do que o Jira ou o GitHub já sincronizaram, as rodadas ficam em disco e nada libera a tarefa
// enquanto houver pergunta bloqueante aberta. O que não se prova aqui: a tela, e a leitura de um ticket de verdade.
public sealed class TaskReadinessServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
    private const string Key = "APP-7";
    private readonly IntegrationHarness _h = new();

    public TaskReadinessServiceTests() => _h.Clock.UtcNow = Now;

    public void Dispose() => _h.Dispose();

    private TaskReadinessService Service() => new(_h.Workspace, _h.Hub, new FileReadinessStore(_h.DataDir), _h.Clock);

    private async Task Link(string key, string title, string description, string? criteria = null, bool withDetail = true, WorkItemDetail? detail = null)
    {
        var link = await _h.LinkGitHubAsync();
        var data = new SyncedData();
        var item = new WorkItem(DataKinds.Issues, key, title, "Story", "To Do", StatusCategories.Todo, ["ana"], [], Now.AddDays(-5), Now.AddDays(-1), null, null, null,
            "https://jira.test/browse/" + key, [], Description: description,
            Detail: withDetail ? detail ?? new WorkItemDetail(Comments: [], AcceptanceCriteriaField: criteria is null ? null : new WorkItemCustomField("customfield_1", criteria)) : null);
        data.Upsert(item, Now);
        data.Record(new SyncExecution("sync-0000000000aa", Now, Now, SyncStatus.Succeeded, false, 1, 1, 1, 0, 0, null));
        new FileSyncedDataStore(_h.DataDir).Write(_h.ProjectId, link.Id, data);
    }

    private Task RiskyTicket() => Link(Key, "Alterar o endpoint de pedidos e a migração das colunas",
        "Alterar o endpoint de pedidos e criar a migração das colunas da tabela de pedidos para guardar o canal de venda.");

    private Task BroadTicket() => Link(Key, "Alterar o endpoint de pedidos e a migração das colunas",
        "Alterar o endpoint de pedidos e criar a migração das colunas da tabela de pedidos, ponta a ponta, em todos os módulos, para guardar o canal de venda.");

    private static ReadinessAnswerInput Say(string text) => new(text, ReadinessOwners.Analyst, "Ana do negócio", null);

    [Fact]
    public async Task Avaliar_uma_tarefa_de_risco_a_deixa_impedida_com_rodada_gravada_e_o_portao_barra()
    {
        await RiskyTicket();
        var service = Service();

        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);

        Assert.Equal(ReadinessStates.Blocked, view.State);
        Assert.True(view.BlockingOpen >= 2);
        Assert.Equal(1, view.Round!.Round);
        Assert.Equal(ReadinessTriggers.Initial, view.Round.Trigger);
        Assert.Equal("Alterar o endpoint de pedidos e a migração das colunas", view.Title);
        Assert.False(string.IsNullOrWhiteSpace(view.Summary));
        var gate = service.Status(_h.ProjectId, Key);
        Assert.True(gate.Evaluated);
        Assert.Equal(ReadinessStates.Blocked, gate.State);
        Assert.Equal(view.BlockingOpen, gate.BlockingOpen);
    }

    [Fact]
    public async Task Tarefa_nunca_avaliada_nao_e_inventada_como_impedida_nem_como_implementavel()
    {
        await RiskyTicket();
        var service = Service();

        var view = service.Get(_h.ProjectId, Key);
        var gate = service.Status(_h.ProjectId, Key);

        Assert.Equal(ReadinessStates.NotAssessed, view.State);
        Assert.Equal(ReadinessErrors.NotEvaluated, view.Reason!.Code);
        Assert.Null(view.Round);
        Assert.False(gate.Evaluated);
        Assert.Equal(0, gate.BlockingOpen);
    }

    [Fact]
    public async Task Reavaliar_sem_mudanca_no_ticket_nao_cria_rodada_nova()
    {
        await RiskyTicket();
        var service = Service();
        await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);

        var again = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);

        Assert.Single(again.History);
        Assert.Equal(1, again.Round!.Round);
    }

    [Fact]
    public async Task Resposta_evasiva_fica_na_rodada_seguinte_e_a_tarefa_continua_impedida()
    {
        await RiskyTicket();
        var service = Service();
        var first = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var contract = first.Round!.Questions.Single(question => question.Rule == "contract_unspecified");

        var view = service.Answer(_h.ProjectId, Key, contract.Id, Say("não sei"), "person");

        Assert.Equal(ReadinessStates.Blocked, view.State);
        Assert.Equal(2, view.Round!.Round);
        Assert.Equal(ReadinessTriggers.Answer, view.Round.Trigger);
        var after = view.Round.Questions.Single(question => question.Id == contract.Id);
        Assert.Equal(ReadinessQuestionStatuses.Open, after.Status);
        Assert.False(Assert.Single(after.Answers).Valid);
        Assert.Equal(2, view.History.Count);
    }

    [Fact]
    public async Task Responder_tudo_o_que_bloqueia_libera_e_cada_rodada_diz_o_que_mudou()
    {
        await Link(Key, "Alterar o endpoint de pedidos e a migração das colunas",
            "Alterar o endpoint de pedidos e criar a migração das colunas da tabela de pedidos para guardar o canal de venda.",
            "Dado o pedido novo, quando salvar, então o canal de venda é gravado.");
        var service = Service();
        var first = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        Assert.Equal(ReadinessStates.Blocked, first.State);

        var contract = first.Round!.Questions.Single(question => question.Rule == "contract_unspecified");
        service.Answer(_h.ProjectId, Key, contract.Id,
            Say("O endereço segue POST /api/pedidos, os campos de entrada e de saída continuam os mesmos e os erros voltam em JSON com o código de status."), "person");
        var migration = first.Round.Questions.Single(question => question.Rule == "data_migration_unspecified");
        _h.Clock.UtcNow = Now.AddMinutes(10);
        var final = service.Answer(_h.ProjectId, Key, migration.Id,
            Say("Os registros existentes serão migrados com um backfill noturno e o rollback é restaurar o backup feito antes da migração."), "person");

        Assert.Equal(ReadinessStates.Implementable, final.State);
        Assert.Equal(0, final.BlockingOpen);
        Assert.Equal([1, 2, 3], final.History.Select(item => item.Round));
        Assert.Contains(contract.Id, final.History[1].Closed);
        Assert.Contains(migration.Id, final.History[2].Closed);
        Assert.Equal(Now.AddMinutes(10), final.History[2].At);
        Assert.False(service.Status(_h.ProjectId, Key).BlockingOpen > 0);
    }

    [Fact]
    public async Task Pergunta_obrigatoria_nao_se_dispensa_pelo_metodo_e_a_tarefa_segue_barrada()
    {
        await RiskyTicket();
        var service = Service();
        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var blocking = view.Round!.Questions.First(question => question.Blocking);

        var refused = Assert.Throws<EngineException>(() =>
            service.Dismiss(_h.ProjectId, Key, blocking.Id, "A mudança não expõe nada novo e o time dono já confirmou isso em reunião.", "Ana", "person"));

        Assert.Equal(ReadinessErrors.RequiredNotDismissable, refused.Code);
        var after = service.Get(_h.ProjectId, Key);
        Assert.Equal(ReadinessStates.Blocked, after.State);
        Assert.Equal(view.BlockingOpen, after.BlockingOpen);
        Assert.Equal(1, after.Round!.Round);
        Assert.Equal(ReadinessStates.Blocked, service.Status(_h.ProjectId, Key).State);
    }

    [Fact]
    public async Task Pergunta_opcional_dispensada_com_motivo_vira_rodada_e_nao_mexe_nas_obrigatorias()
    {
        await BroadTicket();
        var service = Service();
        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var optional = view.Round!.Questions.Single(question => question.Rule == "scope_broad");

        var short_ = Assert.Throws<EngineException>(() => service.Dismiss(_h.ProjectId, Key, optional.Id, "não vale", null, "person"));
        _h.Clock.UtcNow = Now.AddMinutes(5);
        var after = service.Dismiss(_h.ProjectId, Key, optional.Id, "O escopo foi fechado com o time de negócio na reunião de planejamento.", "Ana", "person");

        Assert.Equal(ReadinessErrors.ReasonInvalid, short_.Code);
        var dismissed = after.Round!.Questions.Single(question => question.Id == optional.Id);
        Assert.Equal(ReadinessQuestionStatuses.Dismissed, dismissed.Status);
        Assert.Equal(ReadinessTriggers.Dismiss, after.Round.Trigger);
        Assert.Equal(2, after.Round.Round);
        Assert.Contains(optional.Id, after.History[1].Closed);
        Assert.Equal(view.BlockingOpen, after.BlockingOpen);
        Assert.Equal(ReadinessStates.Blocked, after.State);
    }

    private (PipelineService Pipeline, PipelineCycle Cycle, PipelineAgentPort Agent, TaskReadinessService Readiness) PipelineWithGate()
    {
        var readiness = Service();
        var store = new FilePipelineStore(_h.DataDir);
        var pipeline = new PipelineService(_h.Workspace, store, _h.Clock, null, null, readiness);
        var trail = new PipelineTrail(null);
        return (pipeline, new PipelineCycle(pipeline, store, new PipelineAttachments(store, _h.Clock), trail, _h.Clock), new PipelineAgentPort(pipeline, trail), readiness);
    }

    private PipelineTask OpenPipelineTask(PipelineService pipeline) =>
        pipeline.Create(new PipelineCreateRequest(_h.ProjectId, Key, [], null, null, "pedido", null, null, PipelineActors.Person)).View.Task;

    private static PipelineRegisterRequest Declare(string taskId, string stepId) =>
        new("", taskId, stepId, ArtifactSources.Declared, PipelineActors.Person, new string('a', 64), null,
            new Dictionary<string, string>(), null, null, null, null, null, null, null);

    [Fact]
    public async Task Tarefa_impedida_e_recusada_no_handoff_no_ambiente_e_na_porta_do_agente_e_nada_e_registrado()
    {
        await RiskyTicket();
        var (pipeline, cycle, agent, readiness) = PipelineWithGate();
        var task = OpenPipelineTask(pipeline);
        await readiness.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var request = Declare(task.TaskId, StepIds.Workspace) with { ProjectId = _h.ProjectId };

        var handoff = Assert.Throws<EngineException>(() => cycle.RecordHandoff(_h.ProjectId, task.TaskId, null, "claude"));
        var environment = await Assert.ThrowsAsync<EngineException>(() => pipeline.RegisterAsync(request, CancellationToken.None));
        var rebind = await Assert.ThrowsAsync<EngineException>(() => pipeline.RebindEnvironmentAsync(_h.ProjectId, task.TaskId, "spock/feat/app-7-outro", PipelineActors.Engine, CancellationToken.None));
        var mcp = await Assert.ThrowsAsync<EngineException>(() => agent.RegisterAsync(
            _h.ProjectId, task.TaskId, null, StepIds.Implementation, new string('b', 64), null, new Dictionary<string, string>(), null, null, null, CancellationToken.None));
        var sync = await cycle.SyncAsync(_h.ProjectId, task.TaskId, null, [ArtifactSources.TaskEnvironment], null, CancellationToken.None);

        Assert.All(new[] { handoff, environment, rebind, mcp }, error => Assert.Equal(ReadinessErrors.TaskBlocked, error.Code));
        Assert.Contains("pergunta(s) obrigatória(s) sem resposta", handoff.Message);
        var item = Assert.Single(sync.Items);
        Assert.Equal("pending", item.Result);
        Assert.Equal(ReadinessErrors.TaskBlocked, item.Code);
        var artifacts = pipeline.Get(_h.ProjectId, task.TaskId, null).Task.Artifacts;
        Assert.DoesNotContain(artifacts, artifact => artifact.Kind == AuxiliaryArtifactKinds.AgentHandoff);
        Assert.DoesNotContain(artifacts, artifact => artifact.StepId is StepIds.Workspace or StepIds.Implementation);
    }

    [Fact]
    public async Task Respondidas_as_obrigatorias_a_tarefa_e_liberada_para_o_agente_e_para_o_ambiente()
    {
        await Link(Key, "Alterar o endpoint de pedidos e a migração das colunas",
            "Alterar o endpoint de pedidos e criar a migração das colunas da tabela de pedidos para guardar o canal de venda.",
            "Dado o pedido novo, quando salvar, então o canal de venda é gravado.");
        var (pipeline, cycle, _, readiness) = PipelineWithGate();
        var task = OpenPipelineTask(pipeline);
        var first = await readiness.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        Assert.Throws<EngineException>(() => cycle.RecordHandoff(_h.ProjectId, task.TaskId, null, "claude"));

        foreach (var question in first.Round!.Questions.Where(item => item.Blocking))
            readiness.Answer(_h.ProjectId, Key, question.Id, question.Rule == "contract_unspecified"
                ? Say("O endereço segue POST /api/pedidos, os campos de entrada e de saída continuam os mesmos e os erros voltam em JSON com o código de status.")
                : Say("Os registros existentes serão migrados com um backfill noturno e o rollback é restaurar o backup feito antes da migração."), "person");
        var released = readiness.Get(_h.ProjectId, Key);
        var outcome = cycle.RecordHandoff(_h.ProjectId, task.TaskId, null, "claude");
        var environment = await Record.ExceptionAsync(() => pipeline.RegisterAsync(Declare(task.TaskId, StepIds.Workspace) with { ProjectId = _h.ProjectId }, CancellationToken.None));

        Assert.Equal(ReadinessStates.Implementable, released.State);
        Assert.True(outcome.Registered);
        Assert.NotEqual(ReadinessErrors.TaskBlocked, (environment as EngineException)?.Code);
    }

    [Fact]
    public async Task Tarefa_que_nunca_foi_avaliada_nao_e_barrada_porque_o_spock_nao_conhece_pergunta_nenhuma()
    {
        await RiskyTicket();
        var (pipeline, cycle, _, _) = PipelineWithGate();
        var task = OpenPipelineTask(pipeline);

        var outcome = cycle.RecordHandoff(_h.ProjectId, task.TaskId, null, "claude");

        Assert.True(outcome.Registered);
    }

    [Fact]
    public async Task Ticket_que_nao_foi_sincronizado_ou_lido_pela_metade_nao_e_avaliado_e_a_razao_e_dita()
    {
        var service = Service();
        var missing = await service.EvaluateAsync(_h.ProjectId, "ZZZ-1", false, "person", CancellationToken.None);
        Assert.Equal(ReadinessStates.NotAssessed, missing.State);
        Assert.Equal(ReadinessErrors.TicketNotFound, missing.Reason!.Code);

        await Link(Key, "Alterar o endpoint de pedidos", "Alterar o endpoint de pedidos para guardar o canal de venda.", withDetail: false);
        var summaryOnly = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        Assert.Equal(ReadinessStates.NotAssessed, summaryOnly.State);
        Assert.Equal(ReadinessErrors.TicketNotRead, summaryOnly.Reason!.Code);
        Assert.Null(summaryOnly.Round);
    }

    [Fact]
    public async Task Pedir_perguntas_ao_modelo_sem_modelo_configurado_diz_que_esta_indisponivel_e_nao_inventa()
    {
        await RiskyTicket();
        var service = Service();

        var view = await service.EvaluateAsync(_h.ProjectId, Key, true, "person", CancellationToken.None);

        Assert.False(view.ModelConfigured);
        Assert.Equal(ReadinessModelStates.Unavailable, view.Round!.Model.State);
        Assert.Equal("MODEL_NOT_CONFIGURED", view.Round.Model.Code);
        Assert.DoesNotContain(view.Round.Questions, question => question.Origin == ReadinessOrigins.Model);
    }

    [Fact]
    public async Task O_historico_sobrevive_a_um_novo_servico_sobre_a_mesma_pasta()
    {
        await RiskyTicket();
        var first = await Service().EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var contract = first.Round!.Questions.Single(question => question.Rule == "contract_unspecified");
        Service().Answer(_h.ProjectId, Key, contract.Id, Say("não sei"), "person");

        var reopened = Service().Get(_h.ProjectId, Key);

        Assert.Equal(2, reopened.History.Count);
        Assert.Equal(ReadinessStates.Blocked, reopened.State);
        Assert.Equal("person", reopened.History[1].Actor);
    }

    [Fact]
    public async Task Rodada_adulterada_em_disco_e_posta_de_lado_e_as_outras_continuam()
    {
        await RiskyTicket();
        var service = Service();
        var first = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var contract = first.Round!.Questions.Single(question => question.Rule == "contract_unspecified");
        service.Answer(_h.ProjectId, Key, contract.Id, Say("não sei"), "person");
        var second = Directory.EnumerateFiles(Path.Combine(_h.DataDir, "projects", _h.ProjectId, "readiness"), "r0002.json", SearchOption.AllDirectories).Single();
        File.WriteAllText(second, File.ReadAllText(second).Replace("\"blocked\"", "\"implementable\""));

        var reopened = Service().Get(_h.ProjectId, Key);

        Assert.Single(reopened.History);
        Assert.Equal(ReadinessStates.Blocked, reopened.State);
    }

    [Fact]
    public async Task Chave_invalida_e_projeto_desconhecido_sao_recusados()
    {
        var service = Service();

        await Assert.ThrowsAnyAsync<Exception>(() => service.EvaluateAsync(_h.ProjectId, "../x", false, "person", CancellationToken.None));
        await Assert.ThrowsAnyAsync<Exception>(() => service.EvaluateAsync("proj-inexistente", Key, false, "person", CancellationToken.None));
    }

    [Fact]
    public async Task Origem_de_resposta_fora_do_vocabulario_e_recusada()
    {
        await RiskyTicket();
        var service = Service();
        var first = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);

        var error = Assert.Throws<EngineException>(() => service.Answer(_h.ProjectId, Key, first.Round!.Questions[0].Id, new ReadinessAnswerInput("alguma resposta longa o bastante", "chefe", null, null), "person"));

        Assert.Equal(ProtocolErrorCodes.InvalidParams, error.Code);
    }

    [Fact]
    public async Task Os_metodos_do_protocolo_respondem_e_a_leitura_e_aberta_e_a_escrita_exige_pessoa()
    {
        await RiskyTicket();
        var session = new EngineSession("test", integrations: _h.Hub, management: _h.Management, taskReadiness: Service());

        Assert.Equal(MethodRoles.Open, MethodRoles.Required(ProtocolMethods.TaskReadinessGet));
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.TaskReadinessEvaluate));
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.TaskReadinessAnswer));
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.TaskReadinessDismiss));
        Assert.All(ProtocolMethods.TaskReadiness, method => Assert.True(MethodRoles.IsDeclared(method)));
        Assert.NotNull(session);
    }

    [Fact]
    public async Task O_formato_da_resposta_do_protocolo_esta_nos_golden_que_a_interface_confere()
    {
        await BroadTicket();
        var service = Service();
        var view = await service.EvaluateAsync(_h.ProjectId, Key, false, "person", CancellationToken.None);
        var migration = view.Round!.Questions.Single(question => question.Rule == "data_migration_unspecified");
        var contract = view.Round.Questions.Single(question => question.Rule == "contract_unspecified");
        var access = view.Round.Questions.First(question => question.Rule == "criteria_missing");
        service.Answer(_h.ProjectId, Key, contract.Id, new ReadinessAnswerInput("não sei", ReadinessOwners.Customer, null, null), "person");
        service.Answer(_h.ProjectId, Key, migration.Id, new ReadinessAnswerInput("Os registros existentes continuam como estão na base atual.", ReadinessOwners.Documentation, "Time de dados", "https://wiki.test/dados"), "person");
        view = service.Answer(_h.ProjectId, Key, access.Id, new ReadinessAnswerInput("Dado o pedido novo, quando salvar, então o canal de venda é gravado na tabela.", ReadinessOwners.Analyst, "Ana", null), "person");
        var broad = view.Round!.Questions.Single(question => question.Rule == "scope_broad");
        view = service.Dismiss(_h.ProjectId, Key, broad.Id, "O escopo foi fechado com o time de negócio na reunião de planejamento.", "Ana", "person");

        GoldenFixtures.Check("task-readiness-view", GoldenFixtures.Normalize(IntegrationJson.Node(view)!, _h.ProjectId, _h.Project.Root));
        GoldenFixtures.Check("task-readiness-not-assessed",
            GoldenFixtures.Normalize(IntegrationJson.Node(service.Get(_h.ProjectId, "ZZZ-1"))!, _h.ProjectId, _h.Project.Root));
    }
}
