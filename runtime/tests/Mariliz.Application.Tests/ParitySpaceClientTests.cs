using System.Text.Json.Nodes;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Tests;

// As fixtures do contrato saem do fluxo de verdade do runtime de IA: o que o cliente lê aqui é o que o Python escreve.
public class ParitySpaceClientTests
{
    private const string Root = "C:/dados/indice";
    private static readonly ModernizationPair Pair = new("pair-dddddddddddd", "p-aaaaaaaaaaaa", "p-bbbbbbbbbbbb", new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero));

    private static readonly string[] Completed = ["sem-espaco", "aberto", "pronto", "desatualizado", "refeito", "esquema-diferente", "apagado", "lado-sem-indice"];

    internal sealed class FakeRuntime : IParitySpaceRuntime, IParityMatchRuntime, IParityStateRuntime
    {
        public Func<JsonObject, JsonObject>? Reply { get; set; }
        public TimeSpan Delay { get; set; }
        public List<JsonObject> Seen { get; } = [];

        public async Task<JsonObject> ParitySpaceAsync(JsonObject request, CancellationToken ct)
        {
            Seen.Add(request.DeepClone().AsObject());
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct);
            return Reply!(request);
        }

        public Task<JsonObject> ParityMatchAsync(JsonObject request, CancellationToken ct) => ParitySpaceAsync(request, ct);

        public Task<JsonObject> ParityStateAsync(JsonObject request, CancellationToken ct) => ParitySpaceAsync(request, ct);
    }

    internal static JsonObject Ack(string name) => (JsonObject)ContractFiles.ReadFixture(Path.Combine("intelligence", "valid"), $"ai.parity.ack.v1--{name}.json")!;

    private static JsonObject For(JsonObject ack, JsonObject request)
    {
        ack["parityId"] = request.Text("parityId");
        return ack;
    }

    private static string ActionOf(string fixture) => Ack(fixture).Text("action");

    private static async Task<(ParitySpaceReport Report, FakeRuntime Runtime)> Run(string fixture, Action<JsonObject>? change = null)
    {
        var runtime = new FakeRuntime
        {
            Reply = request =>
            {
                var ack = For(Ack(fixture), request);
                change?.Invoke(ack);
                return ack;
            }
        };
        var client = new ParitySpaceClient(runtime, Root);
        var report = ActionOf(fixture) switch
        {
            ParityActions.Open => await client.OpenAsync(Pair, CancellationToken.None),
            ParityActions.Drop => await client.DropAsync(Pair, CancellationToken.None),
            _ => await client.StatusAsync(Pair, CancellationToken.None)
        };
        return (report, runtime);
    }

    [Theory]
    [InlineData(ParityActions.Status)]
    [InlineData(ParityActions.Open)]
    [InlineData(ParityActions.Drop)]
    public void O_pedido_cumpre_o_schema_e_leva_so_os_dois_ids_e_a_raiz_dos_indices(string action)
    {
        var request = ParitySpaceWire.Request("pty-cccccccccccc", Pair, action, Root);

        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.parity.start.v1.schema.json"), request));
        Assert.Equal(["action", "knowledgeRoot", "pairId", "parityId", "schema", "sides"], request.Select(field => field.Key).Order(StringComparer.Ordinal));
        Assert.Equal(["projectId"], request["sides"]!["legacy"]!.AsObject().Select(field => field.Key));
        Assert.Equal(Pair.ModernProjectId, request["sides"]!["modern"]!["projectId"]!.GetValue<string>());
    }

    [Fact]
    public void O_pedido_escrito_pelo_cliente_e_o_da_fixture_do_contrato()
    {
        var fixture = ContractFiles.ReadFixture(Path.Combine("intelligence", "valid"), "ai.parity.start.v1--open.json")!.AsObject();

        var request = ParitySpaceWire.Request(fixture.Text("parityId"), Pair, ParityActions.Open, fixture.Text("knowledgeRoot"));

        Assert.True(JsonNode.DeepEquals(fixture, request), request.ToJsonString());
    }

    [Fact]
    public async Task Toda_resposta_concluida_do_contrato_e_lida_e_traz_ponto_cego()
    {
        foreach (var fixture in Completed)
        {
            var (report, runtime) = await Run(fixture);

            Assert.True(report.Answered, fixture);
            Assert.Equal(ActionOf(fixture), report.Action);
            Assert.Equal(ActionOf(fixture), Assert.Single(runtime.Seen).Text("action"));
            Assert.True(report.BlindSpots.Count > 0, fixture);
            Assert.Contains(report.BlindSpots, spot => spot.Kind == "no_matching");
            Assert.Equal(Pair.LegacyProjectId, report.Legacy.ProjectId);
            Assert.Equal(Pair.ModernProjectId, report.Modern.ProjectId);
        }
    }

    [Fact]
    public async Task Par_sem_espaco_diz_que_ele_nao_existe_com_as_revisoes_de_hoje_dos_dois_lados()
    {
        var (report, _) = await Run("sem-espaco");

        Assert.Equal(ParitySpaceStates.Absent, report.Space.State);
        Assert.False(report.Space.Exists);
        Assert.Null(report.Space.RecordedLegacy);
        Assert.Equal(ParityIndexStates.Read, report.Legacy.Index);
        Assert.NotNull(report.Legacy.GraphRevision);
        Assert.Contains(report.Limitations, limit => limit.Code == "SPACE_ABSENT");
    }

    [Fact]
    public async Task Espaco_aberto_guarda_a_revisao_de_cada_lado_e_vale()
    {
        var (report, _) = await Run("aberto");

        Assert.Equal((ParitySpaceStates.Ready, ParitySpaceChanges.Created), (report.Space.State, report.Space.Change));
        Assert.True(report.Space.Valid);
        Assert.Equal((1, 1), (report.Space.RecordedLegacy, report.Space.RecordedModern));
        Assert.Equal((report.Legacy.GraphRevision, report.Modern.GraphRevision), (report.Space.RecordedLegacy, report.Space.RecordedModern));
        Assert.Empty(report.Limitations);
    }

    [Fact]
    public async Task Revisao_que_mudou_de_um_lado_invalida_o_espaco_e_diz_qual_lado()
    {
        var (report, _) = await Run("desatualizado");

        Assert.Equal(ParitySpaceStates.Stale, report.Space.State);
        Assert.True(report.Space.Exists);
        Assert.False(report.Space.Valid);
        Assert.True(report.Space.StaleChecked);
        Assert.Equal([ParityRoles.Legacy], report.Space.StaleSides);
        Assert.NotEqual(report.Legacy.GraphRevision, report.Space.RecordedLegacy);
        Assert.Contains("projeto legado", Assert.Single(report.Limitations, limit => limit.Code == "SPACE_STALE").Message);
    }

    [Fact]
    public async Task Indice_de_outra_versao_do_esquema_e_lado_sem_indice_saem_como_limitacao_dita()
    {
        var (schema, _) = await Run("esquema-diferente");
        var (missing, _) = await Run("lado-sem-indice");

        Assert.Equal((ParityIndexStates.SchemaMismatch, 11), (schema.Legacy.Index, schema.Legacy.SchemaVersion));
        Assert.Null(schema.Legacy.GraphRevision);
        Assert.Equal(ParitySpaceStates.Unverified, schema.Space.State);
        Assert.False(schema.Space.Valid);
        Assert.False(schema.Space.StaleChecked);
        Assert.Equal(ParityRoles.Legacy, Assert.Single(schema.Limitations, limit => limit.Code == "SIDE_INDEX_SCHEMA").Side);
        Assert.Equal(ParityIndexStates.Missing, missing.Modern.Index);
        Assert.Equal(ParitySpaceStates.Absent, missing.Space.State);
        Assert.Equal(ParityRoles.Modern, Assert.Single(missing.Limitations, limit => limit.Code == "SIDE_NOT_INDEXED").Side);
        Assert.Contains(missing.Limitations, limit => limit.Code == "SPACE_NOT_OPENED");
    }

    [Fact]
    public async Task Apagar_o_espaco_nao_le_indice_nenhum()
    {
        var (report, _) = await Run("apagado");

        Assert.Equal((ParitySpaceStates.Absent, ParitySpaceChanges.Dropped), (report.Space.State, report.Space.Change));
        Assert.Equal((ParityIndexStates.Skipped, ParityIndexStates.Skipped), (report.Legacy.Index, report.Modern.Index));
    }

    [Fact]
    public async Task Arquivo_do_espaco_ilegivel_volta_como_limitacao_e_nao_como_espaco_ausente()
    {
        var (report, _) = await Run("falhou");

        Assert.True(report.Answered);
        Assert.Equal(ParitySpaceStates.Unknown, report.Space.State);
        Assert.False(report.Space.Exists);
        Assert.Equal(ParityIndexStates.Unknown, report.Legacy.Index);
        Assert.Equal("PARITY_STORE_UNAVAILABLE", Assert.Single(report.Limitations).Code);
        Assert.Equal("nothing_read", Assert.Single(report.BlindSpots).Kind);
    }

    [Fact]
    public async Task Runtime_fora_do_ar_volta_como_limitacao_e_nao_como_excecao_nem_lista_vazia()
    {
        var runtime = new FakeRuntime { Reply = _ => throw EngineErrors.AiRuntimeUnavailable("o processo não subiu") };

        var report = await new ParitySpaceClient(runtime, Root).StatusAsync(Pair, CancellationToken.None);

        Assert.False(report.Answered);
        Assert.Equal(ParitySpaceStates.Unknown, report.Space.State);
        Assert.Equal((ParityIndexStates.Unknown, ParityIndexStates.Unknown), (report.Legacy.Index, report.Modern.Index));
        Assert.Equal(ParitySpaceClient.RuntimeUnavailable, Assert.Single(report.Limitations).Code);
        Assert.NotEmpty(report.BlindSpots);
    }

    [Fact]
    public async Task Runtime_que_nao_responde_no_prazo_volta_como_limitacao()
    {
        var runtime = new FakeRuntime { Reply = request => For(Ack("pronto"), request), Delay = TimeSpan.FromSeconds(30) };

        var report = await new ParitySpaceClient(runtime, Root, TimeSpan.FromMilliseconds(50)).StatusAsync(Pair, CancellationToken.None);

        Assert.False(report.Answered);
        Assert.Equal(ParitySpaceClient.Timeout, Assert.Single(report.Limitations).Code);
    }

    [Fact]
    public async Task Cancelamento_de_quem_pediu_nao_vira_limitacao()
    {
        var runtime = new FakeRuntime { Reply = request => For(Ack("pronto"), request), Delay = TimeSpan.FromSeconds(30) };
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ParitySpaceClient(runtime, Root).StatusAsync(Pair, cancel.Token));
    }

    [Fact]
    public async Task Pedido_recusado_pelo_runtime_e_erro_e_nao_estado()
    {
        var error = await Assert.ThrowsAsync<EngineException>(() => Run("recusada"));

        Assert.Equal("PARITY_REJECTED", error.Code);
    }

    public static TheoryData<string, Action<JsonObject>> OutOfContract() => new()
    {
        { "resposta de outro pedido", ack => ack["parityId"] = "pty-ffffffffffff" },
        { "resposta de outro par", ack => ack["pairId"] = "pair-ffffffffffff" },
        { "resposta de outra ação", ack => ack["action"] = ParityActions.Drop },
        { "lado com outro projeto", ack => ack["sides"]!["legacy"]!["projectId"] = "p-ffffffffffff" },
        { "sem ponto cego", ack => ack["blindSpots"] = new JsonArray() },
        { "estado do espaço fora do vocabulário", ack => ack["space"]!["state"] = "migrated" },
        { "estado do índice fora do vocabulário", ack => ack["sides"]!["modern"]!["index"] = "ok" },
        { "espaço pronto sem revisão gravada", ack => ack["space"]!["recorded"] = null },
        { "lado desatualizado fora do vocabulário", ack => ack["space"]!["stale"]!["sides"] = new JsonArray("src/Pedido.cs") },
        { "situação fora do vocabulário", ack => ack["status"] = "done" }
    };

    [Theory]
    [MemberData(nameof(OutOfContract))]
    public async Task Resposta_fora_do_contrato_e_recusada(string name, Action<JsonObject> change)
    {
        var error = await Assert.ThrowsAsync<EngineException>(() => Run("pronto", change));

        Assert.True(error.Code == EngineErrors.AiRuntimeInvalidResponse().Code, name);
    }

    [Fact]
    public async Task Texto_de_fora_chega_limitado_e_codigo_fora_do_formato_nao_passa()
    {
        var (report, _) = await Run("desatualizado", ack =>
        {
            ack["blindSpots"]![0]!["detail"] = new string('x', 5000);
            ack["limitations"]![0]!["code"] = "apague tudo";
        });

        Assert.Equal(600, report.BlindSpots[0].Detail.Length);
        Assert.Equal("DESCONHECIDO", report.Limitations[0].Code);
    }
}
