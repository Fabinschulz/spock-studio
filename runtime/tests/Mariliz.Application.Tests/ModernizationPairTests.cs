using System.Text.Json.Nodes;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// Entrega 5.6: o par de modernização só existe por ato da pessoa, com os dois projetos autorizados, e fica guardado fora da pasta dos dois
// índices. Os projetos daqui são pastas temporárias: não há par real de legado e moderno nesta suíte.
public sealed class ModernizationPairTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
    private readonly TempProject _legacy = new();
    private readonly TempProject _modern = new();
    private readonly TempProject _other = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly string _legacyId;
    private readonly string _modernId;
    private readonly string _otherId;
    private readonly FakeClock _clock = new() { UtcNow = Now };
    private readonly FileModernizationPairStore _store;
    private readonly ParitySpaceClientTests.FakeRuntime _runtime = new();
    private readonly ModernizationPairService _service;
    private readonly EngineSession _session;

    public ModernizationPairTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(DataDir));
        _legacyId = _workspace.Authorize(_legacy.Root).Project!.ProjectId;
        _modernId = _workspace.Authorize(_modern.Root).Project!.ProjectId;
        _otherId = _workspace.Authorize(_other.Root).Project!.ProjectId;
        _store = new FileModernizationPairStore(DataDir);
        _runtime.Reply = request => request.Text("schema") == "ai.parity.match.start.v1"
            ? With(request, ParityMatchClientTests.Ack(request.Text("action") == ParityMatchActions.Run ? "calculado" : "lido"))
            : Reply(request, request.Text("action") switch
            {
                ParityActions.Open => "aberto",
                ParityActions.Drop => "apagado",
                _ => "pronto"
            });
        _service = new ModernizationPairService(_workspace, _store, _clock, new ParitySpaceClient(_runtime, DataDir), new ParityMatchClient(_runtime, DataDir),
            new FileParityDeclarationStore(DataDir), new FileParityObservationStore(DataDir));
        _session = new EngineSession("test", workspace: _workspace, modernizationPairs: _service);
    }

    private string DataDir => _legacy.DataDir;

    public void Dispose()
    {
        _legacy.Dispose();
        _modern.Dispose();
        _other.Dispose();
    }

    // A fixture do contrato com os ids do pedido: é o que o runtime de IA devolveria para este par.
    private static JsonObject Reply(JsonObject request, string fixture) => With(request, ParitySpaceClientTests.Ack(fixture));

    private static JsonObject With(JsonObject request, JsonObject ack)
    {
        ack["parityId"] = request.Text("parityId");
        ack["pairId"] = request.Text("pairId");
        foreach (var role in new[] { ParityRoles.Legacy, ParityRoles.Modern })
            ack["sides"]![role]!["projectId"] = request["sides"]![role]!["projectId"]!.GetValue<string>();
        return ack;
    }

    private JsonObject Call(string method, JsonObject parameters) =>
        _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    private static string? Code(JsonObject response) => response["error"]?["code"]?.GetValue<string>();

    private string[] Actions() => [.. _runtime.Seen.Select(request => request.Text("action"))];

    [Fact]
    public void Criar_o_par_guarda_os_dois_projetos_com_o_papel_de_cada_um()
    {
        var created = _service.Create(_legacyId, _modernId);

        var listed = Assert.Single(_service.List());
        Assert.Matches("^pair-[0-9a-f]{12}$", created.Id);
        Assert.Equal(created, listed);
        Assert.Equal((_legacyId, _modernId, Now), (listed.Legacy.ProjectId, listed.Modern.ProjectId, listed.CreatedAt));
        Assert.True(listed.Legacy.Authorized && listed.Modern.Authorized);
        Assert.Equal(_workspace.DisplayNameOf(_modernId), listed.Modern.DisplayName);
        Assert.Empty(_runtime.Seen);
    }

    [Fact]
    public void O_par_fica_num_arquivo_fora_da_pasta_dos_indices_e_fora_dos_dois_projetos()
    {
        _service.Create(_legacyId, _modernId);

        var file = Path.Combine(DataDir, "modernization-pairs.json");
        Assert.True(File.Exists(file));
        Assert.False(Directory.Exists(Path.Combine(DataDir, "projects")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_legacy.Root));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_modern.Root));
        Assert.Equal(_legacyId, Assert.Single(new FileModernizationPairStore(DataDir).List()).LegacyProjectId);
    }

    [Fact]
    public void Par_com_o_mesmo_projeto_dos_dois_lados_e_recusado()
    {
        var error = Assert.Throws<EngineException>(() => _service.Create(_legacyId, _legacyId));

        Assert.Equal(ModernizationPairService.Invalid, error.Code);
        Assert.Empty(_store.List());
    }

    [Fact]
    public void Par_com_projeto_nao_autorizado_e_recusado_dizendo_qual_lado()
    {
        _workspace.Forget(_modernId);

        var modern = Assert.Throws<EngineException>(() => _service.Create(_legacyId, _modernId));
        var legacy = Assert.Throws<EngineException>(() => _service.Create("p-ffffffffffff", _otherId));
        var malformed = Assert.Throws<EngineException>(() => _service.Create("../fora", _otherId));

        Assert.Equal(ModernizationPairService.ProjectNotAuthorized, modern.Code);
        Assert.Contains("projeto moderno", modern.Message);
        Assert.Equal(ModernizationPairService.ProjectNotAuthorized, legacy.Code);
        Assert.Contains("projeto legado", legacy.Message);
        Assert.Equal(ModernizationPairService.ProjectNotAuthorized, malformed.Code);
        Assert.Empty(_store.List());
    }

    [Fact]
    public void Os_mesmos_dois_projetos_nao_formam_outro_par_nem_com_os_papeis_trocados()
    {
        _service.Create(_legacyId, _modernId);

        var same = Assert.Throws<EngineException>(() => _service.Create(_legacyId, _modernId));
        var swapped = Assert.Throws<EngineException>(() => _service.Create(_modernId, _legacyId));
        var another = _service.Create(_legacyId, _otherId);

        Assert.Equal(ModernizationPairService.Exists, same.Code);
        Assert.Equal(ModernizationPairService.Exists, swapped.Code);
        Assert.Equal(2, _service.List().Count);
        Assert.Equal(_otherId, another.Modern.ProjectId);
    }

    [Fact]
    public async Task Par_inexistente_ou_com_id_fora_do_formato_e_dito_e_nao_chega_ao_runtime()
    {
        _service.Create(_legacyId, _modernId);

        var missing = await Assert.ThrowsAsync<EngineException>(() => _service.SpaceAsync("pair-ffffffffffff", CancellationToken.None));
        var malformed = await Assert.ThrowsAsync<EngineException>(() => _service.SpaceAsync("../modernization-pairs", CancellationToken.None));
        var removal = await Assert.ThrowsAsync<EngineException>(() => _service.RemoveAsync("pair-ffffffffffff", CancellationToken.None));

        Assert.Equal(ModernizationPairService.NotFound, missing.Code);
        Assert.Equal(ModernizationPairService.NotFound, malformed.Code);
        Assert.Equal(ModernizationPairService.NotFound, removal.Code);
        Assert.Empty(_runtime.Seen);
    }

    [Fact]
    public async Task Projeto_que_deixou_de_estar_autorizado_trava_a_leitura_do_par_mas_ele_continua_listado()
    {
        var pair = _service.Create(_legacyId, _modernId);
        _workspace.Forget(_legacyId);

        var state = await Assert.ThrowsAsync<EngineException>(() => _service.SpaceAsync(pair.Id, CancellationToken.None));
        var open = await Assert.ThrowsAsync<EngineException>(() => _service.OpenSpaceAsync(pair.Id, CancellationToken.None));

        Assert.Equal(ModernizationPairService.ProjectNotAuthorized, state.Code);
        Assert.Contains("projeto legado", state.Message);
        Assert.Equal(ModernizationPairService.ProjectNotAuthorized, open.Code);
        Assert.Empty(_runtime.Seen);
        var listed = Assert.Single(_service.List());
        Assert.False(listed.Legacy.Authorized);
        Assert.True(listed.Modern.Authorized);
    }

    [Fact]
    public async Task Conexao_com_escopo_so_enxerga_o_par_com_os_dois_projetos_no_vinculo()
    {
        var pair = _service.Create(_legacyId, _modernId);

        var legacyOnly = Assert.Throws<EngineException>(() => _service.Require(pair.Id, projectId => projectId == _legacyId));
        var modernOnly = await Assert.ThrowsAsync<EngineException>(() => _service.SpaceAsync(pair.Id, CancellationToken.None, projectId => projectId == _modernId));
        var both = _service.Require(pair.Id, projectId => projectId == _legacyId || projectId == _modernId);

        // Fora do vínculo o par responde como inexistente: a conexão não fica sabendo de projeto que não pode ler.
        Assert.Equal(ModernizationPairService.NotFound, legacyOnly.Code);
        Assert.Equal(ModernizationPairService.NotFound, modernOnly.Code);
        Assert.Equal(pair.Id, both.Id);
        Assert.Empty(_runtime.Seen);
    }

    [Fact]
    public async Task O_estado_do_espaco_so_le_e_abrir_e_um_pedido_proprio()
    {
        var pair = _service.Create(_legacyId, _modernId);

        var state = await _service.SpaceAsync(pair.Id, CancellationToken.None);
        var opened = await _service.OpenSpaceAsync(pair.Id, CancellationToken.None);

        Assert.Equal([ParityActions.Status, ParityActions.Open], Actions());
        Assert.Equal((ParitySpaceStates.Ready, ParitySpaceChanges.None), (state.Space.State, state.Space.Change));
        Assert.Equal(ParitySpaceChanges.Created, opened.Space.Change);
        Assert.All(_runtime.Seen, request =>
        {
            Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.parity.start.v1.schema.json"), request));
            Assert.Equal(DataDir, request.Text("knowledgeRoot"));
            Assert.Equal(_legacyId, request["sides"]!["legacy"]!["projectId"]!.GetValue<string>());
            Assert.DoesNotContain(_legacy.Root, request.ToJsonString().Replace(@"\\", @"\"));
        });
    }

    [Fact]
    public async Task O_casamento_do_par_so_le_calcular_e_um_pedido_proprio_e_so_vao_os_ids_e_a_raiz()
    {
        var pair = _service.Create(_legacyId, _modernId);

        var read = await _service.MatchAsync(pair.Id, CancellationToken.None, limit: 200);
        var computed = await _service.RunMatchAsync(pair.Id, CancellationToken.None);

        Assert.Equal([ParityMatchActions.Read, ParityMatchActions.Run], Actions());
        Assert.Equal((ParityMatchChanges.None, ParityMatchChanges.Computed), (read.Matching.Change, computed.Matching.Change));
        Assert.Equal(4, computed.Correspondences.Count);
        Assert.All(_runtime.Seen, request =>
        {
            Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.parity.match.start.v1.schema.json"), request));
            Assert.Equal(DataDir, request.Text("knowledgeRoot"));
            Assert.Equal(_modernId, request["sides"]!["modern"]!["projectId"]!.GetValue<string>());
            Assert.DoesNotContain(_modern.Root, request.ToJsonString().Replace(@"\\", @"\"));
        });
    }

    [Fact]
    public async Task O_casamento_nao_e_lido_com_projeto_sem_autorizacao_nem_fora_do_vinculo()
    {
        var pair = _service.Create(_legacyId, _modernId);

        var scoped = await Assert.ThrowsAsync<EngineException>(() => _service.MatchAsync(pair.Id, CancellationToken.None, projectId => projectId == _legacyId));
        _workspace.Forget(_modernId);
        var read = await Assert.ThrowsAsync<EngineException>(() => _service.MatchAsync(pair.Id, CancellationToken.None));
        var run = await Assert.ThrowsAsync<EngineException>(() => _service.RunMatchAsync(pair.Id, CancellationToken.None));
        var missing = await Assert.ThrowsAsync<EngineException>(() => _service.RunMatchAsync("pair-ffffffffffff", CancellationToken.None));

        Assert.Equal(ModernizationPairService.NotFound, scoped.Code);
        Assert.Equal((ModernizationPairService.ProjectNotAuthorized, ModernizationPairService.ProjectNotAuthorized), (read.Code, run.Code));
        Assert.Contains("projeto moderno", read.Message);
        Assert.Equal(ModernizationPairService.NotFound, missing.Code);
        Assert.Empty(_runtime.Seen);
    }

    [Fact]
    public async Task Remover_o_par_apaga_o_espaco_de_comparacao_e_tira_o_par_da_lista()
    {
        var pair = _service.Create(_legacyId, _modernId);
        var kept = _service.Create(_legacyId, _otherId);

        var removal = await _service.RemoveAsync(pair.Id, CancellationToken.None);

        Assert.True(removal.SpaceDropped);
        Assert.Empty(removal.Limitations);
        Assert.Equal([ParityActions.Drop], Actions());
        Assert.Equal(kept.Id, Assert.Single(_service.List()).Id);
    }

    [Fact]
    public async Task Remover_vale_com_projeto_que_saiu_das_pastas_autorizadas()
    {
        var pair = _service.Create(_legacyId, _modernId);
        _workspace.Forget(_legacyId);

        var removal = await _service.RemoveAsync(pair.Id, CancellationToken.None);

        Assert.True(removal.SpaceDropped);
        Assert.Empty(_service.List());
    }

    [Fact]
    public async Task Runtime_fora_do_ar_nao_segura_a_remocao_do_par_e_o_espaco_que_sobrou_e_dito()
    {
        var pair = _service.Create(_legacyId, _modernId);
        _runtime.Reply = _ => throw EngineErrors.AiRuntimeUnavailable("o processo não subiu");

        var removal = await _service.RemoveAsync(pair.Id, CancellationToken.None);

        Assert.False(removal.SpaceDropped);
        Assert.Equal(ParitySpaceClient.RuntimeUnavailable, Assert.Single(removal.Limitations).Code);
        Assert.Empty(_service.List());
    }

    [Fact]
    public async Task Runtime_fora_do_ar_vira_estado_desconhecido_com_o_motivo()
    {
        var pair = _service.Create(_legacyId, _modernId);
        _runtime.Reply = _ => throw EngineErrors.AiRuntimeUnavailable("o processo não subiu");

        var state = await _service.SpaceAsync(pair.Id, CancellationToken.None);

        Assert.False(state.Answered);
        Assert.Equal(ParitySpaceStates.Unknown, state.Space.State);
        Assert.Equal(ParitySpaceClient.RuntimeUnavailable, Assert.Single(state.Limitations).Code);
    }

    [Fact]
    public void Criar_e_remover_o_par_sao_so_da_pessoa_e_ler_e_aberto()
    {
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.ModernizationPairCreate));
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.ModernizationPairRemove));
        Assert.Equal(MethodRoles.Open, MethodRoles.Required(ProtocolMethods.ModernizationPairList));
        Assert.Equal(MethodRoles.Open, MethodRoles.Required(ProtocolMethods.ModernizationPairState));
        Assert.Contains(ProtocolMethods.ModernizationPairState, ProtocolMethods.Slow);
        Assert.Contains(ProtocolMethods.ModernizationPairRemove, ProtocolMethods.Slow);
    }

    [Fact]
    public void Pelo_protocolo_o_par_e_criado_listado_lido_e_removido()
    {
        var created = Call(ProtocolMethods.ModernizationPairCreate, new JsonObject { ["legacyProjectId"] = _legacyId, ["modernProjectId"] = _modernId });
        var pairId = created["result"]!["pair"]!["id"]!.GetValue<string>();
        var listed = Call(ProtocolMethods.ModernizationPairList, []);
        var state = Call(ProtocolMethods.ModernizationPairState, new JsonObject { ["pairId"] = pairId });
        var removed = Call(ProtocolMethods.ModernizationPairRemove, new JsonObject { ["pairId"] = pairId });
        var after = Call(ProtocolMethods.ModernizationPairList, []);

        Assert.Equal(_legacyId, created["result"]!["pair"]!["legacy"]!["projectId"]!.GetValue<string>());
        Assert.True(created["result"]!["pair"]!["modern"]!["authorized"]!.GetValue<bool>());
        Assert.Equal(pairId, Assert.Single(listed["result"]!["pairs"]!.AsArray())!["id"]!.GetValue<string>());
        var space = state["result"]!["space"]!;
        Assert.Equal(ParitySpaceStates.Ready, space["space"]!["state"]!.GetValue<string>());
        Assert.Equal(1, space["legacy"]!["graphRevision"]!.GetValue<int>());
        Assert.NotEmpty(space["blindSpots"]!.AsArray());
        Assert.True(removed["result"]!["removal"]!["spaceDropped"]!.GetValue<bool>());
        Assert.Empty(after["result"]!["pairs"]!.AsArray());
    }

    [Fact]
    public void A_lista_traz_os_projetos_autorizados_para_a_pessoa_escolher_os_dois_lados_so_com_id_e_nome()
    {
        var listed = Call(ProtocolMethods.ModernizationPairList, [])["result"]!;

        Assert.Empty(listed["pairs"]!.AsArray());
        var projects = listed["projects"]!.AsArray();
        Assert.Equal(new[] { _legacyId, _modernId, _otherId }.Order(StringComparer.Ordinal),
            projects.Select(project => project!["projectId"]!.GetValue<string>()).Order(StringComparer.Ordinal));
        Assert.All(projects, project => Assert.Equal(["projectId", "displayName"], project!.AsObject().Select(field => field.Key)));
        Assert.DoesNotContain(_legacy.Root, listed.ToJsonString());

        _workspace.Forget(_otherId);

        Assert.DoesNotContain(_otherId, Call(ProtocolMethods.ModernizationPairList, [])["result"]!["projects"]!.ToJsonString());
    }

    [Fact]
    public void As_respostas_do_par_pelo_protocolo_sao_as_das_fixtures_que_a_interface_valida()
    {
        var names = new[] { (_legacyId, "Loja Legada"), (_modernId, "Loja Web"), (_otherId, "Portal") };
        var created = Call(ProtocolMethods.ModernizationPairCreate, new JsonObject { ["legacyProjectId"] = _legacyId, ["modernProjectId"] = _modernId })["result"]!;
        var pairId = created["pair"]!["id"]!.GetValue<string>();
        var listed = Call(ProtocolMethods.ModernizationPairList, [])["result"]!;
        var removed = Call(ProtocolMethods.ModernizationPairRemove, new JsonObject { ["pairId"] = pairId })["result"]!;

        string Normalize(string text)
        {
            text = text.Replace(pairId, "pair-000000000001");
            // O nome antes do id: o nome de um projeto de teste é o nome da pasta, que não contém o id.
            foreach (var (id, name) in names) text = text.Replace($"\"{_workspace.DisplayNameOf(id)}\"", $"\"{name}\"");
            for (var index = 0; index < names.Length; index++) text = text.Replace(names[index].Item1, $"p-00000000000{index + 1}");
            return text;
        }

        // A ordem dos projetos na lista é a do nome da pasta de teste, que muda a cada execução: a fixture os guarda pela ordem dos ids normalizados.
        listed["projects"] = new JsonArray([.. listed["projects"]!.AsArray()
            .OrderBy(project => Array.FindIndex(names, name => name.Item1 == project!["projectId"]!.GetValue<string>())).Select(project => project!.DeepClone())]);

        ModernizationDestinationTests.Golden("modernization-pairs.json", listed, Normalize);
        ModernizationDestinationTests.Golden("modernization-pair-create.json", created, Normalize);
        ModernizationDestinationTests.Golden("modernization-pair-remove.json", removed, Normalize);
    }

    [Fact]
    public void Pelo_protocolo_a_recusa_sai_com_codigo_e_mensagem()
    {
        _workspace.Forget(_modernId);

        var unauthorized = Call(ProtocolMethods.ModernizationPairCreate, new JsonObject { ["legacyProjectId"] = _legacyId, ["modernProjectId"] = _modernId });
        var same = Call(ProtocolMethods.ModernizationPairCreate, new JsonObject { ["legacyProjectId"] = _legacyId, ["modernProjectId"] = _legacyId });
        var missing = Call(ProtocolMethods.ModernizationPairState, new JsonObject { ["pairId"] = "pair-ffffffffffff" });
        var incomplete = Call(ProtocolMethods.ModernizationPairCreate, new JsonObject { ["legacyProjectId"] = _legacyId });

        Assert.Equal(ModernizationPairService.ProjectNotAuthorized, Code(unauthorized));
        Assert.Contains("projeto moderno", unauthorized["error"]!["message"]!.GetValue<string>());
        Assert.Equal(ModernizationPairService.Invalid, Code(same));
        Assert.Equal(ModernizationPairService.NotFound, Code(missing));
        Assert.NotNull(Code(incomplete));
        Assert.Empty(_store.List());
    }

    [Fact]
    public void Linha_editada_a_mao_fora_do_formato_nao_vira_par()
    {
        File.WriteAllText(Path.Combine(DataDir, "modernization-pairs.json"), new JsonArray(
            new JsonObject { ["id"] = "pair-aaaaaaaaaaaa", ["legacyProjectId"] = _legacyId, ["modernProjectId"] = _modernId, ["createdAt"] = "2026-12-23T10:00:00+00:00" },
            new JsonObject { ["id"] = "../../fora", ["legacyProjectId"] = _legacyId, ["modernProjectId"] = _otherId, ["createdAt"] = "2026-12-23T10:00:00+00:00" },
            new JsonObject { ["id"] = "pair-bbbbbbbbbbbb", ["legacyProjectId"] = "..", ["modernProjectId"] = _otherId, ["createdAt"] = "2026-12-23T10:00:00+00:00" },
            new JsonObject { ["id"] = "pair-cccccccccccc", ["legacyProjectId"] = _otherId, ["modernProjectId"] = _otherId, ["createdAt"] = "2026-12-23T10:00:00+00:00" }).ToJsonString());

        Assert.Equal("pair-aaaaaaaaaaaa", Assert.Single(_store.List()).Id);
        Assert.False(_store.Remove("pair-cccccccccccc"));
        Assert.True(_store.Remove("pair-aaaaaaaaaaaa"));
        Assert.Empty(_store.List());
    }

    [Fact]
    public void Arquivo_dos_pares_ilegivel_e_lido_como_sem_par_e_nao_derruba_a_lista()
    {
        File.WriteAllText(Path.Combine(DataDir, "modernization-pairs.json"), "isto não é JSON");

        Assert.Empty(_service.List());
    }
}
