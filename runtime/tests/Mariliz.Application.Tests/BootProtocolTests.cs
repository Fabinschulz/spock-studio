using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Integrations;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// O Boot pelo protocolo, com os serviços de verdade por baixo: o que ele "executa" passa pelos mesmos tratadores que a interface chama.
public sealed class BootProtocolTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly EngineSession _session;
    private readonly string _projectId;
    private readonly string _projectName;
    private readonly FakeClock _clock = new() { UtcNow = Now };

    public BootProtocolTests()
    {
        var clock = _clock;
        var audit = new MemoryAudit();
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        _projectName = Path.GetFileName(_project.Root.TrimEnd(Path.DirectorySeparatorChar));
        var hub = new IntegrationHub(new FileIntegrationStore(_project.DataDir), new FileSyncedDataStore(_project.DataDir), new MemoryVault(),
            new ConnectorRegistry([]), engine.Workspace, clock, audit);
        var profileStore = new FileTechnologyProfileStore(_project.DataDir);
        var profiles = new TechnologyProfileService(engine.Configure, hub, engine.Workspace, profileStore, clock);
        var harness = new HarnessStatusService(engine.Workspace, new TestFilesFactory(), clock);
        var registry = new CapabilityRegistry();
        var boot = new BootService(engine.Workspace, registry, new IntentRecognizer(registry),
            new BootFactsProbe(engine.Workspace, null, hub, null, harness, profileStore), new BootPlanner(registry), new FileBootStore(_project.DataDir), clock, audit,
            new ContextEngine(engine.Workspace, harness, profileStore, new TiktokenTokenizers(), clock, hub));
        // Brief sem índice: o plano sai dos sinais do pedido (mesmo critério do spock_boot / Centro).
        _session = new EngineSession("test", workspace: engine.Workspace, configure: engine.Configure, profiles: profiles, harness: harness, integrations: hub, runs: engine.Runs, boot: boot,
            taskBriefs: () => new TaskBriefReader(null, null, null));
    }

    public void Dispose() => _project.Dispose();

    private JsonObject Call(string method, JsonObject parameters) =>
        _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    private JsonObject Result(string method, JsonObject parameters)
    {
        var response = Call(method, parameters);
        return response["result"]?.AsObject() ?? throw new InvalidOperationException(response.ToJsonString());
    }

    [Fact]
    public void Os_metodos_do_Boot_sao_anunciados_no_hello_e_roteados()
    {
        var hello = _session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "h", ["method"] = "engine.hello",
            ["params"] = new JsonObject { ["protocol"] = new JsonArray(1), ["hostVersion"] = "t" }
        }.ToJsonString()).Response["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();

        Assert.All(ProtocolMethods.Boot, method => Assert.Contains(method, hello));
    }

    [Fact]
    public void Project_Boot_pelo_protocolo_analisa_de_verdade_e_deixa_o_projeto_intacto()
    {
        var before = _project.Fingerprint();

        var result = Result(ProtocolMethods.BootProject, new JsonObject { ["projectId"] = _projectId, ["source"] = "home" });
        var boot = result["boot"]!;

        Assert.Equal("completed", boot["state"]!.GetValue<string>());
        Assert.Equal("prepared", boot["result"]!["outcome"]!.GetValue<string>());
        Assert.Equal(before, _project.Fingerprint());
        // A análise real gravou o perfil na pasta de dados, e a leitura seguinte já o enxerga.
        var profile = Result("engineering.profile", new JsonObject { ["projectId"] = _projectId });
        Assert.NotNull(profile["profile"]);
        var steps = boot["steps"]!.AsArray();
        Assert.Contains(steps, step => step!["capabilityId"]?.GetValue<string>() == "engineering.analyze_project" && step["status"]!.GetValue<string>() == "completed");
        // Sem integração vinculada, as marcas de gestão aparecem como limitação, não como sucesso.
        Assert.Contains(steps, step => step!["capabilityId"]?.GetValue<string>() == "management.milestones" && step["status"]!.GetValue<string>() == "skipped");
    }

    [Fact]
    public void Boot_de_pedido_pelo_protocolo_encaminha_cada_dominio_pela_capacidade_certa()
    {
        // Esta sessão não tem o gateway de modelo, a gestão, a infraestrutura nem as ideias: o que depende deles aparece como
        // indisponível, em vez de o Boot prometer o que o motor não faz.
        (string Text, string Capability, string Outcome)[] flows =
        [
            ("Quais tecnologias o projeto usa?", "engineering.project_overview", "answered"),
            ("Como está o Harness?", "engineering.harness_status", "answered"),
            ("O projeto respeita Clean Architecture?", "standards.architecture", "answered"),
            ("O que os agentes podem fazer no meu projeto?", "standards.agent_policy", "answered"),
            ("Tem execução aguardando aprovação?", "platform.runs", "answered"),
            ("Conectar ferramentas", "connections.list", "answered"),
            ("Configurar meu ambiente", "engineering.configure", "handoff"),
            ("Qual modelo está ativo?", "ai.model_status", "unsupported"),
            ("Quais riscos o projeto tem?", "management.risks", "unsupported"),
            ("Provisionar a infraestrutura na AWS", "infrastructure.apply", "unsupported")
        ];

        foreach (var (text, capability, outcome) in flows)
        {
            var boot = Result(ProtocolMethods.BootStart, new JsonObject { ["projectId"] = _projectId, ["text"] = text })["boot"]!;
            Assert.Equal(capability, boot["intent"]!["capabilityId"]!.GetValue<string>());
            Assert.True(outcome == boot["result"]!["outcome"]!.GetValue<string>(), $"{text}: {boot.ToJsonString()}");
        }
    }

    [Fact]
    public void Autonomia_acima_do_teto_e_metodo_do_proprio_Boot_nao_passam()
    {
        var autonomy = Call(ProtocolMethods.BootStart, new JsonObject { ["text"] = "Conectar ferramentas", ["autonomy"] = 3 });
        var range = Call(ProtocolMethods.BootStart, new JsonObject { ["text"] = "Conectar ferramentas", ["autonomy"] = 9 });
        var project = Call(ProtocolMethods.BootProject, new JsonObject { ["projectId"] = "p-00000000dead" });

        Assert.Equal("BOOT_AUTONOMY_NOT_ENABLED", autonomy["error"]!["code"]!.GetValue<string>());
        Assert.Equal("INVALID_PARAMS", range["error"]!["code"]!.GetValue<string>());
        Assert.Equal("PROJECT_NOT_AUTHORIZED", project["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void A_lista_distingue_o_Boot_sem_resumo_e_so_oferece_retomar_o_que_tem_plano()
    {
        var store = new FileBootStore(_project.DataDir);
        var withPlan = new BootRecord
        {
            Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Interrupted, Request = "Quais riscos o projeto tem?",
            Plan = new BootPlan { Objective = "Quais riscos o projeto tem?" }, CreatedAt = Now, UpdatedAt = Now
        };
        var noPlan = new BootRecord
        {
            Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Interrupted, Request = new string('x', 300), CreatedAt = Now.AddMinutes(1), UpdatedAt = Now
        };
        var recovered = new BootRecord
        {
            Id = BootIds.New(), ProjectId = _projectId, State = BootStates.Interrupted, RecoveredByBootId = BootIds.New(),
            Plan = new BootPlan { Objective = "Já recuperado" }, CreatedAt = Now.AddMinutes(2), UpdatedAt = Now
        };
        foreach (var record in new[] { withPlan, noPlan, recovered }) store.Save(record);

        var boots = Result(ProtocolMethods.BootList, new JsonObject { ["projectId"] = _projectId })["boots"]!.AsArray();
        JsonNode Of(BootRecord record) => boots.Single(node => node!["id"]!.GetValue<string>() == record.Id)!;

        Assert.True(Of(withPlan)["resumable"]!.GetValue<bool>());
        Assert.Equal("Quais riscos o projeto tem?", Of(withPlan)["objective"]!.GetValue<string>());
        Assert.False(Of(noPlan)["resumable"]!.GetValue<bool>());
        Assert.False(Of(recovered)["resumable"]!.GetValue<bool>());
        // O pedido longo vira uma linha: o resumo da lista nunca devolve o texto inteiro.
        Assert.Equal(120, Of(noPlan)["objective"]!.GetValue<string>().Length);
    }

    [Fact]
    public void Project_Boot_nao_repete_a_mesma_linha_em_O_que_foi_consultado()
    {
        var boot = Result(ProtocolMethods.BootProject, new JsonObject { ["projectId"] = _projectId })["boot"]!;
        var consulted = boot["result"]!["consulted"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();

        Assert.NotEmpty(consulted);
        Assert.Equal(consulted.Count, consulted.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Lista_detalhe_e_capacidades_respondem_com_o_que_foi_gravado()
    {
        var started = Result(ProtocolMethods.BootStart, new JsonObject { ["projectId"] = _projectId, ["text"] = "Quais tecnologias o projeto usa?" })["boot"]!;
        var id = started["id"]!.GetValue<string>();

        var list = Result(ProtocolMethods.BootList, new JsonObject { ["projectId"] = _projectId })["boots"]!.AsArray();
        var detail = Result(ProtocolMethods.BootDetail, new JsonObject { ["projectId"] = _projectId, ["bootId"] = id })["boot"]!;
        var capabilities = Result(ProtocolMethods.BootCapabilities, new JsonObject { ["projectId"] = _projectId });

        Assert.Equal(id, list[0]!["id"]!.GetValue<string>());
        Assert.Equal(started["version"]!.GetValue<int>(), detail["version"]!.GetValue<int>());
        Assert.Equal(1, capabilities["autonomy"]!.GetValue<int>());
        Assert.Equal(CapabilityCatalog.All.Count, capabilities["capabilities"]!.AsArray().Count);
        var notFound = Call(ProtocolMethods.BootDetail, new JsonObject { ["projectId"] = _projectId, ["bootId"] = "boot-000000000000" });
        Assert.Equal("BOOT_NOT_FOUND", notFound["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void Resumo_de_resposta_real_le_o_formato_real_e_nao_cai_em_sem_dado()
    {
        (string Text, string Capability, string Starts)[] flows =
        [
            ("O projeto respeita Clean Architecture?", "standards.architecture", "2 projetos .NET"),
            ("O que os agentes podem fazer no meu projeto?", "standards.agent_policy", "22 regras de política"),
            ("Quero ver o catálogo de skills", "engineering.catalog", "39 componentes na biblioteca de capacidades")
        ];

        foreach (var (text, capability, starts) in flows)
        {
            var boot = Result(ProtocolMethods.BootStart, new JsonObject { ["projectId"] = _projectId, ["text"] = text })["boot"]!;
            var step = boot["steps"]!.AsArray().Single(item => item!["capabilityId"]?.GetValue<string>() == capability && item["kind"]!.GetValue<string>() == "capability")!;
            Assert.StartsWith(starts, step["summary"]!.GetValue<string>(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Start_com_anexos_grava_refs_e_validacao_honesta_sem_bytes()
    {
        var boot = Result(ProtocolMethods.BootStart, new JsonObject
        {
            ["projectId"] = _projectId,
            ["text"] = "Quais tecnologias o projeto usa?",
            ["attachments"] = new JsonArray
            {
                new JsonObject { ["name"] = "escopo.pdf", ["mediaType"] = "application/pdf", ["byteLength"] = 1024 }
            }
        })["boot"]!;

        var attachment = Assert.Single(boot["requestAttachments"]!.AsArray())!.AsObject();
        Assert.StartsWith("att-", attachment["id"]!.GetValue<string>());
        Assert.Equal("escopo.pdf", attachment["name"]!.GetValue<string>());

        var refs = boot["result"]!["attachmentRefs"]!.AsArray();
        Assert.Single(refs);
        Assert.Contains("Anexos indicados", boot["result"]!["validations"]!.AsArray().Select(node => node!.GetValue<string>()).First(line => line.Contains("Anexos indicados", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Contains("ainda não lê", boot["result"]!["validations"]!.AsArray().Select(node => node!.GetValue<string>()).First(line => line.Contains("ainda não lê", StringComparison.Ordinal)), StringComparison.Ordinal);

        var harness = boot["result"]!["harness"]!.AsObject();
        Assert.Equal(BootHarnessStates.Absent, harness["state"]!.GetValue<string>());
    }

    [Fact]
    public void Start_recusa_anexo_com_caminho_no_nome()
    {
        var bad = Call(ProtocolMethods.BootStart, new JsonObject
        {
            ["projectId"] = _projectId,
            ["text"] = "Pedido com anexo",
            ["attachments"] = new JsonArray { new JsonObject { ["name"] = "../x.txt" } }
        });
        Assert.Equal("BOOT_INVALID", bad["error"]!["code"]!.GetValue<string>());
    }

    private (BootRequestHandler Handler, string ProjectId, List<(string RunId, int Seq, string Type, JsonObject Data)> Events) HandlerWithRelay()
    {
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        var projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        var audit = new MemoryAudit();
        var hub = new IntegrationHub(new FileIntegrationStore(_project.DataDir), new FileSyncedDataStore(_project.DataDir), new MemoryVault(),
            new ConnectorRegistry([]), engine.Workspace, _clock, audit);
        var profileStore = new FileTechnologyProfileStore(_project.DataDir);
        var harness = new HarnessStatusService(engine.Workspace, new TestFilesFactory(), _clock);
        var registry = new CapabilityRegistry();
        var boot = new BootService(engine.Workspace, registry, new IntentRecognizer(registry),
            new BootFactsProbe(engine.Workspace, null, hub, null, harness, profileStore), new BootPlanner(registry), new FileBootStore(_project.DataDir), _clock, audit,
            new ContextEngine(engine.Workspace, harness, profileStore, new TiktokenTokenizers(), _clock, hub));
        var allMethods = typeof(ProtocolMethods).GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!).ToHashSet(StringComparer.Ordinal);
        boot.BindEngine(allMethods, (_, _, _) => Task.FromResult(new JsonObject()));
        var events = new List<(string RunId, int Seq, string Type, JsonObject Data)>();
        var relay = new EventRelay { Target = (runId, seq, type, data, _) => events.Add((runId, seq, type, data.DeepClone().AsObject())) };
        return (new BootRequestHandler(boot, engine.Workspace, null, relay), projectId, events);
    }

    [Fact]
    public async Task Boot_start_com_progressId_publica_o_andamento_nesse_canal_em_ordem()
    {
        var (handler, projectId, events) = HandlerWithRelay();

        var response = await handler.HandleAsync(ProtocolMethods.BootStart,
            new RequestParams(new JsonObject { ["projectId"] = projectId, ["text"] = "Quais tecnologias o projeto usa?", ["progressId"] = "home-1" }), CancellationToken.None);

        Assert.NotEmpty(events);
        Assert.All(events, e => Assert.Equal("home-1", e.RunId));
        Assert.Equal(Enumerable.Range(1, events.Count), events.Select(e => e.Seq));
        Assert.All(events, e => Assert.StartsWith("boot.", e.Type));
        var bootId = response["boot"]!["id"]!.GetValue<string>();
        Assert.All(events, e => Assert.Equal(bootId, e.Data["bootId"]!.GetValue<string>()));
        Assert.Equal(response["boot"]!["state"]!.GetValue<string>(), events.Last(e => e.Type == "boot.state").Data["state"]!.GetValue<string>());
    }

    [Fact]
    public async Task Boot_start_sem_progressId_nao_publica_nada_e_progressId_invalido_e_recusado()
    {
        var (handler, projectId, events) = HandlerWithRelay();

        await handler.HandleAsync(ProtocolMethods.BootStart,
            new RequestParams(new JsonObject { ["projectId"] = projectId, ["text"] = "Quais tecnologias o projeto usa?" }), CancellationToken.None);
        Assert.Empty(events);

        await Assert.ThrowsAsync<ParamException>(() => handler.HandleAsync(ProtocolMethods.BootStart,
            new RequestParams(new JsonObject { ["projectId"] = projectId, ["text"] = "oi", ["progressId"] = "tem espaço/e barra" }), CancellationToken.None));
    }

    [Fact]
    public async Task Boot_start_e_resume_recusam_sessionId_que_nao_e_de_conversa()
    {
        var (handler, projectId, _) = HandlerWithRelay();

        var start = await Assert.ThrowsAsync<ParamException>(() => handler.HandleAsync(ProtocolMethods.BootStart,
            new RequestParams(new JsonObject { ["projectId"] = projectId, ["text"] = "oi", ["sessionId"] = "../fora" }), CancellationToken.None));
        var resume = await Assert.ThrowsAsync<ParamException>(() => handler.HandleAsync(ProtocolMethods.BootResume,
            new RequestParams(new JsonObject { ["projectId"] = projectId, ["bootId"] = BootIds.New(), ["sessionId"] = "ses-xyz" }), CancellationToken.None));

        Assert.Contains("sessionId", start.Message);
        Assert.Contains("sessionId", resume.Message);
    }

    [Fact]
    public async Task Boot_start_de_mudanca_traz_brief_deterministico_e_leitura_nao()
    {
        // Sem workflows na sessão enxuta do protocolo, engineering.request fica Unavailable.
        // Aqui o Boot liga todas as rotas (como no motor completo) para o handoff valer e o brief aparecer.
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        var projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        var audit = new MemoryAudit();
        var hub = new IntegrationHub(new FileIntegrationStore(_project.DataDir), new FileSyncedDataStore(_project.DataDir), new MemoryVault(),
            new ConnectorRegistry([]), engine.Workspace, _clock, audit);
        var profileStore = new FileTechnologyProfileStore(_project.DataDir);
        var harness = new HarnessStatusService(engine.Workspace, new TestFilesFactory(), _clock);
        var registry = new CapabilityRegistry();
        var boot = new BootService(engine.Workspace, registry, new IntentRecognizer(registry),
            new BootFactsProbe(engine.Workspace, null, hub, null, harness, profileStore), new BootPlanner(registry), new FileBootStore(_project.DataDir), _clock, audit,
            new ContextEngine(engine.Workspace, harness, profileStore, new TiktokenTokenizers(), _clock, hub));
        var allMethods = typeof(ProtocolMethods).GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!).ToHashSet(StringComparer.Ordinal);
        boot.BindEngine(allMethods, (_, _, _) => Task.FromResult(new JsonObject()));
        var handler = new BootRequestHandler(boot, engine.Workspace, () => new TaskBriefReader(null, null, null));

        async Task<JsonObject> Start(string text) =>
            await handler.HandleAsync(ProtocolMethods.BootStart, new RequestParams(new JsonObject { ["projectId"] = projectId, ["text"] = text }), CancellationToken.None);

        var change = await Start("quero integrar pagamento neste projeto");
        var record = change["boot"]!;
        var brief = change["brief"]!.AsObject();

        Assert.Equal("handoff", record["result"]!["outcome"]!.GetValue<string>());
        Assert.Equal("engineering.request", record["intent"]!["capabilityId"]!.GetValue<string>());
        Assert.Equal("agent.task_brief", brief["capability"]!.GetValue<string>());
        Assert.Equal("feature", brief["kind"]!.GetValue<string>());
        Assert.Contains("review", brief["plan"]!["required"]!.AsArray().Select(node => node!.GetValue<string>()));
        var steps = brief["plan"]!["steps"]!.AsArray().Select(step => step!["id"]!.GetValue<string>()).ToList();
        Assert.Contains("context", steps);
        Assert.Contains("tests", steps);
        Assert.Contains("review", steps);

        var again = await Start("quero integrar pagamento neste projeto");
        Assert.Equal(
            string.Join(",", steps),
            string.Join(",", again["brief"]!["plan"]!["steps"]!.AsArray().Select(step => step!["id"]!.GetValue<string>())));

        // Reabrir o Boot antigo (detail) recompõe o mesmo checklist, sem gravar o brief no disco.
        var bootId = record["id"]!.GetValue<string>();
        var detail = await handler.HandleAsync(
            ProtocolMethods.BootDetail,
            new RequestParams(new JsonObject { ["projectId"] = projectId, ["bootId"] = bootId }),
            CancellationToken.None);
        Assert.Equal(
            string.Join(",", steps),
            string.Join(",", detail["brief"]!["plan"]!["steps"]!.AsArray().Select(step => step!["id"]!.GetValue<string>())));
        Assert.Equal("feature", detail["brief"]!["kind"]!.GetValue<string>());

        var answered = Result(ProtocolMethods.BootStart, new JsonObject
        {
            ["projectId"] = _projectId,
            ["text"] = "O projeto respeita Clean Architecture?"
        });
        Assert.Equal("answered", answered["boot"]!["result"]!["outcome"]!.GetValue<string>());
        Assert.Null(answered["brief"]);
        var answeredId = answered["boot"]!["id"]!.GetValue<string>();
        var answeredDetail = Result(ProtocolMethods.BootDetail, new JsonObject { ["projectId"] = _projectId, ["bootId"] = answeredId });
        Assert.Null(answeredDetail["brief"]);

        var outOfScope = Result(ProtocolMethods.BootStart, new JsonObject
        {
            ["projectId"] = _projectId,
            ["text"] = "me fala sobre carros"
        });
        Assert.Equal("unsupported", outOfScope["boot"]!["result"]!["outcome"]!.GetValue<string>());
        Assert.Null(outOfScope["brief"]);
    }

    // Os contratos que a interface valida com Zod. Regenere com MARILIZ_UPDATE_GOLDEN=1 quando a mudança for deliberada.
    [Fact]
    public void Fixtures_de_contrato_do_Boot()
    {
        // A lista ordena pelo instante; com o relógio parado a ordem dependeria do sorteio dos ids.
        JsonObject Step(string method, JsonObject parameters)
        {
            _clock.UtcNow += TimeSpan.FromMinutes(1);
            return Result(method, parameters);
        }

        var project = Step(ProtocolMethods.BootProject, new JsonObject { ["projectId"] = _projectId });
        var answered = Step(ProtocolMethods.BootStart, new JsonObject { ["projectId"] = _projectId, ["text"] = "Quais tecnologias o projeto usa?" });
        var handoff = Step(ProtocolMethods.BootStart, new JsonObject { ["projectId"] = _projectId, ["text"] = "Configurar meu ambiente" });
        var clarify = Step(ProtocolMethods.BootStart, new JsonObject { ["projectId"] = _projectId, ["text"] = "Quero ver o conhecimento e o catálogo" });
        var list = Result(ProtocolMethods.BootList, new JsonObject { ["projectId"] = _projectId });
        var capabilities = Result(ProtocolMethods.BootCapabilities, new JsonObject { ["projectId"] = _projectId });

        Golden("project.json", project);
        Golden("start-answered.json", answered);
        Golden("start-handoff.json", handoff);
        Golden("start-clarify.json", clarify);
        Golden("list.json", list);
        Golden("capabilities.json", capabilities);
    }

    private void Golden(string name, JsonObject result)
    {
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        var json = result.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).ReplaceLineEndings("\n");
        json = json.Replace(_projectName, "loja", StringComparison.Ordinal);
        json = Regex.Replace(json, "p-[0-9a-f]{12}", "p-000000000001");
        json = Regex.Replace(json, "ctx-[0-9a-f]{16}", "ctx-0000000000000000");
        json = Regex.Replace(json, @"reunido: \d+ itens", "reunido: 9 itens");
        json = Regex.Replace(json, "boot-[0-9a-f]{12}", match => ids.TryAdd(match.Value, $"boot-{ids.Count + 1:D12}") ? ids[match.Value] : ids[match.Value]);
        var path = ContractFiles.Path_("fixtures", "boot", name);
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, json + "\n");
            return;
        }
        Assert.True(json == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            $"boot/{name}: o resultado mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }
}
