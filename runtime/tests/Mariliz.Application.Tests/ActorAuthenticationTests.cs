using System.Reflection;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Iteration;
using Mariliz.Application.Learning;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Learning;
using Mariliz.Infrastructure.Pipeline;

namespace Mariliz.Application.Tests;

// O motor sabe de forma verificável quem chama: o papel vem do canal (credencial do hello), nunca do campo "actor" do pedido. Aqui: a política por
// declaração, o reconhecimento do canal e o agente tentando cada método da pessoa. Os valores abaixo são sentinelas de teste, não credenciais de verdade.
public sealed class ActorAuthenticationTests : IDisposable
{
    private const string Credential = "SENTINELA-credencial-da-sessao-aaaaaaaaaaaaaaaa";
    private const string OtherSessionCredential = "SENTINELA-credencial-de-outra-sessao-bbbbbbbbbbbb";
    private const string BodySentinel = "SENTINELA-texto-do-corpo-do-pedido";

    private PrOpsHarness? _p;
    private readonly MemoryAudit _audit = new();

    public void Dispose() => _p?.Dispose();

    private sealed class NoEvidence : IIterationEvidence
    {
        public Task<IterationFacts> ReadAsync(PipelineTask task, IReadOnlyList<DeliveryPlanStep>? explicitPlan, CancellationToken ct) =>
            throw new InvalidOperationException("A decisão não devia chegar à avaliação.");
    }

    private async Task<(EngineSession Session, string ProjectId)> StartAsync(ChannelAuthenticator channels)
    {
        _p = await PrOpsHarness.CreateAsync();
        var lessons = new LessonService(_p.H.Workspace, new FileLessonStore(_p.H.DataDir), _p.H.Clock, []);
        var iteration = new IterationService(_p.H.Workspace, _p.PipelineStore, _p.Pipeline, new FileIterationStore(_p.H.DataDir), new NoEvidence(), _p.H.Clock, lessons: lessons);
        var session = new EngineSession("0.0.0-teste", pipeline: _p.Pipeline, iteration: iteration, learning: lessons, pullRequestOps: _p.Service,
            channels: channels, channelAudit: _audit);
        return (session, _p.ProjectId);
    }

