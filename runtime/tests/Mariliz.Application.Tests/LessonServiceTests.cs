using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Iteration;
using Mariliz.Application.Ports;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Application.Learning;
using Mariliz.Application.Registry;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Learning;

namespace Mariliz.Application.Tests;

// O ciclo das lições: propor, avaliar com o eval que já existe, versionar, promover. Cada porta tem o seu teste de recusa: sem eval, sem versão, sem a
// pessoa, e o agente nunca promove. Arquivos reais; a prova de regressão do caso Harness roda a validação de verdade (veja o teste dela).
public sealed class LessonServiceTests : IDisposable
{
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly string _projectId;
    private readonly ScriptedRunner _runner = new(EvalRunnerIds.Harness);
    private readonly KnowledgeRegistryService _registry;

    public LessonServiceTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _registry = new KnowledgeRegistryService(_workspace, new FileKnowledgeStore(_project.DataDir), new LocalProjectFilesFactory(), new MemoryAudit(), _clock);
    }

    public void Dispose() => _project.Dispose();

    // Um runner de eval com leituras combinadas: faz o papel do eval só para dar a sequência "antes" e "depois" que cada caso pede.
    private sealed class ScriptedRunner(string id) : ILessonEvalRunner
    {
        public Queue<EvalReading> Readings { get; } = new();

        public string Id => id;

        public Task<EvalReading> ReadAsync(string projectId, DateTimeOffset now, CancellationToken ct) =>
            Readings.Count > 0 ? Task.FromResult(Readings.Dequeue()) : throw new EngineException("LESSON_EVAL_NOT_RUN", "Nenhuma execução do eval.");
    }

    private LessonService Service(params ILessonEvalRunner[] runners) =>
        new(_workspace, new FileLessonStore(_project.DataDir), _clock, runners.Length == 0 ? [_runner] : runners, _registry);

    private static EvalReading Reading(string run, bool passed = true, string key = "k1", string inputs = "i1") =>
        new(EvalRunnerIds.Harness, run, DateTimeOffset.UnixEpoch, key, inputs + run, "teste", [new EvalItem("EV-1", "Um", "pass_fail", passed, null, true), new EvalItem("EV-2", "Dois", "pass_fail", true, null, true)]);

    private LessonProposal Proposal(string layer = LessonLayers.AgentLearning, string title = "Pedir os testes antes", string? actor = LessonActors.Person, KnowledgePayload? knowledge = null) =>
        new(_projectId, layer, title, "O agente entrega sem teste.", "Exigir o teste antes de concluir a implementação.", [new LessonTarget("agent", "implementer")], knowledge,
            LessonOriginKinds.Manual, null, null, null, [], actor);

    private string Propose(LessonService service, string layer = LessonLayers.AgentLearning, string title = "Pedir os testes antes", KnowledgePayload? knowledge = null) =>
        service.Propose(Proposal(layer, title, LessonActors.Person, knowledge)).View.Lesson.Id;

    private async Task<string> Versioned(LessonService service, string layer = LessonLayers.AgentLearning)
    {
        var id = Propose(service, layer);
        _runner.Readings.Enqueue(Reading("run-1"));
        _runner.Readings.Enqueue(Reading("run-2"));
        await service.EvaluateAsync(_projectId, id, LessonActors.Person, CancellationToken.None);
        await service.EvaluateAsync(_projectId, id, LessonActors.Person, CancellationToken.None);
        service.Version(_projectId, id, LessonActors.Person);
        return id;
    }

    private static string Code(Action action) => Assert.Throws<EngineException>(action).Code;

    private static async Task<string> Code(Func<Task> action) => (await Assert.ThrowsAsync<EngineException>(action)).Code;

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Propor
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Propor_a_mesma_licao_de_novo_devolve_a_mesma_sem_duplicar()
    {
        var service = Service();

        var first = service.Propose(Proposal());
        var again = service.Propose(Proposal());

        Assert.True(first.Created);
        Assert.False(again.Created);
        Assert.Equal(first.View.Lesson.Id, again.View.Lesson.Id);
        Assert.Single(service.List(_projectId, null, null, null));
        Assert.Equal(LessonStates.Proposed, first.View.Lesson.State);
        Assert.StartsWith("les-", first.View.Lesson.Id);
    }

    [Fact]
    public void A_licao_proposta_registra_quem_propos_e_quando_no_historico()
    {
        var view = Service().Propose(Proposal()).View;

        var first = Assert.Single(view.Lesson.History);
        Assert.Equal((LessonActors.Person, LessonStates.Proposed, _clock.UtcNow), (first.Actor, first.To, first.At));
        Assert.Equal(LessonActors.Person, view.Lesson.CreatedBy);
    }

    [Fact]
    public void Camada_desconhecida_e_recusada_e_o_texto_do_conhecimento_so_vale_na_memoria_do_projeto()
    {
        var service = Service();

        Assert.Equal("INVALID_PARAMS", Code(() => service.Propose(Proposal(layer: "inventada"))));
        Assert.Equal("INVALID_PARAMS", Code(() => service.Propose(Proposal(layer: LessonLayers.AgentLearning, knowledge: new KnowledgePayload("pattern", "texto", [])))));
    }

    [Fact]
    public void O_agente_pode_propor_mas_ha_um_teto_de_propostas_dele_esperando_a_pessoa()
    {
        var service = Service();

        for (var i = 0; i < LearningLimits.MaxPendingFromAgent; i++) service.Propose(Proposal(title: $"Lição {i}", actor: LessonActors.Agent));
        var error = Code(() => service.Propose(Proposal(title: "Uma a mais", actor: LessonActors.Agent)));

        Assert.Equal(LearningErrors.TooMany, error);
        // A pessoa não entra na conta do agente.
        Assert.True(service.Propose(Proposal(title: "Da pessoa")).Created);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // As portas da promoção
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Sem_eval_que_cubra_a_camada_a_licao_fica_avaliada_com_no_eval_available_e_nao_vira_versao_nem_e_promovida()
    {
        var service = Service();
        var id = Propose(service, LessonLayers.EngineeringLesson);

        var evaluated = await service.EvaluateAsync(_projectId, id, LessonActors.Person, CancellationToken.None);

        Assert.Equal(LessonStates.Evaluated, evaluated.Lesson.State);
        Assert.Equal(EvalVerdicts.NoEvalAvailable, evaluated.Verdict);
        Assert.False(evaluated.Eligible);
        Assert.Equal(LearningErrors.NoEval, Code(() => service.Version(_projectId, id, LessonActors.Person)));
        Assert.Equal(LearningErrors.StateInvalid, Code(() => service.Promote(_projectId, id, LessonActors.Person, "Aprovo, o time concorda com isto.")));
        Assert.Equal(LessonStates.Evaluated, service.Get(_projectId, id).Lesson.State);
    }

    [Fact]
    public async Task A_primeira_leitura_e_so_a_referencia_e_nao_prova_nada_sozinha()
    {
        var service = Service();
        var id = Propose(service);
        _runner.Readings.Enqueue(Reading("run-1"));

        var evaluated = await service.EvaluateAsync(_projectId, id, LessonActors.Person, CancellationToken.None);

        Assert.Equal(EvalVerdicts.BaselineRecorded, evaluated.Verdict);
        Assert.Equal(LearningErrors.NotProven, Code(() => service.Version(_projectId, id, LessonActors.Person)));
    }

    [Fact]
    public async Task Eval_que_nao_foi_rodado_deixa_a_licao_sem_eval_e_diz_o_motivo()
    {
        var service = Service();
        var id = Propose(service);

        var evaluated = await service.EvaluateAsync(_projectId, id, LessonActors.Person, CancellationToken.None);

        Assert.Equal(EvalVerdicts.NoEvalAvailable, evaluated.Verdict);
        Assert.Contains("Nenhuma execução do eval", evaluated.Lesson.Evidences.Last().Note);
    }

    [Fact]
    public async Task Regressao_no_depois_impede_a_versao_e_a_promocao()
    {
        var service = Service();
        var id = Propose(service);
        _runner.Readings.Enqueue(Reading("run-1"));
        _runner.Readings.Enqueue(Reading("run-2", passed: false));
        await service.EvaluateAsync(_projectId, id, LessonActors.Person, CancellationToken.None);

        var after = await service.EvaluateAsync(_projectId, id, LessonActors.Person, CancellationToken.None);

        Assert.Equal(EvalVerdicts.Regressed, after.Verdict);
        Assert.Equal(EvalChanges.Regressed, after.Lesson.Evidences.Last().Comparisons.Single(item => item.Id == "EV-1").Change);
        Assert.Equal(LearningErrors.Regression, Code(() => service.Version(_projectId, id, LessonActors.Person)));
        Assert.Empty(service.Get(_projectId, id).Lesson.Versions);
    }

    [Fact]
    public async Task Leituras_que_nao_medem_a_mesma_coisa_nao_provam_nada()
    {
        var service = Service();
        var id = Propose(service);
        _runner.Readings.Enqueue(Reading("run-1", key: "gabarito-a"));
        _runner.Readings.Enqueue(Reading("run-2", key: "gabarito-b"));
        await service.EvaluateAsync(_projectId, id, LessonActors.Person, CancellationToken.None);

        var after = await service.EvaluateAsync(_projectId, id, LessonActors.Person, CancellationToken.None);

        Assert.Equal(EvalVerdicts.NotComparable, after.Verdict);
        Assert.Equal(LearningErrors.NotProven, Code(() => service.Version(_projectId, id, LessonActors.Person)));
    }

    [Fact]
    public async Task Com_evidencia_de_nao_regressao_a_licao_ganha_versao_e_fica_elegivel_mas_so_a_pessoa_promove()
    {
        var service = Service();
        var id = await Versioned(service);

        var view = service.Get(_projectId, id);

        Assert.Equal(LessonStates.Versioned, view.Lesson.State);
        Assert.True(view.Eligible);
        var version = Assert.Single(view.Lesson.Versions);
        Assert.Equal((1, view.Lesson.ContentHash, "e2"), (version.Number, version.ContentHash, version.EvidenceId));
        Assert.Equal(LearningErrors.PersonRequired, Code(() => service.Promote(_projectId, id, LessonActors.Agent, "Aprovo isto sem ser pessoa.")));
        Assert.Equal(LearningErrors.PersonRequired, Code(() => service.Promote(_projectId, id, LessonActors.Engine, "Aprovo isto sem ser pessoa.")));
        Assert.Equal(LessonStates.Versioned, service.Get(_projectId, id).Lesson.State);
    }

    [Fact]
    public async Task Promover_exige_a_aprovacao_por_escrito_da_pessoa()
    {
        var service = Service();
        var id = await Versioned(service);

        Assert.Equal("INVALID_PARAMS", Code(() => service.Promote(_projectId, id, LessonActors.Person, null)));
        Assert.Equal("INVALID_PARAMS", Code(() => service.Promote(_projectId, id, LessonActors.Person, "ok")));
        Assert.Equal(LessonStates.Versioned, service.Get(_projectId, id).Lesson.State);

        var promoted = service.Promote(_projectId, id, LessonActors.Person, "Conferi a evidência e aprovo a regra.");

        Assert.Equal(LessonStates.Promoted, promoted.Lesson.State);
        Assert.Equal((LessonActors.Person, PromotionTargets.DecisionRecord), (promoted.Lesson.Promotion!.By, promoted.Lesson.Promotion.Target));
        Assert.Equal($"{id}@v1", promoted.Lesson.Promotion.TargetRef);
        Assert.Equal([LessonStates.Proposed, LessonStates.Evaluated, LessonStates.Evaluated, LessonStates.Versioned, LessonStates.Promoted], promoted.Lesson.History.Select(item => item.To));
    }

    [Fact]
    public async Task A_referencia_gravada_fora_de_project_memory_se_resolve_para_a_lição_e_a_versão_com_o_mesmo_conteudo()
    {
        var service = Service();
        var id = await Versioned(service);
        var promoted = service.Promote(_projectId, id, LessonActors.Person, "Conferi a evidência e aprovo a regra.");

        var parts = promoted.Lesson.Promotion!.TargetRef!.Split("@v");
        var resolved = service.Get(_projectId, parts[0]).Lesson;

        Assert.Equal(id, resolved.Id);
        var version = Assert.Single(resolved.Versions, item => item.Number == int.Parse(parts[1]));
        Assert.Equal(resolved.ContentHash, version.ContentHash);
    }

    [Fact]
    public async Task Promover_de_novo_e_idempotente_e_nao_muda_quem_nem_quando()
    {
        var service = Service();
        var id = await Versioned(service);
        var first = service.Promote(_projectId, id, LessonActors.Person, "Conferi a evidência e aprovo a regra.");
        _clock.UtcNow = _clock.UtcNow.AddHours(3);

        var again = service.Promote(_projectId, id, LessonActors.Person, "Outro texto qualquer de aprovação.");

        Assert.Equal(first.Lesson.Promotion, again.Lesson.Promotion);
        Assert.Equal(first.Lesson.History.Count, again.Lesson.History.Count);
    }

    [Fact]
    public async Task A_camada_da_tarefa_nao_se_promove_e_a_do_engenharia_sem_eval_tambem_nao()
    {
        var service = Service();
        var memory = Propose(service, LessonLayers.TaskMemory);

        var evaluated = await service.EvaluateAsync(_projectId, memory, LessonActors.Person, CancellationToken.None);
        service.Version(_projectId, memory, LessonActors.Person);

        Assert.Equal(EvalVerdicts.NotApplicable, evaluated.Verdict);
        Assert.Equal(LearningErrors.NotPromotable, Code(() => service.Promote(_projectId, memory, LessonActors.Person, "Quero que valha além da tarefa.")));
    }

    [Fact]
    public async Task O_agente_nao_avalia_nem_versiona_nem_rejeita()
    {
        var service = Service();
        var id = Propose(service);

        Assert.Equal(LearningErrors.PersonRequired, await Code(() => service.EvaluateAsync(_projectId, id, LessonActors.Agent, CancellationToken.None)));
        Assert.Equal(LearningErrors.PersonRequired, Code(() => service.Version(_projectId, id, LessonActors.Agent)));
        Assert.Equal(LearningErrors.PersonRequired, Code(() => service.Reject(_projectId, id, LessonActors.Agent, "Não quero esta lição aqui.")));
    }

    [Fact]
    public async Task Rejeitar_guarda_o_motivo_e_nao_altera_nenhuma_instrucao_do_projeto()
    {
        var before = Snapshot();
        var service = Service();
        var id = await Versioned(service);

        var rejected = service.Reject(_projectId, id, LessonActors.Person, "Não vale para este projeto.");

        Assert.Equal(LessonStates.Rejected, rejected.Lesson.State);
        Assert.Equal("Não vale para este projeto.", rejected.Lesson.RejectionNote);
        Assert.Equal(LearningErrors.StateInvalid, Code(() => service.Promote(_projectId, id, LessonActors.Person, "Mudei de ideia depois de rejeitar.")));
        Assert.Equal(before, Snapshot());
    }

    // Promover ou rejeitar uma lição nunca escreve no projeto: o que está no disco do projeto é o mesmo de antes.
    private string Snapshot() => string.Join('\n', Directory.EnumerateFiles(_project.Root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
        .Select(path => $"{Path.GetRelativePath(_project.Root, path)}:{Hashing.Sha256(File.ReadAllBytes(path))}"));

    [Fact]
    public async Task Promover_em_camada_de_agente_ou_politica_registra_a_decisao_e_nao_escreve_arquivo_no_projeto()
    {
        var before = Snapshot();
        var service = Service();
        var policy = await Versioned(service, LessonLayers.HarnessPolicy);

        var promoted = service.Promote(_projectId, policy, LessonActors.Person, "A política vale para todos os agentes.");

        Assert.True(promoted.Info.AffectsAllAgents);
        Assert.True(promoted.Lesson.Impact!.RequiresHarnessApply);
        Assert.Equal(before, Snapshot());
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Memória do projeto: o mesmo caminho do registro
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Memoria_do_projeto_so_vira_conhecimento_pelo_registro_e_so_depois_da_promocao_da_pessoa()
    {
        _project.Write("src/Billing/Invoice.cs", "class Invoice {}\n");
        var search = new ScriptedRunner(EvalRunnerIds.Search);
        var service = Service(search);
        var knowledge = new KnowledgePayload(KnowledgeKinds.Convention, "A nota fiscal nasce sempre pela fábrica de notas.", ["src/Billing/Invoice.cs"]);
        var id = Propose(service, LessonLayers.ProjectMemory, knowledge: knowledge);
        search.Readings.Enqueue(Reading("run-1") with { RunnerId = EvalRunnerIds.Search });
        search.Readings.Enqueue(Reading("run-2") with { RunnerId = EvalRunnerIds.Search });
        await service.EvaluateAsync(_projectId, id, LessonActors.Person, CancellationToken.None);
        await service.EvaluateAsync(_projectId, id, LessonActors.Person, CancellationToken.None);
        service.Version(_projectId, id, LessonActors.Person);

        // Antes da promoção o registro não sabe da lição.
        Assert.Empty(_registry.List(_projectId));

        var promoted = service.Promote(_projectId, id, LessonActors.Person, "A regra confere com o que o time faz.");

        var entry = _registry.Get(_projectId, promoted.Lesson.Promotion!.TargetRef!).Entry;
        Assert.Equal(PromotionTargets.KnowledgeRegistry, promoted.Lesson.Promotion.Target);
        Assert.Equal(KnowledgeStates.Valid, entry.State);
        Assert.Equal("lesson", entry.Origin.Source);
        Assert.Single(_registry.List(_projectId));
    }

    [Fact]
    public void Memoria_do_projeto_sem_o_texto_a_registrar_e_recusada_na_proposta()
    {
        var service = Service();

        Assert.Equal("INVALID_PARAMS", Code(() => service.Propose(Proposal(LessonLayers.ProjectMemory))));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Reabrir o app
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reabrir_o_app_mantem_a_licao_a_evidencia_a_versao_e_a_promocao()
    {
        var id = await Versioned(Service());
        Service().Promote(_projectId, id, LessonActors.Person, "Conferi a evidência e aprovo a regra.");

        var reopened = Service().Get(_projectId, id);

        Assert.Equal(LessonStates.Promoted, reopened.Lesson.State);
        Assert.Equal(2, reopened.Lesson.Evidences.Count);
        Assert.Single(reopened.Lesson.Versions);
        Assert.NotNull(reopened.Lesson.Promotion);
        Assert.Single(Service().List(_projectId, LessonStates.Promoted, null, null));
    }

    [Fact]
    public async Task Duas_avaliacoes_ao_mesmo_tempo_nao_corrompem_o_arquivo()
    {
        var service = Service();
        var ids = Enumerable.Range(0, 6).Select(i => Propose(service, title: $"Lição {i}")).ToList();
        for (var i = 0; i < ids.Count * 2; i++) _runner.Readings.Enqueue(Reading($"run-{i}"));

        await Task.WhenAll(ids.Select(id => Task.Run(() => Service().EvaluateAsync(_projectId, id, LessonActors.Person, CancellationToken.None))));

        Assert.All(Service().List(_projectId, null, null, null), item => Assert.Equal(LessonStates.Evaluated, item.State));
        Assert.Equal(6, Service().List(_projectId, null, null, null).Count);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // A lição que sai da rejeição
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_decisao_que_fecha_a_iteracao_gera_so_uma_licao_proposta_da_camada_da_tarefa_e_repetir_nao_duplica()
    {
        var service = Service();
        var decision = Decision("dec-0123456789ab");

        service.OnDecisionClosed(_projectId, "tsk-0123456789ab", decision);
        service.OnDecisionClosed(_projectId, "tsk-0123456789ab", decision);

        var lesson = Assert.Single(service.List(_projectId, null, null, null));
        Assert.Equal((LessonStates.Proposed, LessonLayers.TaskMemory, "tsk-0123456789ab"), (lesson.State, lesson.Layer, lesson.TaskId));
        var full = service.Get(_projectId, lesson.Id).Lesson;
        Assert.Equal((LessonOriginKinds.Rejection, "dec-0123456789ab", LessonActors.Engine), (full.Origin.Kind, full.Origin.DecisionId, full.CreatedBy));
    }

    private static DecisionRecord Decision(string id) => new(
        id, "k", 1, DecisionKinds.Reject, DecisionStates.Applied, DateTimeOffset.UnixEpoch, LessonActors.Person, "Não atende ao pedido.", "O cálculo do frete ignora o desconto.",
        "Frete com desconto aplicado.", null, [], null, null, null, 1, null, [], [], null, 3);

    // Um eval real: o Harness valida o projeto e o diário da validação é a leitura. Duas validações distintas dão o "antes" e o "depois".
    [Fact]
    public async Task Prova_com_o_eval_do_harness_de_verdade_duas_validacoes_reais_sem_regressao_liberam_a_versao()
    {
        using var project = TempProject.Dotnet();
        SpecificationFixture.Install(project);
        var journey = new Journey(project);
        await journey.ApplyAsync(await journey.PlanAsync());
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(project.DataDir));
        var projectId = workspace.Authorize(project.Root).Project!.ProjectId;
        var service = new LessonService(workspace, new FileLessonStore(project.DataDir), new SystemClock(), [new HarnessValidationEvalRunner(new HarnessEvalService(workspace, journey.Store))]);
        var id = service.Propose(new LessonProposal(projectId, LessonLayers.AgentLearning, "Validar antes de concluir", "O agente conclui sem validar.", "Rodar a validação do Harness antes de concluir.",
            [new LessonTarget("agent", "implementer")], null, LessonOriginKinds.Manual, null, null, null, [], LessonActors.Person)).View.Lesson.Id;

        await journey.ValidateAsync();
        var baseline = await service.EvaluateAsync(projectId, id, LessonActors.Person, CancellationToken.None);
        await journey.ValidateAsync();
        var after = await service.EvaluateAsync(projectId, id, LessonActors.Person, CancellationToken.None);
        var versioned = service.Version(projectId, id, LessonActors.Person);

        Assert.Equal(EvalVerdicts.BaselineRecorded, baseline.Verdict);
        Assert.Equal(EvalVerdicts.NoRegression, after.Verdict);
        Assert.NotEqual(baseline.Lesson.Evidences[0].Reading!.RunId, after.Lesson.Evidences[1].Reading!.RunId);
        Assert.NotEmpty(after.Lesson.Evidences[1].Comparisons);
        Assert.Equal(LessonStates.Versioned, versioned.Lesson.State);
        Assert.True(versioned.Eligible);
    }
}
