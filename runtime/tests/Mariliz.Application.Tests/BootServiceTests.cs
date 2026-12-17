using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Boot;
using Mariliz.Application.Quality;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

public sealed class BootServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new() { UtcNow = Now };
    private readonly MemoryAudit _audit = new();
    private readonly LocalEngine _engine;
    private readonly IntegrationHub _hub;
    private readonly TechnologyProfileService _profiles;
    private readonly FileTechnologyProfileStore _profileStore;
    private readonly FileBootStore _store;
    private readonly BootService _boot;
    private readonly string _projectId;

    // O que o Boot pediu ao motor, na ordem; cada resposta é a mínima que o resumo lê.
    private readonly List<(string Method, JsonObject Params)> _calls = [];
    private Func<string, CancellationToken, JsonObject>? _reply;

    public BootServiceTests()
    {
        _engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _projectId = _engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        _hub = new IntegrationHub(new FileIntegrationStore(_project.DataDir), new FileSyncedDataStore(_project.DataDir), new MemoryVault(),
            new ConnectorRegistry([]), _engine.Workspace, _clock, _audit);
        _profileStore = new FileTechnologyProfileStore(_project.DataDir);
        _profiles = new TechnologyProfileService(_engine.Configure, _hub, _engine.Workspace, _profileStore, _clock);
        _store = new FileBootStore(_project.DataDir);
        var registry = new CapabilityRegistry();
        var harness = new HarnessStatusService(_engine.Workspace, new TestFilesFactory(), _clock);
        _boot = new BootService(_engine.Workspace, registry, new IntentRecognizer(registry),
            new BootFactsProbe(_engine.Workspace, null, _hub, null, harness, _profileStore), new BootPlanner(registry), _store, _clock, _audit,
            new ContextEngine(_engine.Workspace, harness, _profileStore, new TiktokenTokenizers(), _clock, _hub));
        var allMethods = typeof(ProtocolMethods).GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();
        _boot.BindEngine(allMethods, (method, parameters, ct) =>
        {
            _calls.Add((method, parameters));
            return Task.FromResult(_reply?.Invoke(method, ct) ?? Canned(method));
        });
    }

    public void Dispose() => _project.Dispose();

    private static JsonObject Canned(string method) => method switch
    {
        ProtocolMethods.EngineeringProfile => new JsonObject { ["profile"] = new JsonObject { ["technologies"] = new JsonArray(new JsonObject { ["name"] = ".NET" }), ["tooling"] = new JsonArray() } },
        ProtocolMethods.EngineeringAnalyze => new JsonObject { ["profile"] = new JsonObject { ["technologies"] = new JsonArray(new JsonObject { ["name"] = ".NET" }), ["tooling"] = new JsonArray() } },
        ProtocolMethods.EngineeringHarness => new JsonObject { ["applied"] = false, ["components"] = new JsonArray() },
        ProtocolMethods.ConnectionList => new JsonObject { ["connections"] = new JsonArray() },
        ProtocolMethods.RunList => new JsonObject { ["runs"] = new JsonArray(), ["summary"] = new JsonObject { ["total"] = 0, ["running"] = 0, ["awaitingApproval"] = 0 } },
        _ => new JsonObject()
    };

    private Task<BootRecord> Start(string? text, string? projectId = "", AutonomyLevel autonomy = AutonomyLevel.Preparation, string? capability = null, string? hint = null) =>
        _boot.StartAsync(new BootStartRequest(projectId == "" ? _projectId : projectId, text, hint, capability, autonomy, "ui", "test"), CancellationToken.None);

    private async Task SeedProfileAsync() => await _profiles.RefreshAsync(_projectId, CancellationToken.None);

    [Fact]
    public async Task Pergunta_de_leitura_e_respondida_pelo_motor_sem_alterar_o_projeto()
    {
        var before = _project.Fingerprint();

        var boot = await Start("Quais tecnologias o projeto usa?");

        Assert.Equal((BootStates.Completed, BootOutcomes.Answered), (boot.State, boot.Result!.Outcome));
        Assert.Equal("engineering.project_overview", boot.Intent!.CapabilityId);
        Assert.Contains(_calls, call => call.Method == ProtocolMethods.EngineeringProfile && call.Params["projectId"]!.GetValue<string>() == _projectId);
        Assert.Contains(".NET", string.Join(" ", boot.Result.Consulted));
        Assert.Empty(boot.Result.Changes);
        Assert.Equal(before, _project.Fingerprint());
        Assert.All(boot.Steps.Where(step => step.Kind != StepKinds.Context), step => Assert.Contains(step.Status, new[] { StepStatuses.Completed }));
    }

    [Fact]
    public async Task Atuar_nas_tarefas_do_Jira_e_orquestrado_pelo_Spock_e_nao_leitura_das_conexoes()
    {
        var boot = await Start("Quero que atue nas tarefas disponivel no Jira, use se necessário multiagentes", hint: "request");

        Assert.Equal("composite.task_to_development", boot.Intent!.CapabilityId);
        Assert.DoesNotContain(_calls, call => call.Method == ProtocolMethods.ConnectionList);
        // Sem Jira nem GitHub vinculados o motor diz isso e manda vincular, em vez de fingir que há tarefas.
        Assert.Equal(BootOutcomes.NeedsInput, boot.Result!.Outcome);
        Assert.Equal("/integracoes", boot.Result.Route);
    }

    [Fact]
    public async Task Pergunta_sobre_Servicos_responde_qual_ferramenta_esta_de_pe_e_nao_manda_abrir_a_tela_so_para_ver()
    {
        _reply = (method, _) => method == ProtocolMethods.ConnectionList
            ? new JsonObject
            {
                ["connections"] = new JsonArray(
                    new JsonObject { ["provider"] = "jira", ["status"] = "connected", ["name"] = "Jira da Empresa", ["projects"] = 1 },
                    new JsonObject { ["provider"] = "github", ["status"] = "connected", ["name"] = "GitHub", ["projects"] = 0 })
            }
            : Canned(method);

        var boot = await Start("O Jira está conectado?");

        Assert.Equal("2 conexões: Jira conectado, GitHub conectado.", boot.Result!.Headline);
        Assert.DoesNotContain("Empresa", boot.Result.Headline, StringComparison.Ordinal);
        Assert.DoesNotContain("para ver o detalhe", boot.Result.NextStep!, StringComparison.Ordinal);
        Assert.Contains("pedido de engenharia", boot.Result.NextStep!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_registro_fica_no_disco_com_checkpoints_e_a_auditoria_nao_guarda_o_texto_do_pedido()
    {
        var boot = await Start("Quais tecnologias o projeto usa? SEGREDO-DO-PEDIDO");

        var stored = _store.Find(_projectId, boot.Id)!;
        Assert.Equal(boot.Version, stored.Version);
        Assert.True(stored.Checkpoints.Count >= 5);
        Assert.Equal(BootStates.Completed, stored.Checkpoints[^1].State);
        Assert.Equal(["boot.started", "boot.finished"], _audit.Entries.Select(entry => entry.Action).Where(action => action.StartsWith("boot.", StringComparison.Ordinal)));
        Assert.DoesNotContain(_audit.Entries, entry => entry.Detail.Contains("SEGREDO", StringComparison.Ordinal));
        Assert.Contains(_audit.ReadAll(), record => record.Action == AuditActions.BootFinished && record.Detail["outcome"]!.GetValue<string>() == BootOutcomes.Answered);
    }

    [Fact]
    public async Task Operacao_que_altera_o_projeto_abre_a_tela_e_nao_executa_nada()
    {
        var boot = await Start("Configurar meu ambiente");

        Assert.Equal(BootOutcomes.Handoff, boot.Result!.Outcome);
        Assert.Equal("/configurar", boot.Result.Route);
        Assert.NotEmpty(boot.Plan!.Approvals);
        Assert.Equal(OperationClass.InternalChange, boot.Plan.Operation);
        Assert.Empty(_calls.Where(call => call.Method is ProtocolMethods.Plan or ProtocolMethods.Apply or ProtocolMethods.Discover));
        Assert.Contains(boot.Steps, step => step.Kind == StepKinds.Handoff && step.Status == StepStatuses.Completed);
    }

    [Fact]
    public async Task Operacao_destrutiva_nunca_e_executada_e_exige_aprovacao_na_tela()
    {
        var boot = await Start("Destruir o ambiente de homologação");

        Assert.Equal("infrastructure.apply", boot.Intent!.CapabilityId);
        Assert.Equal(OperationClass.Destructive, boot.Plan!.Operation);
        Assert.Equal(AutonomyLevel.Governed, boot.Plan.RequiredLevel);
        Assert.Equal(BootOutcomes.Handoff, boot.Result!.Outcome);
        Assert.Contains("confirmações", string.Join(" ", boot.Plan.Approvals));
        Assert.Empty(_calls.Where(call => call.Method.StartsWith("iac.", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Sem_projeto_a_capacidade_de_projeto_fica_bloqueada_e_o_Boot_diz_o_que_fazer()
    {
        var boot = await Start("Qual o lead time do time?", projectId: null);

        Assert.Equal(BootOutcomes.NeedsInput, boot.Result!.Outcome);
        Assert.Contains("projeto", boot.Result.NextStep!, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_calls);
        Assert.Equal(StepStatuses.Blocked, boot.Steps.Single(step => step.Id == "permission").Status);
        Assert.NotNull(_store.Find(null, boot.Id));
    }

    [Fact]
    public async Task Dependencia_de_integracao_e_de_modelo_aparecem_como_o_que_falta_e_nao_como_erro()
    {
        var gestao = await Start("Quais riscos o projeto tem?");
        var ideia = await Start("Transformar a minha ideia de aplicativo em projeto", hint: "idea");

        Assert.Equal(BootOutcomes.NeedsInput, gestao.Result!.Outcome);
        Assert.Equal("/integracoes", gestao.Result.Route);
        Assert.Equal(BootOutcomes.NeedsInput, ideia.Result!.Outcome);
        Assert.Equal("/configuracoes/ia", ideia.Result.Route);
        Assert.Empty(_calls);
        // Um Boot encerrado não deixa passo "aguardando": o que não rodou fica fora do plano.
        Assert.DoesNotContain(gestao.Steps.Concat(ideia.Steps), step => step.Status == StepStatuses.Pending);
    }

    [Fact]
    public async Task Pedido_de_engenharia_sem_provedor_segue_e_diz_o_que_muda_sem_modelo()
    {
        var pedido = await Start("Corrigir o bug do cálculo de frete");

        Assert.Equal(BootOutcomes.Handoff, pedido.Result!.Outcome);
        Assert.Equal("/pedido", pedido.Result.Route);
        Assert.Contains(pedido.Result.Problems, problem => problem.StartsWith("Nenhum provedor de IA configurado", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Boot_interrompido_antes_do_plano_nao_e_recuperado_como_outro_formato()
    {
        var early = new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Interpreting, Request = "Corrigir o bug do frete", CreatedAt = Now, UpdatedAt = Now };
        _store.Save(early);
        BootService.MarkInterrupted(_store, _clock);

        var refused = await Assert.ThrowsAsync<EngineException>(() => _boot.ResumeAsync(_projectId, early.Id, CancellationToken.None));

        Assert.Equal("BOOT_NOT_RESUMABLE", refused.Code);
        Assert.Contains("plano", refused.Message, StringComparison.Ordinal);
        Assert.Null(_store.Find(_projectId, early.Id)!.RecoveredByBootId);
    }

    [Fact]
    public void Os_metodos_longos_do_Boot_anunciam_prazo_proprio_ao_host()
    {
        Assert.All(new[] { ProtocolMethods.BootStart, ProtocolMethods.BootProject, ProtocolMethods.BootResume },
            method => Assert.True(ProtocolDeadlines.ByMethod.ContainsKey(method) && ProtocolDeadlines.ByMethod[method] >= TimeSpan.FromMinutes(2), method));
    }

    [Fact]
    public async Task Pedido_ambiguo_vira_pergunta_com_opcoes_e_nada_roda()
    {
        var boot = await Start("Quero ver o conhecimento e o catálogo");

        Assert.Equal(BootStates.AwaitingClarification, boot.State);
        Assert.Equal(BootOutcomes.NeedsClarification, boot.Result!.Outcome);
        Assert.InRange(boot.Result.Alternatives.Count, 2, 3);
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Escolher_uma_funcionalidade_direto_pula_a_interpretacao()
    {
        var boot = await Start(null, capability: "platform.runs");

        Assert.Equal("explicit", boot.Intent!.Source);
        Assert.Equal(BootOutcomes.Answered, boot.Result!.Outcome);
        Assert.Equal(ProtocolMethods.RunList, _calls.Single().Method);
    }

    [Fact]
    public async Task A_quantidade_pedida_vai_ao_motor_dentro_da_faixa_e_fica_no_plano()
    {
        var boot = await Start("Mostre os últimos 30 eventos da linha do tempo");
        var clamped = await Start("Mostre 500 eventos da linha do tempo");

        Assert.Equal("platform.timeline", boot.Intent!.CapabilityId);
        Assert.Equal(30, _calls[0].Params["limit"]!.GetValue<int>());
        var step = boot.Steps.Single(s => s.Kind == StepKinds.Capability);
        Assert.Equal(30, step.Arguments["limit"]);
        Assert.Contains("(Quantidade de eventos: 30)", step.Title);
        Assert.Equal(200, _calls[1].Params["limit"]!.GetValue<int>());
        Assert.Contains("pedido 500", clamped.Steps.Single(s => s.Kind == StepKinds.Capability).Evidence[0]);
    }

    [Fact]
    public async Task O_filtro_pedido_vai_ao_motor_e_fica_dito_no_passo()
    {
        var boot = await Start("Mostre as execuções que falharam");

        Assert.Equal("platform.runs", boot.Intent!.CapabilityId);
        Assert.Equal("failed", _calls.Single(call => call.Method == ProtocolMethods.RunList).Params["states"]![0]!.GetValue<string>());
        var step = boot.Steps.Single(item => item.Kind == StepKinds.Capability);
        Assert.Equal("failed", Assert.Single(step.Filters["states"]));
        Assert.Contains("Estado: com falha", step.Title);
    }

    [Fact]
    public async Task Argumento_adulterado_no_registro_nao_chega_ao_motor_alem_da_ficha()
    {
        var record = new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Interrupted, Autonomy = AutonomyLevel.Preparation, CreatedAt = Now, UpdatedAt = Now };
        record.Intent = new IntentResult(IntentResolution.Resolved, "platform.timeline", "text", "platform", [], null, "x");
        record.Plan = new BootPlan { Objective = "x", Capabilities = ["platform.timeline"] };
        record.Steps.Add(new BootStep
        {
            Id = "capability:platform.timeline", Kind = StepKinds.Capability, CapabilityId = "platform.timeline", Method = "audit.read",
            Arguments = new Dictionary<string, int> { ["limit"] = 99999, ["weeks"] = 7, ["projectId"] = 1 }
        });
        _store.Save(record);

        await _boot.ResumeAsync(_projectId, record.Id, CancellationToken.None);

        var call = _calls.Single(c => c.Method == ProtocolMethods.TimelineRead);
        Assert.Equal(200, call.Params["limit"]!.GetValue<int>());
        Assert.False(call.Params.ContainsKey("weeks"));
        Assert.Equal(_projectId, call.Params["projectId"]!.GetValue<string>());
    }

    [Fact]
    public async Task Linha_com_cara_de_segredo_no_pedido_nao_e_usada_nem_guardada_e_a_pessoa_e_avisada()
    {
        var boot = await Start("Quais tecnologias o projeto usa?\nminha chave é AKIAIOSFODNN7EXAMPLE");

        Assert.True(boot.RequestRedacted);
        Assert.DoesNotContain("AKIA", boot.Request, StringComparison.Ordinal);
        Assert.DoesNotContain("AKIA", boot.Plan!.Objective, StringComparison.Ordinal);
        Assert.Equal("engineering.project_overview", boot.Intent!.CapabilityId);
        Assert.Contains(boot.Result!.Problems, line => line.Contains("parecia um segredo", StringComparison.Ordinal));
        var onDisk = File.ReadAllText(Path.Combine(_project.DataDir, "projects", _projectId, "boots", boot.Id + ".json"));
        Assert.DoesNotContain("AKIA", onDisk, StringComparison.Ordinal);
        Assert.DoesNotContain(_audit.Entries, entry => entry.Detail.Contains("AKIA", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pedido_comum_nao_e_marcado_como_redigido()
    {
        var boot = await Start("Quais tecnologias o projeto usa?");

        Assert.False(boot.RequestRedacted);
        Assert.DoesNotContain(boot.Result!.Problems, line => line.Contains("segredo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Boot_sem_projeto_fica_so_no_proprio_registro_e_o_de_projeto_vai_para_a_auditoria()
    {
        var noProject = await Start("Conectar ferramentas", projectId: null);
        Assert.DoesNotContain(_audit.Entries, entry => entry.Action.StartsWith("boot.", StringComparison.Ordinal));
        Assert.NotNull(_store.Find(null, noProject.Id));

        await Start("Conectar ferramentas");
        Assert.Equal(["boot.started", "boot.finished"], _audit.Entries.Select(entry => entry.Action).Where(action => action.StartsWith("boot.", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_lista_traz_o_interrompido_retomavel_mesmo_com_muitos_pedidos_mais_novos()
    {
        var old = Now.AddDays(-30);
        var resumable = new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Interrupted, Plan = new BootPlan { Objective = "x" }, CreatedAt = old, UpdatedAt = old };
        var noPlan = new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Interrupted, CreatedAt = old.AddMinutes(1), UpdatedAt = old };
        var recovered = new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Interrupted, Plan = new BootPlan { Objective = "y" }, RecoveredByBootId = BootIds.New(), CreatedAt = old.AddMinutes(2), UpdatedAt = old };
        foreach (var record in new[] { resumable, noPlan, recovered }) _store.Save(record);
        for (var i = 0; i < 30; i++)
            _store.Save(new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Completed, CreatedAt = Now.AddMinutes(i), UpdatedAt = Now });

        var listed = _boot.List(_projectId, limit: 10);

        Assert.Equal(11, listed.Count);
        Assert.Contains(listed, record => record.Id == resumable.Id);
        Assert.DoesNotContain(listed, record => record.Id == noPlan.Id || record.Id == recovered.Id);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_aprovacao_de_uma_configuracao_diz_configuracao_e_nao_projeto()
    {
        var drift = await Start("Tem drift na infraestrutura?");
        var configure = await Start("Configurar meu ambiente");

        Assert.Equal("infrastructure.drift", drift.Intent!.CapabilityId);
        Assert.Contains("configuração", drift.Plan!.Approvals.Single(), StringComparison.Ordinal);
        Assert.StartsWith("Altera o projeto", configure.Plan!.Approvals.Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pedido_sem_capacidade_diz_que_nao_sabe_em_vez_de_chutar()
    {
        var boot = await Start("Quero um bolo de chocolate");

        Assert.Equal(BootOutcomes.Unsupported, boot.Result!.Outcome);
        Assert.Equal(BootStates.Completed, boot.State);
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Autonomia_acima_do_teto_e_projeto_nao_autorizado_sao_recusados()
    {
        var autonomy = await Assert.ThrowsAsync<EngineException>(() => Start("Quais tecnologias o projeto usa?", autonomy: AutonomyLevel.Assisted));
        var project = await Assert.ThrowsAsync<EngineException>(() => Start("Quais tecnologias o projeto usa?", projectId: "p-00000000dead"));
        var empty = await Assert.ThrowsAsync<EngineException>(() => Start("  "));

        Assert.Equal(("BOOT_AUTONOMY_NOT_ENABLED", "PROJECT_NOT_AUTHORIZED", "BOOT_INVALID_REQUEST"), (autonomy.Code, project.Code, empty.Code));
    }

    [Fact]
    public async Task No_nivel_de_observacao_a_preparacao_vira_tela_e_no_nivel_1_o_Boot_executa()
    {
        var observing = await Start("Reanalisar o projeto, mudei as dependências", autonomy: AutonomyLevel.Observation);
        Assert.Equal(BootOutcomes.Handoff, observing.Result!.Outcome);
        Assert.Empty(_calls);

        var preparing = await Start("Reanalisar o projeto, mudei as dependências", autonomy: AutonomyLevel.Preparation);
        Assert.Equal(BootOutcomes.Answered, preparing.Result!.Outcome);
        Assert.Equal(ProtocolMethods.EngineeringAnalyze, _calls.Single().Method);
    }

    [Fact]
    public async Task Falha_de_uma_leitura_vira_falha_do_Boot_com_o_codigo_e_sem_texto_de_excecao()
    {
        _reply = (_, _) => throw new InvalidOperationException(@"C:\segredo\caminho");

        var boot = await Start("Quais tecnologias o projeto usa?");

        Assert.Equal((BootStates.Failed, BootOutcomes.Failed), (boot.State, boot.Result!.Outcome));
        Assert.DoesNotContain("segredo", string.Join(" ", boot.Steps.Select(step => step.Summary)) + string.Join(" ", boot.Result.Problems), StringComparison.Ordinal);
        Assert.Equal("INTERNAL_ERROR", boot.Steps.Single(step => step.Status == StepStatuses.Failed).ErrorCode);
    }

    [Fact]
    public async Task Project_Boot_de_projeto_novo_analisa_uma_vez_e_diz_o_que_falta_sem_tocar_no_projeto()
    {
        var before = _project.Fingerprint();

        var boot = await _boot.StartProjectAsync(_projectId, AutonomyLevel.Preparation, "ui", "test", CancellationToken.None);

        Assert.Equal((BootMode.Project, BootStates.Completed, BootOutcomes.Prepared), (boot.Mode, boot.State, boot.Result!.Outcome));
        Assert.Equal(ProtocolMethods.EngineeringAnalyze, _calls[0].Method);
        Assert.Contains("é novo no Spock", boot.Result.Headline);
        Assert.Contains(boot.Result.Pending, line => line.Contains("Harness", StringComparison.Ordinal));
        Assert.Contains(boot.Result.Problems, line => line.Contains("usuário nem organização", StringComparison.Ordinal));
        Assert.Contains(boot.Result.Changes, line => line.Contains("fora do projeto", StringComparison.Ordinal));
        Assert.Equal("/configurar", boot.Result.Route);
        Assert.Equal(before, _project.Fingerprint());
        Assert.NotNull(boot.ContextVersion);
        Assert.NotNull(boot.Result.Selection);
        Assert.Contains(boot.Result.Selection, entry => entry.State is ContextSelectionStates.Used or ContextSelectionStates.Skipped
            or ContextSelectionStates.Empty);
        Assert.NotNull(boot.Result.ToolsConsulted);
        Assert.Contains("boot.context", boot.Result.ToolsConsulted);
        Assert.Contains(ProtocolMethods.EngineeringAnalyze, boot.Result.ToolsConsulted);
        Assert.NotNull(boot.Result.Model);
        // Sem gateway de modelo nesta sessão: provedor e id ficam sem dado; estágio nulo no Project Boot.
        Assert.Null(boot.Result.Model.Stage);
        Assert.Null(boot.Result.Model.Provider);
        Assert.Null(boot.Result.Model.ModelId);
        Assert.NotNull(boot.Result.Judges);
        Assert.Null(boot.Result.Judges.CapabilityId);
        Assert.Null(boot.Result.Judges.Summary);
        Assert.Empty(boot.Result.Judges.Notes);
    }

    [Fact]
    public async Task Project_Boot_de_projeto_existente_nao_reanalisa_nem_reinicializa()
    {
        await SeedProfileAsync();
        var storedBefore = _profileStore.Read(_projectId)!.AnalyzedAt;

        var boot = await _boot.StartProjectAsync(_projectId, AutonomyLevel.Preparation, "ui", "test", CancellationToken.None);

        Assert.DoesNotContain(_calls, call => call.Method == ProtocolMethods.EngineeringAnalyze);
        Assert.Contains("já é conhecido", boot.Result!.Headline);
        Assert.Empty(boot.Result.Changes);
        Assert.Equal(storedBefore, _profileStore.Read(_projectId)!.AnalyzedAt);
    }

    [Fact]
    public async Task Project_Boot_registra_como_limitacao_o_que_nao_vale_para_o_projeto()
    {
        var boot = await _boot.StartProjectAsync(_projectId, AutonomyLevel.Preparation, "ui", "test", CancellationToken.None);

        Assert.Contains(boot.Steps, step => step.CapabilityId == "management.milestones" && step.Status == StepStatuses.Skipped);
        Assert.Contains(boot.Result!.Problems, line => line.Contains("Marcos", StringComparison.Ordinal));
        Assert.DoesNotContain(_calls, call => call.Method == ProtocolMethods.ManagementMilestones);
    }

    [Fact]
    public async Task Boot_interrompido_e_recuperado_sem_repetir_o_que_ja_foi_feito()
    {
        await SeedProfileAsync();
        using var cancel = new CancellationTokenSource();
        _reply = (method, _) =>
        {
            if (method == ProtocolMethods.EngineeringHarness) cancel.Cancel();
            cancel.Token.ThrowIfCancellationRequested();
            return Canned(method);
        };

        var interrupted = await _boot.StartProjectAsync(_projectId, AutonomyLevel.Preparation, "ui", "test", cancel.Token);

        Assert.Equal(BootStates.Interrupted, interrupted.State);
        Assert.Null(interrupted.Result);
        Assert.Equal(StepStatuses.Completed, interrupted.Steps.Single(step => step.CapabilityId == "engineering.project_overview").Status);
        Assert.NotEqual(StepStatuses.Completed, interrupted.Steps.Single(step => step.CapabilityId == "engineering.harness_status").Status);
        Assert.Equal(BootStates.Interrupted, _store.Find(_projectId, interrupted.Id)!.State);

        _calls.Clear();
        _reply = null;
        var recovered = await _boot.ResumeAsync(_projectId, interrupted.Id, CancellationToken.None);

        Assert.Equal((BootMode.Recovery, BootStates.Completed), (recovered.Mode, recovered.State));
        Assert.Equal(interrupted.Id, recovered.RecoversBootId);
        Assert.DoesNotContain(_calls, call => call.Method == ProtocolMethods.EngineeringProfile);
        Assert.Contains(_calls, call => call.Method == ProtocolMethods.EngineeringHarness);
        Assert.Contains(recovered.Result!.Validations, line => line.Contains("contexto do projeto não mudou", StringComparison.Ordinal));
        Assert.Equal(recovered.Id, _store.Find(_projectId, interrupted.Id)!.RecoveredByBootId);

        var again = await Assert.ThrowsAsync<EngineException>(() => _boot.ResumeAsync(_projectId, interrupted.Id, CancellationToken.None));
        Assert.Equal("BOOT_NOT_RESUMABLE", again.Code);
    }

    [Fact]
    public async Task Duas_retomadas_ao_mesmo_tempo_geram_um_unico_Boot_de_recuperacao()
    {
        await SeedProfileAsync();
        using var cancel = new CancellationTokenSource();
        _reply = (method, _) =>
        {
            if (method == ProtocolMethods.EngineeringHarness) cancel.Cancel();
            cancel.Token.ThrowIfCancellationRequested();
            return Canned(method);
        };
        var interrupted = await _boot.StartProjectAsync(_projectId, AutonomyLevel.Preparation, "ui", "test", cancel.Token);
        Assert.Equal(BootStates.Interrupted, interrupted.State);
        _reply = null;

        var attempts = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            try { return (Record: await _boot.ResumeAsync(_projectId, interrupted.Id, CancellationToken.None), Error: (EngineException?)null); }
            catch (EngineException ex) { return (Record: (BootRecord?)null, Error: ex); }
        })));

        Assert.Single(attempts, attempt => attempt.Record is not null);
        Assert.All(attempts.Where(attempt => attempt.Error is not null), attempt => Assert.Equal("BOOT_NOT_RESUMABLE", attempt.Error!.Code));
        Assert.Equal(1, _store.List(_projectId).Count(record => record.RecoversBootId == interrupted.Id));
    }

    [Fact]
    public async Task Recuperacao_diz_que_o_contexto_mudou_quando_o_Harness_mudou_no_intervalo()
    {
        using var cancel = new CancellationTokenSource();
        _reply = (method, _) =>
        {
            if (method == ProtocolMethods.EngineeringHarness) cancel.Cancel();
            cancel.Token.ThrowIfCancellationRequested();
            return Canned(method);
        };
        var interrupted = await _boot.StartProjectAsync(_projectId, AutonomyLevel.Preparation, "ui", "test", cancel.Token);
        var versionAtStart = interrupted.ContextVersion;
        // O Harness foi aplicado enquanto o Boot estava parado: o lock passa a existir.
        SpecificationFixture.Install(_project);
        var journey = new Journey(_project);
        await journey.ApplyAsync(await journey.PlanAsync());

        _reply = null;
        var recovered = await _boot.ResumeAsync(_projectId, interrupted.Id, CancellationToken.None);

        Assert.NotEqual(versionAtStart, recovered.ContextVersion);
        Assert.Contains(recovered.Result!.Validations, line => line.Contains("contexto do projeto mudou", StringComparison.Ordinal));
    }

    [Fact]
    public void Boot_que_a_queda_deixou_em_andamento_vira_interrompido_ao_subir_o_motor()
    {
        var live = new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Executing, CreatedAt = Now, UpdatedAt = Now };
        live.Steps.Add(new BootStep { Id = "a", Status = StepStatuses.Running });
        var done = new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Completed, CreatedAt = Now, UpdatedAt = Now };
        _store.Save(live);
        _store.Save(done);

        var count = BootService.MarkInterrupted(_store, _clock);

        Assert.Equal(1, count);
        Assert.Equal(BootStates.Interrupted, _store.Find(_projectId, live.Id)!.State);
        Assert.Equal(StepStatuses.Pending, _store.Find(_projectId, live.Id)!.Steps[0].Status);
        Assert.Equal(BootStates.Completed, _store.Find(_projectId, done.Id)!.State);
    }

    [Theory]
    [InlineData(OperationClass.Read, StepStatuses.Pending)]
    [InlineData(OperationClass.Query, StepStatuses.Pending)]
    [InlineData(OperationClass.Analysis, StepStatuses.Pending)]
    [InlineData(OperationClass.Preparation, StepStatuses.Pending)]
    [InlineData(OperationClass.Configuration, StepStatuses.Blocked)]
    [InlineData(OperationClass.InternalChange, StepStatuses.Blocked)]
    [InlineData(OperationClass.ExternalChange, StepStatuses.Blocked)]
    [InlineData(OperationClass.Sensitive, StepStatuses.Blocked)]
    [InlineData(OperationClass.Destructive, StepStatuses.Blocked)]
    public void Passo_em_andamento_na_queda_so_volta_a_fila_se_refazer_nao_duplica_efeito(OperationClass operation, string expected)
    {
        var live = new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Executing, CreatedAt = Now, UpdatedAt = Now };
        live.Steps.Add(new BootStep { Id = "a", Operation = operation, Status = StepStatuses.Running });
        _store.Save(live);

        BootService.MarkInterrupted(_store, _clock);

        var step = _store.Find(_projectId, live.Id)!.Steps[0];
        Assert.Equal(expected, step.Status);
        if (expected == StepStatuses.Blocked) Assert.Contains("pode já ter alterado algo", step.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Retomada_nao_refaz_o_passo_que_altera_algo_e_o_resultado_nao_o_conta_como_feito()
    {
        var live = new BootRecord
        {
            Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Executing, Plan = new BootPlan { Objective = "x" }, CreatedAt = Now, UpdatedAt = Now
        };
        live.Steps.Add(new BootStep
        {
            Id = "capability:engineering.harness_status", Kind = StepKinds.Capability, CapabilityId = "engineering.harness_status",
            Method = ProtocolMethods.EngineeringHarness, Operation = OperationClass.InternalChange, Status = StepStatuses.Running
        });
        _store.Save(live);
        BootService.MarkInterrupted(_store, _clock);

        _calls.Clear();
        var recovered = await _boot.ResumeAsync(_projectId, live.Id, CancellationToken.None);

        Assert.DoesNotContain(_calls, call => call.Method == ProtocolMethods.EngineeringHarness);
        var step = recovered.Steps.Single(step => step.CapabilityId == "engineering.harness_status");
        Assert.Equal(StepStatuses.Blocked, step.Status);
        Assert.Contains("pode já ter alterado algo", step.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancelar_durante_um_passo_que_altera_algo_tambem_o_deixa_bloqueado()
    {
        await SeedProfileAsync();
        using var cancel = new CancellationTokenSource();
        _reply = (method, _) =>
        {
            if (method == ProtocolMethods.EngineeringHarness) cancel.Cancel();
            cancel.Token.ThrowIfCancellationRequested();
            return Canned(method);
        };

        var interrupted = await _boot.StartProjectAsync(_projectId, AutonomyLevel.Preparation, "ui", "test", cancel.Token);

        var harness = interrupted.Steps.Single(step => step.CapabilityId == "engineering.harness_status");
        Assert.Equal(harness.Operation <= OperationClass.Preparation ? StepStatuses.Pending : StepStatuses.Blocked, harness.Status);
    }

    private sealed class RefusesToSave(IBootStore inner, string bootId) : IBootStore
    {
        public void Save(BootRecord record)
        {
            if (record.Id == bootId) throw new UnauthorizedAccessException("Arquivo somente leitura.");
            inner.Save(record);
        }

        public BootRecord? Find(string? projectId, string id) => inner.Find(projectId, id);
        public IReadOnlyList<BootRecord> List(string? projectId) => inner.List(projectId);
        public IReadOnlyList<BootRecord> ListAll() => inner.ListAll();
        public IReadOnlyList<BootRef> ListIds() => inner.ListIds();
        public int Count(string? projectId) => inner.Count(projectId);
        public bool Delete(string? projectId, string id) => inner.Delete(projectId, id);
    }

    [Fact]
    public void Boot_que_nao_aceita_gravacao_fica_de_fora_da_varredura_e_os_outros_viram_interrompidos()
    {
        var stuck = new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Executing, CreatedAt = Now, UpdatedAt = Now };
        var live = new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Executing, CreatedAt = Now, UpdatedAt = Now };
        _store.Save(stuck);
        _store.Save(live);
        var skipped = new List<string>();

        var count = BootService.MarkInterrupted(new RefusesToSave(_store, stuck.Id), _clock, skipped.Add);

        Assert.Equal(1, count);
        Assert.Contains(stuck.Id, Assert.Single(skipped), StringComparison.Ordinal);
        Assert.Equal(BootStates.Executing, _store.Find(_projectId, stuck.Id)!.State);
        Assert.Equal(BootStates.Interrupted, _store.Find(_projectId, live.Id)!.State);
    }

    [Fact]
    public void Boot_que_nao_le_fica_de_fora_e_o_outro_em_andamento_vira_interrompido()
    {
        var stuck = new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Executing, CreatedAt = Now, UpdatedAt = Now };
        var live = new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Executing, CreatedAt = Now, UpdatedAt = Now };
        _store.Save(stuck);
        _store.Save(live);
        var locked = Path.Combine(_project.DataDir, "projects", _projectId, "boots", stuck.Id + ".json");
        var skipped = new List<string>();

        int count;
        using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            count = BootService.MarkInterrupted(_store, _clock, skipped.Add);

        Assert.Equal(1, count);
        Assert.Contains(stuck.Id, Assert.Single(skipped), StringComparison.Ordinal);
        Assert.DoesNotContain(live.Id, skipped[0], StringComparison.Ordinal);
        Assert.Equal(BootStates.Executing, _store.Find(_projectId, stuck.Id)!.State);
        Assert.Equal(BootStates.Interrupted, _store.Find(_projectId, live.Id)!.State);
        // Com o arquivo liberado, a partida seguinte confere o que esta pulou.
        Assert.Equal(1, BootService.MarkInterrupted(_store, _clock, skipped.Add));
        Assert.Equal(BootStates.Interrupted, _store.Find(_projectId, stuck.Id)!.State);
    }

    [Fact]
    public void O_armazenamento_recusa_id_malformado_e_isola_arquivo_corrompido()
    {
        var good = new BootRecord { Id = BootIds.New(), ProjectId = _projectId, CreatedAt = Now, UpdatedAt = Now };
        _store.Save(good);
        var folder = Path.Combine(_project.DataDir, "projects", _projectId, "boots");
        File.WriteAllText(Path.Combine(folder, "boot-aaaaaaaaaaaa.json"), "{ não é json");

        Assert.Single(_store.List(_projectId));
        Assert.Null(_store.Find(_projectId, "../../model"));
        Assert.Null(_store.Find(_projectId, "boot-zzzzzzzzzzzz"));
        Assert.Throws<InvalidOperationException>(() => _store.Save(new BootRecord { Id = "../x", ProjectId = _projectId }));
        Assert.Throws<EngineException>(() => _boot.Detail(_projectId, "../../x"));
    }

    [Fact]
    public async Task Ao_terminar_um_Boot_o_historico_do_projeto_volta_ao_limite_e_o_novo_fica()
    {
        for (var i = 0; i < BootRetention.Keep + BootRetention.Slack + 5; i++)
            _store.Save(new BootRecord { Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Completed, CreatedAt = Now.AddDays(-30).AddMinutes(i), UpdatedAt = Now });

        var boot = await Start("Quais tecnologias o projeto usa?");

        Assert.Equal(BootRetention.Keep, _store.Count(_projectId));
        Assert.NotNull(_store.Find(_projectId, boot.Id));
    }

    [Fact]
    public void Registro_de_projeto_nao_autorizado_nao_e_lido_nem_listado()
    {
        var other = Ids();
        Assert.Equal("PROJECT_NOT_AUTHORIZED", Assert.Throws<EngineException>(() => _boot.List(other)).Code);
        Assert.Equal("PROJECT_NOT_AUTHORIZED", Assert.Throws<EngineException>(() => _boot.Detail(other, BootIds.New())).Code);

        static string Ids() => "p-00000000beef";
    }

    [Fact]
    public void O_status_mostra_o_que_esta_pronto_e_o_que_depende_de_algo()
    {
        var all = _boot.Capabilities(_projectId);

        Assert.Equal(CapabilityCatalog.All.Count, all.Count);
        Assert.Equal(CapabilityAvailability.Available, all.Single(e => e.Status.Capability.Id == "engineering.harness_status").Status.Availability);
        // O pedido de engenharia não exige provedor (a tela segue sem modelo); a ideia ao projeto exige.
        Assert.Equal(CapabilityAvailability.Available, all.Single(e => e.Status.Capability.Id == "engineering.request").Status.Availability);
        Assert.Equal(CapabilityAvailability.NotConfigured, all.Single(e => e.Status.Capability.Id == "ideas.idea_to_project").Status.Availability);
        Assert.Equal(CapabilityAvailability.DependsOnIntegration, all.Single(e => e.Status.Capability.Id == "management.risks").Status.Availability);
        Assert.Equal(PermissionVerdict.Denied, all.Single(e => e.Status.Capability.Id == "management.risks").Decision.Verdict);
        Assert.Equal(PermissionVerdict.HandoffOnly, all.Single(e => e.Status.Capability.Id == "engineering.configure").Decision.Verdict);

        var semProjeto = _boot.Capabilities(null);
        Assert.Equal(CapabilityAvailability.BlockedByPermission, semProjeto.Single(e => e.Status.Capability.Id == "engineering.harness_status").Status.Availability);
    }

    [Fact]
    public async Task Pedir_a_revisao_pela_conversa_traz_o_parecer_de_cada_juiz_e_nao_chama_de_aprovada_a_que_ficou_incompleta()
    {
        _reply = (method, _) => method == ProtocolMethods.QualityReviewStart
            ? new JsonObject
            {
                ["review"] = new JsonObject
                {
                    ["verdict"] = ReviewVerdicts.Approved,
                    ["counts"] = new JsonObject { ["files"] = 3, ["filesAnalyzed"] = 3, ["confirmed"] = 0, ["needsCheck"] = 0, ["recommendations"] = 0 },
                    ["judges"] = new JsonArray(
                        new JsonObject { ["id"] = "requirements", ["name"] = "Requisitos", ["verdict"] = ReviewVerdicts.Approved },
                        new JsonObject { ["id"] = "model", ["name"] = "Revisão por modelo de IA", ["verdict"] = ReviewVerdicts.NotRun },
                        new JsonObject { ["id"] = JudgeIds.Final, ["name"] = "Veredito final", ["verdict"] = ReviewVerdicts.Approved })
                }
            }
            : Canned(method);

        var boot = await Start("Revise as alterações antes do commit");

        Assert.Equal("quality.review_changes", boot.Intent!.CapabilityId);
        Assert.StartsWith("Revisão parcial", boot.Result!.Headline);
        Assert.Equal(["Requisitos", "Revisão por modelo de IA"], boot.Result.Judges!.Verdicts!.Select(v => v.Name));
        Assert.Equal([ReviewVerdicts.Approved, ReviewVerdicts.NotRun], boot.Result.Judges.Verdicts!.Select(v => v.Verdict));
        Assert.Equal(["Avaliação incompleta. Não rodaram: Revisão por modelo de IA."], boot.Result.Pending);
        Assert.Empty(boot.Result.Changes);
    }

    private Task<BootRecord> StartWithProgress(string text, BootProgressSink progress) =>
        _boot.StartAsync(new BootStartRequest(_projectId, text, null, null, PermissionEvaluator.Ceiling, "ui", "test", null, progress), CancellationToken.None);

    [Fact]
    public async Task O_andamento_sai_enquanto_o_pedido_roda_e_so_com_o_que_aconteceu()
    {
        var events = new List<(string Type, JsonObject Data)>();

        var boot = await StartWithProgress("Quais tecnologias o projeto usa?", (type, data) => events.Add((type, data.DeepClone().AsObject())));

        var states = events.Where(e => e.Type == BootProgressEvents.State).Select(e => e.Data["state"]!.GetValue<string>()).ToList();
        Assert.Equal([BootStates.Created, BootStates.Interpreting, BootStates.Planned, BootStates.Executing], states.Take(4));
        Assert.Equal(BootStates.Completed, states.Last());
        // Cada transição publicada é uma que o registro gravou, na mesma ordem.
        Assert.Equal(boot.Checkpoints.Select(c => c.State), states);
        Assert.All(events, e => Assert.Equal(boot.Id, e.Data["bootId"]!.GetValue<string>()));

        var plan = Assert.Single(events, e => e.Type == BootProgressEvents.Plan).Data["steps"]!.AsArray();
        Assert.Equal(boot.Steps.Select(s => s.Id), plan.Select(s => s!["id"]!.GetValue<string>()));
        // O planejador já dá como feitos os passos de reconhecer e conferir; nenhum passo nasce em andamento.
        Assert.DoesNotContain(plan, s => s!["status"]!.GetValue<string>() == StepStatuses.Running);

        // Cada passo que rodou aparece começando e terminando, e o fim bate com o que ficou no registro.
        foreach (var step in boot.Steps.Where(s => s.StartedAt is not null))
        {
            var mine = events.Where(e => e.Type == BootProgressEvents.Step && e.Data["id"]!.GetValue<string>() == step.Id).Select(e => e.Data["status"]!.GetValue<string>()).ToList();
            Assert.Equal(StepStatuses.Running, mine.First());
            Assert.Equal(step.Status, mine.Last());
        }
        Assert.Equal(BootStates.Completed, boot.State);
    }

    [Fact]
    public async Task Um_pedido_barrado_publica_o_plano_mas_nenhum_passo_em_andamento()
    {
        var events = new List<string>();

        var boot = await StartWithProgress("Quero que atue nas tarefas disponivel no Jira", (type, _) => events.Add(type));

        Assert.Equal(BootOutcomes.NeedsInput, boot.Result!.Outcome);
        Assert.Contains(BootProgressEvents.Plan, events);
        Assert.DoesNotContain(BootProgressEvents.Step, events);
    }

    [Fact]
    public async Task Quem_acompanha_falhar_nao_derruba_o_pedido()
    {
        var boot = await StartWithProgress("Quais tecnologias o projeto usa?", (_, _) => throw new InvalidOperationException("acompanhamento quebrado"));

        Assert.Equal((BootStates.Completed, BootOutcomes.Answered), (boot.State, boot.Result!.Outcome));
    }

    [Fact]
    public async Task O_acompanhamento_nao_vai_para_o_registro_gravado()
    {
        var boot = await StartWithProgress("Quais tecnologias o projeto usa?", (_, _) => { });

        var stored = _store.Find(boot.ProjectId, boot.Id);

        Assert.NotNull(stored);
        Assert.DoesNotContain("progress", System.Text.Json.JsonSerializer.Serialize(stored), StringComparison.OrdinalIgnoreCase);
    }
}