    private static string Line(string method, JsonObject? parameters, string? auth, string id = "t-1")
    {
        var envelope = new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = id, ["method"] = method };
        if (auth is not null) envelope["auth"] = auth;
        if (parameters is not null) envelope["params"] = parameters;
        return envelope.ToJsonString();
    }

    private static JsonObject Hello() => new() { ["protocol"] = new JsonArray(1), ["hostVersion"] = "teste" };

    private static string? Code(JsonObject response) => response["error"]?["code"]?.GetValue<string>();

    // Os métodos da pessoa que esta sessão serve, tirados da política declarada (não de uma lista escrita aqui).
    private static IReadOnlyList<string> ServedPersonMethods(EngineSession session)
    {
        var served = session.Handle(Line("engine.hello", Hello(), null)).Response["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()).ToHashSet();
        return [.. MethodRoles.Methods(MethodRoles.Person).Where(served.Contains)];
    }

    [Fact]
    public void A_tabela_de_papeis_monta_sem_metodo_declarado_duas_vezes()
    {
        // Um método em dois papéis derruba o construtor estático e, com ele, todo pedido ao motor (TypeInitializationException).
        Assert.Null(Record.Exception(() => MethodRoles.IsDeclared(ProtocolMethods.RunList)));
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.QualityPublicationConfirm));
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.QualityPublicationPreview));
    }

    [Fact]
    public void Todo_metodo_do_protocolo_declara_o_papel_que_exige()
    {
        var methods = typeof(ProtocolMethods).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string)).Select(field => (string)field.GetRawConstantValue()!).ToList();

        var undeclared = methods.Where(method => !MethodRoles.IsDeclared(method)).Order(StringComparer.Ordinal).ToList();

        Assert.True(undeclared.Count == 0, "Método novo sem papel declarado em MethodRoles (aberto ou só da pessoa): " + string.Join(", ", undeclared));
        Assert.Empty(MethodRoles.Methods(MethodRoles.Open).Intersect(MethodRoles.Methods(MethodRoles.Person)));
    }

    [Fact]
    public void Um_metodo_que_ninguem_declarou_fica_so_com_a_pessoa()
    {
        Assert.Equal(MethodRoles.Person, MethodRoles.Required("pipeline.nova.escrita"));
    }

    [Fact]
    public void Decisoes_licoes_passos_e_pull_request_sao_so_da_pessoa()
    {
        string[] sensitive =
        [
            .. new[] { ProtocolMethods.PipelineDecisionApprove, ProtocolMethods.PipelineDecisionRequestChanges, ProtocolMethods.PipelineDecisionReject, ProtocolMethods.PipelineDecisionAnalyze },
            .. ProtocolMethods.PullRequestWrite,
            ProtocolMethods.LearningLessonPropose, ProtocolMethods.LearningLessonEvaluate, ProtocolMethods.LearningLessonVersion,
            ProtocolMethods.LearningLessonPromote, ProtocolMethods.LearningLessonReject,
            ProtocolMethods.PipelineTaskCreate, ProtocolMethods.PipelineTaskAdvance, ProtocolMethods.PipelineTaskRegister, ProtocolMethods.PipelineTaskSkip,
            ProtocolMethods.PipelineTaskReopen, ProtocolMethods.PipelineTaskOpen, ProtocolMethods.PipelineTaskSync, ProtocolMethods.PipelineTaskHandoff,
            ProtocolMethods.PlanningApprove, ProtocolMethods.KnowledgeRegistryApprove, ProtocolMethods.KnowledgeSharedPromote,
            .. ProtocolMethods.Permission, ProtocolMethods.AuthorizeWorkspace, ProtocolMethods.AgentRun, ProtocolMethods.ConnectionCreate, ProtocolMethods.DatabaseQuery
        ];

        Assert.All(sensitive, method => Assert.Equal(MethodRoles.Person, MethodRoles.Required(method)));
    }

    // O Boot e as rotinas executam o que a ficha do catálogo diz: se uma ficha apontasse para um método da pessoa, a capacidade quebraria em silêncio.
    [Fact]
    public void O_que_o_boot_executa_direto_nunca_exige_a_pessoa()
    {
        var direct = CapabilityCatalog.All.Where(capability => capability.Mode == ExecutionMode.Direct).Select(capability => capability.Method!).Distinct().ToList();

        Assert.NotEmpty(direct);
        var blocked = direct.Where(method => MethodRoles.Required(method) != MethodRoles.Open).Order(StringComparer.Ordinal).ToList();
        Assert.True(blocked.Count == 0, "Ficha Direct do Boot que exige a pessoa: " + string.Join(", ", blocked));
    }

    [Fact]
    public void Sem_credencial_o_canal_nunca_vira_pessoa_e_a_primeira_credencial_vira_a_referencia()
    {
        var channels = ChannelAuthenticator.RequireCredential();

        Assert.Equal(("agent", "not_bound"), (channels.Identify(Credential).Role, channels.Identify(Credential).Why));
        Assert.Equal("no_credential", channels.Bind(null).Why);
        Assert.Equal("credential_invalid", channels.Bind("curta").Why);
        Assert.Equal("credential_invalid", channels.Bind(new string('x', ChannelAuthenticator.MaxCredentialChars + 1)).Why);
        Assert.Equal("credential_invalid", channels.Bind(Credential + "\n").Why);

        Assert.True(channels.Bind(Credential).IsPerson);
        Assert.True(channels.Identify(Credential).IsPerson);
        Assert.Equal("no_credential", channels.Identify(null).Why);
        Assert.Equal("credential_invalid", channels.Identify(OtherSessionCredential).Why);
        // Outra credencial depois da primeira não troca a referência.
        Assert.Equal("credential_invalid", channels.Bind(OtherSessionCredential).Why);
        Assert.True(channels.Identify(Credential).IsPerson);
        Assert.Equal("agent", channels.Identify(OtherSessionCredential).Role);
    }

    [Fact]
    public void Quem_monta_a_sessao_em_codigo_e_a_pessoa_e_o_atrator_do_canal_e_o_do_papel()
    {
        Assert.True(ChannelAuthenticator.InProcess().Identify(null).IsPerson);
        Assert.Equal(("person", "agent", "engine"), (ChannelIdentity.Ui.Actor, ChannelIdentity.Boot.Actor, ChannelIdentity.Routine.Actor));
    }

    [Fact]
    public async Task O_hello_diz_o_papel_que_o_motor_reconheceu()
    {
        var (session, _) = await StartAsync(ChannelAuthenticator.RequireCredential());

        var anonymous = session.Handle(Line("engine.hello", Hello(), null)).Response["result"]!["channel"]!;
        var legit = session.Handle(Line("engine.hello", Hello(), Credential)).Response["result"]!["channel"]!;
        var other = session.Handle(Line("engine.hello", Hello(), OtherSessionCredential)).Response["result"]!["channel"]!;

        Assert.Equal("agent", anonymous["role"]!.GetValue<string>());
        Assert.Equal("person", legit["role"]!.GetValue<string>());
        Assert.Equal("agent", other["role"]!.GetValue<string>());
        // A credencial errada no hello é uma tentativa: fica na trilha. Quem só não mandou credencial (cliente antigo) não é.
        Assert.Single(_audit.Entries, entry => entry.Action == AuditActions.ChannelDenied);
    }

    [Fact]
    public async Task O_agente_tentando_cada_metodo_da_pessoa_e_recusado_e_auditado_sem_conteudo_sensivel()
    {
        var (session, projectId) = await StartAsync(ChannelAuthenticator.RequireCredential());
        session.Handle(Line("engine.hello", Hello(), Credential));
        var methods = ServedPersonMethods(session);
        Assert.Contains(ProtocolMethods.PipelineDecisionApprove, methods);
        Assert.Contains(ProtocolMethods.ManagementPullRequestConfirm, methods);
        Assert.Contains(ProtocolMethods.LearningLessonPromote, methods);
        Assert.Contains(ProtocolMethods.PipelineTaskSkip, methods);

        var tries = new (string Name, string? Auth, string? Actor)[]
        {
            ("sem credencial", null, null),
            ("sem credencial com actor person forjado", null, "person"),
            ("credencial errada", "SENTINELA-credencial-errada-ccccccccccccccccccccccc", "person"),
            ("credencial de outra sessão", OtherSessionCredential, "person"),
            ("credencial curta", "x", "person"),
            ("credencial longa demais", new string('z', 4000), "person")
        };
        var refused = 0;
        foreach (var method in methods)
        {
            foreach (var (name, auth, actor) in tries)
            {
                var body = new JsonObject { ["projectId"] = projectId, ["note"] = BodySentinel };
                if (actor is not null) body["actor"] = actor;
                var response = session.Handle(Line(method, body, auth)).Response;
                Assert.True(Code(response) == ProtocolErrorCodes.ActorNotPermitted, $"{method} [{name}] respondeu {response.ToJsonString()}");
                Assert.DoesNotContain(BodySentinel, response.ToJsonString(), StringComparison.Ordinal);
                Assert.DoesNotContain(Credential, response.ToJsonString(), StringComparison.Ordinal);
                refused++;
            }
        }

        Assert.True(refused >= 4 * tries.Length);
        var denied = _audit.Entries.Where(entry => entry.Action == AuditActions.ChannelDenied).ToList();
        Assert.NotEmpty(denied);
        // A trilha tem teto: passado dele, uma só linha avisa que o resto foi omitido.
        Assert.True(denied.Count <= 52, $"{denied.Count} linhas na trilha");
        var recorded = denied.Select(entry => JsonNode.Parse(entry.Detail)!.AsObject()).Where(entry => entry["method"] is not null).ToList();
        Assert.All(recorded, entry =>
        {
            Assert.Equal("agent", entry["role"]!.GetValue<string>());
            Assert.Equal("person", entry["required"]!.GetValue<string>());
            Assert.Contains(entry["reason"]!.GetValue<string>(), new[] { "no_credential", "credential_invalid", "actor_mismatch" });
        });
        Assert.DoesNotContain(denied, entry => entry.Detail.Contains(BodySentinel, StringComparison.Ordinal) || entry.Detail.Contains(Credential, StringComparison.Ordinal)
            || entry.Detail.Contains(OtherSessionCredential, StringComparison.Ordinal) || entry.Detail.Contains(projectId, StringComparison.Ordinal));
        // Nada foi gravado: a recusa vem antes de qualquer tratador.
        Assert.Empty(_p!.Pipeline.List(projectId, null));
    }

    [Fact]
    public async Task A_interface_legitima_passa_e_o_ator_gravado_e_o_do_canal()
    {
        var (session, projectId) = await StartAsync(ChannelAuthenticator.RequireCredential());
        session.Handle(Line("engine.hello", Hello(), Credential));

        var created = session.Handle(Line(ProtocolMethods.PipelineTaskCreate, new JsonObject { ["projectId"] = projectId, ["key"] = "ABC-1", ["kind"] = "bugfix", ["risk"] = "low" }, Credential)).Response;
        var withActor = session.Handle(Line(ProtocolMethods.PipelineTaskCreate, new JsonObject { ["projectId"] = projectId, ["key"] = "ABC-2", ["kind"] = "bugfix", ["risk"] = "low", ["actor"] = "person" }, Credential)).Response;

        Assert.Null(Code(created));
        Assert.Null(Code(withActor));
        var history = _p!.Pipeline.Get(projectId, null, "ABC-1").Task.History;
        // O que a pessoa fez leva o ator do canal; o que o motor deduz sozinho (passos dispensados pelo risco) continua sendo do motor.
        Assert.Equal("person", Assert.Single(history, transition => transition.Kind == "create").Actor);
        Assert.DoesNotContain(history, transition => transition.Actor == "agent");
        Assert.DoesNotContain(_audit.Entries, entry => entry.Action == AuditActions.ChannelDenied);
    }

    [Fact]
    public async Task A_pessoa_declarando_outro_ator_e_recusada_em_vez_de_obedecida()
    {
        var (session, projectId) = await StartAsync(ChannelAuthenticator.RequireCredential());
        session.Handle(Line("engine.hello", Hello(), Credential));

        foreach (var forged in new[] { "agent", "engine", "root" })
        {
            var response = session.Handle(Line(ProtocolMethods.PipelineTaskCreate,
                new JsonObject { ["projectId"] = projectId, ["key"] = "ABC-3", ["kind"] = "bugfix", ["risk"] = "low", ["actor"] = forged }, Credential)).Response;
            Assert.Equal(ProtocolErrorCodes.ActorNotPermitted, Code(response));
        }

        Assert.Empty(_p!.Pipeline.List(projectId, null));
        Assert.Contains(_audit.Entries, entry => entry.Detail.Contains("actor_mismatch", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Os_metodos_abertos_continuam_respondendo_ao_canal_sem_credencial_e_o_desconhecido_continua_desconhecido()
    {
        var (session, projectId) = await StartAsync(ChannelAuthenticator.RequireCredential());

        var list = session.Handle(Line(ProtocolMethods.PipelineTaskList, new JsonObject { ["projectId"] = projectId }, null)).Response;
        var unknown = session.Handle(Line("pipeline.nao.existe", new JsonObject(), null)).Response;

        Assert.Null(Code(list));
        Assert.Equal(ProtocolErrorCodes.MethodNotFound, Code(unknown));
    }

    [Fact]
    public async Task Boot_e_rotina_nunca_executam_metodo_da_pessoa()
    {
        var (session, projectId) = await StartAsync(ChannelAuthenticator.InProcess());
        var body = new JsonObject { ["projectId"] = projectId, ["taskId"] = "tsk-000000000000", ["reason"] = "Aprovo isto mesmo." };

        foreach (var who in new[] { ChannelIdentity.Boot, ChannelIdentity.Routine })
        {
            foreach (var method in new[] { ProtocolMethods.PipelineDecisionApprove, ProtocolMethods.ManagementPullRequestConfirm, ProtocolMethods.LearningLessonPromote })
            {
                var error = await Assert.ThrowsAsync<EngineException>(() => session.DispatchInternalAsync(who, method, body.DeepClone().AsObject(), CancellationToken.None));
                Assert.Equal(ProtocolErrorCodes.ActorNotPermitted, error.Code);
            }

            var read = await session.DispatchInternalAsync(who, ProtocolMethods.PipelineTaskList, new JsonObject { ["projectId"] = projectId }, CancellationToken.None);
            Assert.NotNull(read["tasks"]);
        }

        Assert.True(_audit.Entries.Count(entry => entry.Action == AuditActions.ChannelDenied) >= 6);
    }

    // As fixtures de contracts/fixtures/golden são o que o motor responde de verdade; o formato do envelope e do hello vem dos schemas em contracts/schemas/protocol.
    [Fact]
    public async Task O_hello_autenticado_e_a_recusa_respeitam_os_contratos_e_as_fixtures_saem_do_motor()
    {
        var (session, projectId) = await StartAsync(ChannelAuthenticator.RequireCredential());
        var envelope = ContractFiles.Schema("protocol", "envelope.v1.schema.json");
        var request = ContractFiles.ReadFixture("valid", "request.engine.hello.authenticated.json")!;

        var hello = session.Handle(request.ToJsonString()).Response;
        var denied = session.Handle(Line(ProtocolMethods.PipelineTaskSkip, new JsonObject { ["projectId"] = projectId, ["taskId"] = "tsk-000000000000", ["stepId"] = "intake" }, null, "r-4")).Response;

        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("protocol", "methods", "engine.hello.params.schema.json"), request["params"]));
        Assert.True(ContractFiles.IsValid(envelope, hello));
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("protocol", "methods", "engine.hello.result.schema.json"), hello["result"]));
        Assert.True(ContractFiles.IsValid(envelope, denied));
        Assert.Equal("person", hello["result"]!["channel"]!["role"]!.GetValue<string>());
        GoldenFixtures.Check("protocol-hello-channel", hello["result"]!["channel"]!);
        GoldenFixtures.Check("protocol-error-actor-not-permitted", denied);
        Assert.Equal(ContractFiles.ReadFixture("valid", "response.error.actor-not-permitted.json")!["error"]!.ToJsonString(), denied["error"]!.ToJsonString());
    }

    [Fact]
    public async Task Sem_canal_configurado_a_sessao_montada_em_codigo_segue_como_a_pessoa()
    {
        var (session, projectId) = await StartAsync(ChannelAuthenticator.InProcess());

        var created = session.Handle(Line(ProtocolMethods.PipelineTaskCreate, new JsonObject { ["projectId"] = projectId, ["key"] = "ABC-4", ["kind"] = "bugfix", ["risk"] = "low" }, null)).Response;

        Assert.Null(Code(created));
        Assert.Equal("person", session.Handle(Line("engine.hello", Hello(), null)).Response["result"]!["channel"]!["role"]!.GetValue<string>());
    }
}
