using System.Text.Json.Nodes;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// Entrega 5.8: os estados de paridade são lidos sem gravar nada, e a declaração é ato da pessoa, guardada no motor fora do espaço de comparação.
// Os projetos daqui são pastas temporárias e as respostas do runtime de IA são as fixtures do contrato: não há par real nesta suíte.
public sealed class ModernizationParityTests : IDisposable
{
    private const string Credential = "SENTINELA-credencial-da-sessao-aaaaaaaaaaaaaaaa";
    private const string Legacy = "capability:entry_point:lib/app_router.dart#ep:page /pedidos";
    private const string OtherLegacy = "capability:entry_point:lib/app_router.dart#ep:page /relatorios";
    private const string Modern = "capability:entry_point:src/app/ajuda/page.tsx#ep:page /ajuda";
    private const string Gone = "capability:entry_point:lib/app_router.dart#ep:page /sumiu";
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);

    private readonly TempProject _legacy = new();
    private readonly TempProject _modern = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly FakeClock _clock = new() { UtcNow = Now };
    private readonly FileParityDeclarationStore _store;
    private readonly ParitySpaceClientTests.FakeRuntime _runtime = new();
    private readonly ModernizationPairService _pairs;
    private readonly ModernizationParityService _service;
    private readonly string _pairId;
    private string _states = "sem-declaracao";
    // As capacidades do legado que a revisão lida deixou de ter: a declaração sobre uma delas volta órfã.
    private readonly HashSet<string> _missing = new(StringComparer.Ordinal) { Gone };

    public ModernizationParityTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(DataDir));
        var legacyId = _workspace.Authorize(_legacy.Root).Project!.ProjectId;
        var modernId = _workspace.Authorize(_modern.Root).Project!.ProjectId;
        _store = new FileParityDeclarationStore(DataDir);
        _runtime.Reply = request => request.Text("schema") switch
        {
            ParityStateWire.StartSchema => States(request),
            "ai.parity.match.start.v1" => Matched(request),
            _ => With(request, ParitySpaceClientTests.Ack(request.Text("action") == ParityActions.Drop ? "apagado" : "pronto"))
        };
        var observations = new FileParityObservationStore(DataDir);
        _pairs = new ModernizationPairService(_workspace, new FileModernizationPairStore(DataDir), _clock, new ParitySpaceClient(_runtime, DataDir),
            new ParityMatchClient(_runtime, DataDir), _store, observations);
        _service = new ModernizationParityService(_pairs, _store, new ParityStateClient(_runtime, DataDir), _clock,
            new ParityObservationReader(observations, new FileAssessmentStore(DataDir)));
        _pairId = _pairs.Create(legacyId, modernId).Id;
    }

    private string DataDir => _legacy.DataDir;

    private string DeclarationsDir => Path.Combine(DataDir, "parity-declarations", _pairId);

    public void Dispose()
    {
        _legacy.Dispose();
        _modern.Dispose();
    }

    private static JsonObject With(JsonObject request, JsonObject ack)
    {
        ack["parityId"] = request.Text("parityId");
        ack["pairId"] = request.Text("pairId");
        foreach (var role in new[] { ParityRoles.Legacy, ParityRoles.Modern })
            ack["sides"]![role]!["projectId"] = request["sides"]![role]!["projectId"]!.GetValue<string>();
        return ack;
    }

    private static JsonObject Matched(JsonObject request)
    {
        var ack = With(request, ParityMatchClientTests.Ack(request.Text("action") == ParityMatchActions.Run ? "calculado" : "lido"));
        ack["cut"]!["limit"] = request["limit"]!.GetValue<int>();
        return ack;
    }

    // A fixture do contrato com os ids do pedido e o efeito de cada declaração que ele levou: sem a capacidade, órfã; com ela, sem efeito.
    private JsonObject States(JsonObject request)
    {
        var ack = With(request, ParityStateClientTests.Ack(_states));
        if (ack["matching"]!["state"]!.GetValue<string>() != ParityMatchStates.Ready) return ack;
        var sent = request["declarations"]!.AsArray().Select(item => (Id: item!["id"]!.GetValue<string>(), Orphaned: _missing.Contains(item[ParityRoles.Legacy]!.GetValue<string>()))).ToList();
        var orphaned = sent.Count(item => item.Orphaned);
        ack["cut"]!["limit"] = request["limit"]!.GetValue<int>();
        ack["declarations"] = new JsonArray([.. sent.Select(item => (JsonNode)new JsonObject
        {
            ["id"] = item.Id,
            ["effect"] = item.Orphaned ? ParityDeclarationEffects.Orphaned : ParityDeclarationEffects.Idle,
            ["missing"] = item.Orphaned ? new JsonArray(ParityRoles.Legacy) : []
        })]);
        ack["summary"]!["declarations"] = new JsonObject
        {
            ["received"] = sent.Count, ["applied"] = 0, ["idle"] = sent.Count - orphaned, ["overridden"] = 0, ["orphaned"] = orphaned
        };
        if (orphaned > 0)
        {
            ack["status"] = "completed_with_limitations";
            ack["limitations"] = new JsonArray(ParityStateClientTests.Ack("com-declaracoes")["limitations"]![0]!.DeepClone());
        }
        return ack;
    }

    private Task<ParityDeclared> Declare(string verdict, string legacy = Legacy, string? modern = Modern, string? reason = null) =>
        _service.DeclareAsync(_pairId, new ParityDeclarationRequest(verdict, legacy, modern, reason), CancellationToken.None);

    private List<JsonObject> StateRequests() => [.. _runtime.Seen.Where(request => request.Text("schema") == ParityStateWire.StartSchema)];

    private static string[] SentIds(JsonObject request) => [.. request["declarations"]!.AsArray().Select(item => item!["id"]!.GetValue<string>())];

    private static string? Code(JsonObject response) => response["error"]?["code"]?.GetValue<string>();

    private static string Line(string method, JsonObject parameters, string? auth = null)
    {
        var envelope = new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters };
        if (auth is not null) envelope["auth"] = auth;
        return envelope.ToJsonString();
    }

    private EngineSession Session(ChannelAuthenticator? channels = null) =>
        new("test", workspace: _workspace, modernizationPairs: _pairs, modernizationParity: _service, channels: channels);

    [Fact]
    public async Task Ler_a_paridade_so_le_e_nao_grava_nada()
    {
        var view = await _service.ReadAsync(_pairId, CancellationToken.None);

        var request = Assert.Single(_runtime.Seen);
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.parity.state.start.v1.schema.json"), request));
        Assert.Equal(ParityMatchActions.Read, request.Text("action"));
        Assert.Empty(request["declarations"]!.AsArray());
        Assert.Equal(4, view.Parity.Summary!.Capabilities);
        Assert.Empty(view.Declarations);
        Assert.False(Directory.Exists(Path.Combine(DataDir, "parity-declarations")));
    }

    [Fact]
    public async Task Declarar_guarda_autor_data_e_ordem_fora_do_espaco_e_das_pastas_dos_projetos()
    {
        var declared = await Declare(ParityVerdicts.Refuse);

        var stored = Assert.Single(_store.List(_pairId));
        Assert.Matches("^pdc-[0-9a-f]{12}$", declared.DeclarationId);
        Assert.Equal(
            new ParityDeclaration(declared.DeclarationId, _pairId, 1, ParityVerdicts.Refuse, Legacy, Modern, null, ApprovalOrigins.Person, Now, null),
            stored);
        Assert.False(declared.Redacted);
        Assert.Equal([declared.DeclarationId], declared.View.Declarations.Select(item => item.Id));
        Assert.True(declared.View.Declarations[0].InForce);
        Assert.Equal([declared.DeclarationId], declared.View.Parity.Declarations.Select(item => item.Id));
        Assert.True(File.Exists(Path.Combine(DeclarationsDir, declared.DeclarationId + ".json")));
        // Nada dentro das pastas dos dois projetos nem da pasta dos índices e do espaço do par.
        Assert.Empty(Directory.EnumerateFileSystemEntries(_legacy.Root));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_modern.Root));
        Assert.False(Directory.Exists(Path.Combine(DataDir, "parity")));
    }

    [Fact]
    public async Task Declarar_de_novo_cria_outra_que_aponta_para_a_anterior_sem_tocar_nela()
    {
        var first = await Declare(ParityVerdicts.Refuse);
        var firstPath = Path.Combine(DeclarationsDir, first.DeclarationId + ".json");
        var before = File.ReadAllBytes(firstPath);
        _clock.UtcNow = Now.AddHours(1);

        var second = await Declare(ParityVerdicts.Confirm);
        var other = await Declare(ParityVerdicts.NotApplicable, OtherLegacy, modern: null, reason: "O relatório saiu do escopo do produto novo.");

        Assert.Equal(before, File.ReadAllBytes(firstPath));
        var stored = _store.List(_pairId);
        Assert.Equal([first.DeclarationId, second.DeclarationId, other.DeclarationId], stored.Select(item => item.Id));
        Assert.Equal([1, 2, 3], stored.Select(item => item.Sequence));
        Assert.Equal([null, first.DeclarationId, null], stored.Select(item => item.Supersedes));
        Assert.Equal(Now.AddHours(1), stored[1].DeclaredAt);
        // A lista devolvida vem da mais nova para a mais antiga, e a substituída diz por qual.
        var listed = other.View.Declarations;
        Assert.Equal([other.DeclarationId, second.DeclarationId, first.DeclarationId], listed.Select(item => item.Id));
        Assert.Equal([null, null, second.DeclarationId], listed.Select(item => item.SupersededBy));
        // Ao runtime vai só a que vale de cada assunto.
        Assert.Equal([second.DeclarationId, other.DeclarationId], SentIds(StateRequests()[^1]));
    }

    [Fact]
    public async Task Declaracao_sobre_a_capacidade_exige_o_motivo_e_sobre_o_par_exige_as_duas_capacidades()
    {
        var noReason = await Assert.ThrowsAsync<ParamException>(() => Declare(ParityVerdicts.Replaced, modern: null));
        var blankReason = await Assert.ThrowsAsync<ParamException>(() => Declare(ParityVerdicts.NotApplicable, modern: null, reason: "   "));
        var noModern = await Assert.ThrowsAsync<ParamException>(() => Declare(ParityVerdicts.Confirm, modern: null));
        var extraModern = await Assert.ThrowsAsync<ParamException>(() => Declare(ParityVerdicts.Replaced, reason: "Virou outro fluxo."));
        var unknown = await Assert.ThrowsAsync<ParamException>(() => Declare("validated"));
        var longReason = await Assert.ThrowsAsync<ParamException>(() => Declare(ParityVerdicts.Replaced, modern: null, reason: new string('a', ModernizationParityService.MaxReason + 1)));

        Assert.Contains("'reason' é obrigatório", noReason.Message);
        Assert.Contains("'reason' é obrigatório", blankReason.Message);
        Assert.Contains("'modernCapabilityId' é obrigatório", noModern.Message);
        Assert.Contains("'modernCapabilityId' não cabe", extraModern.Message);
        Assert.Contains("'verdict'", unknown.Message);
        Assert.Contains("'reason' passa", longReason.Message);
        Assert.Empty(_store.List(_pairId));
        Assert.Empty(_runtime.Seen);
    }

    [Fact]
    public async Task O_motivo_e_guardado_sem_segredo_e_nao_viaja_para_o_runtime()
    {
        var declared = await Declare(ParityVerdicts.Replaced, modern: null, reason: "Trocado pelo painel novo.\nChave antiga: AKIAIOSFODNN7EXAMPLE.");

        var onDisk = File.ReadAllText(Path.Combine(DeclarationsDir, declared.DeclarationId + ".json"));
        Assert.True(declared.Redacted);
        Assert.DoesNotContain("AKIAIOSFODNN7EXAMPLE", onDisk);
        Assert.Contains("Trocado pelo painel novo", _store.List(_pairId)[0].Reason);
        Assert.DoesNotContain(StateRequests(), request => request.ToJsonString().Contains("Trocado", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("sem-casamento")]
    [InlineData("desatualizado")]
    public async Task Sem_casamento_valido_a_declaracao_e_recusada_e_nada_e_gravado(string states)
    {
        _states = states;

        var error = await Assert.ThrowsAsync<EngineException>(() => Declare(ParityVerdicts.Refuse));

        Assert.Equal(ModernizationParityService.NotReady, error.Code);
        Assert.Empty(_store.List(_pairId));
    }

    [Fact]
    public async Task Capacidade_que_nao_existe_na_revisao_lida_e_recusada_e_nada_e_gravado()
    {
        var error = await Assert.ThrowsAsync<EngineException>(() => Declare(ParityVerdicts.Replaced, Gone, modern: null, reason: "Tela que não existe."));

        Assert.Equal(ModernizationParityService.SubjectMissing, error.Code);
        Assert.Empty(_store.List(_pairId));
    }

    [Fact]
    public async Task A_declaracao_sobrevive_a_recalcular_o_casamento_e_a_refazer_o_espaco()
    {
        var declared = await Declare(ParityVerdicts.Refuse);
        var before = File.ReadAllBytes(Path.Combine(DeclarationsDir, declared.DeclarationId + ".json"));

        var computed = await _service.ComputeAsync(_pairId, CancellationToken.None);

        Assert.Contains(_runtime.Seen, request => request.Text("schema") == "ai.parity.match.start.v1" && request.Text("action") == ParityMatchActions.Run);
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(DeclarationsDir, declared.DeclarationId + ".json")));
        Assert.Equal([declared.DeclarationId], computed.Declarations.Select(item => item.Id));
        Assert.Equal([declared.DeclarationId], SentIds(StateRequests()[^1]));
    }

    [Fact]
    public async Task Quando_a_capacidade_declarada_some_a_declaracao_fica_orfa_e_guardada_e_volta_a_valer_se_ela_voltar()
    {
        var declared = await Declare(ParityVerdicts.Refuse);
        _missing.Add(Legacy);

        var gone = await _service.ReadAsync(_pairId, CancellationToken.None);
        _missing.Remove(Legacy);
        var back = await _service.ReadAsync(_pairId, CancellationToken.None);

        var orphaned = Assert.Single(gone.Parity.Declarations);
        Assert.Equal((ParityDeclarationEffects.Orphaned, declared.DeclarationId), (orphaned.Effect, orphaned.Id));
        Assert.Equal([ParityRoles.Legacy], orphaned.Missing);
        Assert.Contains(gone.Parity.Limitations, limitation => limitation.Code == "DECLARATIONS_ORPHANED");
        // Órfã não é apagada: continua guardada, listada e mandada, e volta a ter efeito se a capacidade reaparecer.
        Assert.Equal([declared.DeclarationId], gone.Declarations.Select(item => item.Id));
        Assert.Equal(ParityDeclarationEffects.Idle, Assert.Single(back.Parity.Declarations).Effect);
        Assert.Single(_store.List(_pairId));
    }

    [Fact]
    public async Task Remover_o_par_apaga_as_declaracoes_dele()
    {
        await Declare(ParityVerdicts.Refuse);

        await _pairs.RemoveAsync(_pairId, CancellationToken.None);

        Assert.False(Directory.Exists(DeclarationsDir));
    }

    [Fact]
    public async Task O_armazenamento_recusa_regravar_uma_declaracao_e_ignora_arquivo_fora_do_formato()
    {
        var declared = await Declare(ParityVerdicts.Refuse);
        var stored = _store.List(_pairId)[0];
        var path = Path.Combine(DeclarationsDir, declared.DeclarationId + ".json");
        var before = File.ReadAllBytes(path);

        var error = Assert.Throws<EngineException>(() => _store.Add(stored with { Verdict = ParityVerdicts.Confirm }));
        File.WriteAllText(Path.Combine(DeclarationsDir, "pdc-ffffffffffff.json"), "{ isto não é uma declaração");
        File.WriteAllText(Path.Combine(DeclarationsDir, "pdc-eeeeeeeeeeee.json"), File.ReadAllText(path).Replace(_pairId, "pair-ffffffffffff"));

        Assert.Equal(FileParityDeclarationStore.AlreadyRecorded, error.Code);
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(stored, Assert.Single(_store.List(_pairId)));
        Assert.Throws<EngineException>(() => _store.List("../fora"));
        Assert.Throws<EngineException>(() => _store.Add(stored with { Id = "../fora" }));
    }

    [Fact]
    public void Declarar_e_calcular_sao_so_da_pessoa_e_ler_e_aberto()
    {
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.ModernizationParityDeclare));
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.ModernizationParityCompute));
        Assert.Equal(MethodRoles.Open, MethodRoles.Required(ProtocolMethods.ModernizationParityGet));
        Assert.All(ProtocolMethods.ModernizationParity, method => Assert.Contains(method, ProtocolMethods.Slow));
        // Nenhuma ficha do Boot oferece os métodos da paridade: a leitura pela IDE terá ferramenta própria, e a escrita não tem caminho de agente.
        Assert.DoesNotContain(CapabilityCatalog.All, capability => capability.Methods.Intersect(ProtocolMethods.ModernizationParity).Any());
    }

    [Fact]
    public async Task Nenhum_canal_de_agente_grava_declaracao_nem_dispara_o_calculo()
    {
        var session = Session(ChannelAuthenticator.RequireCredential());
        session.Handle(Line("engine.hello", new JsonObject { ["protocol"] = new JsonArray(1), ["hostVersion"] = "teste" }, Credential));
        var declare = new JsonObject { ["pairId"] = _pairId, ["verdict"] = ParityVerdicts.Refuse, ["legacyCapabilityId"] = Legacy, ["modernCapabilityId"] = Modern };
        var compute = new JsonObject { ["pairId"] = _pairId };
        var tries = new (string Name, string? Auth, string? Actor)[]
        {
            ("sem credencial", null, null),
            ("sem credencial com actor person forjado", null, "person"),
            ("credencial errada", "SENTINELA-credencial-errada-ccccccccccccccccccccccc", "person")
        };

        foreach (var (name, auth, actor) in tries)
        {
            foreach (var (method, body) in new[] { (ProtocolMethods.ModernizationParityDeclare, declare), (ProtocolMethods.ModernizationParityCompute, compute) })
            {
                var parameters = body.DeepClone().AsObject();
                if (actor is not null) parameters["actor"] = actor;
                var response = session.Handle(Line(method, parameters, auth)).Response;
                Assert.True(Code(response) == ProtocolErrorCodes.ActorNotPermitted, $"{method} [{name}] respondeu {response.ToJsonString()}");
            }
        }
        // O Boot (por onde passam as ferramentas MCP e o que um modelo planejou) e as rotinas também não são a pessoa.
        foreach (var who in new[] { ChannelIdentity.Boot, ChannelIdentity.Routine })
        {
            var declared = await Assert.ThrowsAsync<EngineException>(() => session.DispatchInternalAsync(who, ProtocolMethods.ModernizationParityDeclare, declare.DeepClone().AsObject(), CancellationToken.None));
            var computed = await Assert.ThrowsAsync<EngineException>(() => session.DispatchInternalAsync(who, ProtocolMethods.ModernizationParityCompute, compute.DeepClone().AsObject(), CancellationToken.None));
            Assert.Equal((ProtocolErrorCodes.ActorNotPermitted, ProtocolErrorCodes.ActorNotPermitted), (declared.Code, computed.Code));
        }

        // A recusa vem antes de qualquer tratador: nada foi gravado e o runtime de IA não foi chamado.
        Assert.Empty(_store.List(_pairId));
        Assert.Empty(_runtime.Seen);
        // Ler continua aberto ao mesmo canal, e a pessoa, com a credencial, declara.
        var read = session.Handle(Line(ProtocolMethods.ModernizationParityGet, compute.DeepClone().AsObject())).Response;
        var person = session.Handle(Line(ProtocolMethods.ModernizationParityDeclare, declare.DeepClone().AsObject(), Credential)).Response;
        Assert.Null(Code(read));
        Assert.Null(Code(person));
        Assert.Equal(ApprovalOrigins.Person, Assert.Single(_store.List(_pairId)).Author);
    }

    [Fact]
    public void Pelo_protocolo_a_paridade_e_lida_calculada_e_declarada()
    {
        var session = Session();
        JsonObject Call(string method, JsonObject parameters) => session.Handle(Line(method, parameters)).Response;

        var read = Call(ProtocolMethods.ModernizationParityGet, new JsonObject { ["pairId"] = _pairId });
        var computed = Call(ProtocolMethods.ModernizationParityCompute, new JsonObject { ["pairId"] = _pairId, ["limit"] = 50 });
        var refused = Call(ProtocolMethods.ModernizationParityDeclare,
            new JsonObject { ["pairId"] = _pairId, ["verdict"] = ParityVerdicts.Refuse, ["legacyCapabilityId"] = Legacy, ["modernCapabilityId"] = Modern });
        _clock.UtcNow = Now.AddMinutes(5);
        var confirmed = Call(ProtocolMethods.ModernizationParityDeclare,
            new JsonObject { ["pairId"] = _pairId, ["verdict"] = ParityVerdicts.Confirm, ["legacyCapabilityId"] = Legacy, ["modernCapabilityId"] = Modern });
        var replaced = Call(ProtocolMethods.ModernizationParityDeclare,
            new JsonObject { ["pairId"] = _pairId, ["verdict"] = ParityVerdicts.Replaced, ["legacyCapabilityId"] = OtherLegacy, ["reason"] = "O relatório virou painel no produto novo." });
        var missingReason = Call(ProtocolMethods.ModernizationParityDeclare,
            new JsonObject { ["pairId"] = _pairId, ["verdict"] = ParityVerdicts.NotApplicable, ["legacyCapabilityId"] = OtherLegacy });
        var unknownPair = Call(ProtocolMethods.ModernizationParityGet, new JsonObject { ["pairId"] = "pair-ffffffffffff" });

        Assert.Equal(50, computed["result"]!["parity"]!["cut"]!["limit"]!.GetValue<int>());
        Assert.Equal(ProtocolErrorCodes.InvalidParams, Code(missingReason));
        Assert.Equal(ModernizationPairService.NotFound, Code(unknownPair));
        Assert.Equal(3, replaced["result"]!["declarations"]!.AsArray().Count);

        var ids = new[] { refused, confirmed, replaced }.Select(response => response["result"]!["declarationId"]!.GetValue<string>()).ToList();
        string Normalize(string text)
        {
            text = text.Replace(_pairId, "pair-000000000001");
            for (var index = 0; index < ids.Count; index++) text = text.Replace(ids[index], $"pdc-00000000000{index + 1}");
            return text.Replace(read["result"]!["parity"]!["legacy"]!["projectId"]!.GetValue<string>(), "p-000000000001")
                .Replace(read["result"]!["parity"]!["modern"]!["projectId"]!.GetValue<string>(), "p-000000000002");
        }

        ModernizationDestinationTests.Golden("modernization-parity.json", read["result"]!, Normalize);
        ModernizationDestinationTests.Golden("modernization-parity-declare.json", replaced["result"]!, Normalize);
    }
}
