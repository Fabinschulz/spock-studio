using System.Text.Json.Nodes;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Tests;

// As fixtures do contrato saem do fluxo de verdade do runtime de IA: o que o cliente lê aqui é o que o Python escreve.
public class ParityStateClientTests
{
    private const string Root = "C:/dados/conhecimento";
    private const string Prefix = "ai.parity.state.ack.v1--";
    private static readonly DateTimeOffset At = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);
    private static readonly ModernizationPair Pair = new("pair-dddddddddddd", "p-aaaaaaaaaaaa", "p-bbbbbbbbbbbb", At);

    // O que o motor aceita: respostas a um pedido sem cenário observado, sem dependência e sem regra, que é o único que ele faz.
    private static readonly string[] Completed = ["sem-declaracao", "com-declaracoes", "cortado-pelo-limite", "parcial", "sem-casamento", "desatualizado"];

    internal static JsonObject Ack(string name, string kind = "valid") =>
        (JsonObject)ContractFiles.ReadFixture(Path.Combine("intelligence", kind), $"{Prefix}{name}.json")!;

    private static string[] Fixtures(string kind) =>
        [.. Directory.GetFiles(ContractFiles.Path_("fixtures", "intelligence", kind), Prefix + "*.json")
            .Select(file => Path.GetFileNameWithoutExtension(file)[Prefix.Length..]).Order(StringComparer.Ordinal)];

    // As declarações que o pedido da fixture levou: os ids voltam na resposta, e o leitor confere um a um.
    private static List<ParityDeclaration> Sent(JsonObject ack) =>
        [.. (ack["declarations"] as JsonArray ?? []).Select((item, index) => new ParityDeclaration(
            item!["id"]!.GetValue<string>(), Pair.Id, index + 1, ParityVerdicts.Refuse, "capability:legado", "capability:moderno", null, ApprovalOrigins.Person, At, null))];

    private static async Task<(ParityStateReport Report, ParitySpaceClientTests.FakeRuntime Runtime)> Run(string fixture, Action<JsonObject>? change = null, string kind = "valid")
    {
        var source = Ack(fixture, kind);
        var runtime = new ParitySpaceClientTests.FakeRuntime
        {
            Reply = request =>
            {
                var ack = Ack(fixture, kind);
                ack["parityId"] = request.Text("parityId");
                change?.Invoke(ack);
                return ack;
            }
        };
        var limit = source["cut"]?["limit"]?.GetValue<int>() ?? ParityMatchWire.DefaultLimit;
        return (await new ParityStateClient(runtime, Root).ReadAsync(Pair, Sent(source), CancellationToken.None, limit), runtime);
    }

    [Fact]
    public void O_pedido_cumpre_o_schema_e_leva_das_declaracoes_so_o_id_o_veredicto_e_as_duas_capacidades()
    {
        var declared = new ParityDeclaration("pdc-000000000001", Pair.Id, 1, ParityVerdicts.Replaced, "capability:legado", null, "Motivo que a pessoa escreveu.", ApprovalOrigins.Person, At, null);
        var confirmed = declared with { Id = "pdc-000000000002", Verdict = ParityVerdicts.Confirm, LegacyCapabilityId = "capability:outra", ModernCapabilityId = "capability:moderno", Reason = null };

        var request = ParityStateWire.Request("pty-cccccccccccc", Pair, Root, 50, [declared, confirmed]);

        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.parity.state.start.v1.schema.json"), request));
        Assert.Equal(["action", "declarations", "knowledgeRoot", "limit", "pairId", "parityId", "schema", "sides"], request.Select(field => field.Key).Order(StringComparer.Ordinal));
        Assert.Equal(ParityMatchActions.Read, request.Text("action"));
        var sent = request["declarations"]!.AsArray();
        Assert.All(sent, item => Assert.Equal(["id", "legacy", "modern", "verdict"], item!.AsObject().Select(field => field.Key).Order(StringComparer.Ordinal)));
        Assert.Null(sent[0]!["modern"]);
        Assert.Equal("capability:moderno", sent[1]!["modern"]!.GetValue<string>());
        // O motivo fica no motor: é texto da pessoa e não decide nada no classificador.
        Assert.DoesNotContain("Motivo", request.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Toda_resposta_valida_ao_pedido_do_motor_e_lida_e_o_pedido_so_le()
    {
        foreach (var fixture in Completed)
        {
            var (report, runtime) = await Run(fixture);

            Assert.True(report.Answered, fixture);
            Assert.NotEmpty(report.BlindSpots);
            Assert.Equal(ParityMatchActions.Read, Assert.Single(runtime.Seen).Text("action"));
        }
    }

    [Fact]
    public async Task Par_classificado_traz_o_resumo_por_estado_por_evidencia_e_por_classe_sem_nota_global()
    {
        var (report, _) = await Run("sem-declaracao");

        var summary = report.Summary!;
        Assert.Equal(4, summary.Capabilities);
        Assert.Equal(ParityStates.All, summary.ByState.Select(item => item.State));
        Assert.Equal((2, 0, 2), Total(summary, ParityStates.Implemented));
        Assert.Equal((2, 0, 0), Total(summary, ParityStates.NeedsHumanValidation));
        Assert.Equal(4, summary.ByEvidence.Sum(item => item.Count));
        Assert.Equal(4, summary.ByConfidence.Sum(item => item.Count));
        Assert.Equal(1, summary.ModernOnly);
        var implemented = report.Items.First(item => item.State == ParityStates.Implemented);
        Assert.Equal(ParityValidations.NotValidated, implemented.Validation);
        Assert.Contains(implemented.Counterparts, pair => pair.Role == ParityCounterpartRoles.Sustains && pair.For.Count > 0);
        Assert.All(report.Items.Where(item => item.State == ParityStates.NeedsHumanValidation), item => Assert.Null(item.Validation));
        // Nenhuma propriedade do relatório é percentual, nota ou total "migrado".
        Assert.DoesNotContain(typeof(ParityStateSummary).GetProperties(), property => property.PropertyType == typeof(double) || property.PropertyType == typeof(decimal));
    }

    private static (int Total, int Validated, int NotValidated) Total(ParityStateSummary summary, string state)
    {
        var count = summary.ByState.Single(item => item.State == state);
        return (count.Total, count.Validated, count.NotValidated);
    }

    [Fact]
    public async Task Declaracoes_voltam_com_o_que_fizeram_e_a_orfa_diz_o_lado_que_sumiu()
    {
        var (report, _) = await Run("com-declaracoes");

        Assert.Equal(
            [ParityDeclarationEffects.Applied, ParityDeclarationEffects.Applied, ParityDeclarationEffects.Applied, ParityDeclarationEffects.Orphaned, ParityDeclarationEffects.Idle],
            report.Declarations.Select(item => item.Effect));
        Assert.Equal([ParityRoles.Legacy], report.Declarations[3].Missing);
        Assert.Equal(new ParityDeclarationCounts(5, 3, 1, 0, 1), report.Summary!.Declarations);
        Assert.Contains(report.Limitations, limitation => limitation.Code == "DECLARATIONS_ORPHANED");
        var replaced = report.Items.Single(item => item.State == ParityStates.Replaced);
        Assert.Equal((ParitySustainedBy.Declaration, ParityValidations.NotValidated), (replaced.SustainedBy, replaced.Validation));
        Assert.Matches("^pdc-[0-9a-f]{12}$", replaced.Declaration);
        Assert.Contains(report.BlindSpots, spot => spot.Kind == "declared_not_read");
    }

    [Fact]
    public async Task Parcial_traz_as_chamadas_do_legado_que_nenhum_par_cobre()
    {
        var (report, _) = await Run("parcial");

        var partial = report.Items.Single(item => item.State == ParityStates.Partial);
        Assert.NotEmpty(partial.Missing.Calls);
        Assert.Equal((ParityStateReasons.CallsUncovered, ParityValidations.NotValidated), (partial.Reason, partial.Validation));
    }

    [Theory]
    [InlineData("sem-casamento", ParityMatchStates.Absent)]
    [InlineData("desatualizado", ParityMatchStates.Stale)]
    public async Task Sem_casamento_valido_nada_e_classificado_e_a_limitacao_diz_o_motivo(string fixture, string state)
    {
        var (report, _) = await Run(fixture);

        Assert.Equal(state, report.Matching.State);
        Assert.Null(report.Summary);
        Assert.Empty(report.Items);
        Assert.Contains(report.Limitations, limitation => limitation.Code == "STATES_NOT_CLASSIFIED");
    }

    [Fact]
    public async Task O_limite_corta_a_lista_e_o_corte_e_dito()
    {
        var (report, _) = await Run("cortado-pelo-limite");

        Assert.Equal(new ParityStateCut(1, 3, 1), report.Cut);
        Assert.Single(report.Items);
        Assert.Equal(4, report.Summary!.Capabilities);
        Assert.Contains(report.Limitations, limitation => limitation.Code == "STATES_TRUNCATED");
    }

    [Fact]
    public async Task Falha_ao_ler_o_arquivo_do_par_vira_estado_desconhecido_com_o_codigo()
    {
        var (report, _) = await Run("falhou");

        Assert.True(report.Answered);
        Assert.Equal(ParityMatchStates.Unknown, report.Matching.State);
        Assert.Null(report.Summary);
        Assert.Equal(Ack("falhou").Text("failure"), Assert.Single(report.Limitations).Code);
        Assert.Equal("nothing_read", Assert.Single(report.BlindSpots).Kind);
    }

    [Fact]
    public async Task Pedido_recusado_pelo_runtime_e_erro_e_nao_estado()
    {
        var error = await Assert.ThrowsAsync<EngineException>(() => Run("recusada"));

        Assert.Equal("PARITY_STATE_REJECTED", error.Code);
    }

    [Fact]
    public async Task Resposta_com_cenario_observado_que_o_motor_nao_mandou_e_recusada()
    {
        // O motor ainda não lê comportamento, dependência nem regra: um "validado" na resposta a um pedido sem cenário não tem de onde ter saído.
        var error = await Assert.ThrowsAsync<EngineException>(() => Run("com-fatos"));

        Assert.Equal(EngineErrors.AiRuntimeInvalidResponse().Code, error.Code);
    }

    [Fact]
    public async Task Toda_resposta_que_o_schema_recusa_o_leitor_tambem_recusa()
    {
        var invalid = Fixtures("invalid");

        Assert.Contains("decimo-estado", invalid);
        Assert.Contains("validado-sem-cenario-verde", invalid);
        Assert.Contains("com-percentual-de-migracao", invalid);
        Assert.Contains("com-total-migrado", invalid);
        Assert.Contains("substituido-sem-declaracao", invalid);
        Assert.Contains("candidato-sustentando-sem-confirmacao", invalid);
        foreach (var fixture in invalid)
        {
            var error = await Assert.ThrowsAsync<EngineException>(() => Run(fixture, kind: "invalid"));

            Assert.True(error.Code == EngineErrors.AiRuntimeInvalidResponse().Code, fixture);
        }
    }

    public static TheoryData<string, Action<JsonObject>> OutOfContract() => new()
    {
        { "resposta de outro pedido", ack => ack["parityId"] = "pty-ffffffffffff" },
        { "resposta de outro par", ack => ack["pairId"] = "pair-ffffffffffff" },
        { "resposta do contrato do casamento", ack => ack["schema"] = "ai.parity.match.ack.v1" },
        { "resposta de quem calculou", ack => ack["action"] = ParityMatchActions.Run },
        { "lado com outro projeto", ack => ack["sides"]!["legacy"]!["projectId"] = "p-ffffffffffff" },
        { "limite diferente do pedido", ack => ack["cut"]!["limit"] = 10 },
        { "declaração que o pedido não levou", ack => ack["declarations"]!.AsArray().Add(new JsonObject { ["id"] = "pdc-ffffffffffff", ["effect"] = "applied", ["missing"] = new JsonArray() }) },
        { "declaração que sumiu da resposta", ack => ack["declarations"]!.AsArray().RemoveAt(0) },
        { "declarações fora da ordem do pedido", ack => ack["declarations"]!.AsArray().Add(Detach(ack["declarations"]!.AsArray(), 0)) },
        { "resumo que não bate com a lista", ack => ack["summary"]!["capabilities"] = 9 },
        { "estado fora do vocabulário", ack => ack["items"]![0]!["state"] = "migrated" },
        { "item validado", ack => ack["items"]![0]!["validation"] = ParityValidations.Validated },
        { "par com cenário observado", ack => ack["items"]![0]!["counterparts"]![0]!["observed"] = new JsonObject { ["passed"] = 1, ["failed"] = 0 } },
        { "campo a mais no item", ack => ack["items"]![0]!["score"] = 80 },
        { "campo a mais no resumo", ack => ack["summary"]!["migrated"] = 3 },
        { "campo a mais na resposta", ack => ack["migratedPercent"] = 75 },
        { "sem ponto cego do comportamento", ack => Drop(ack["blindSpots"]!.AsArray(), "behavior_not_observed") },
        { "sem ponto cego do que falta", ack => Drop(ack["blindSpots"]!.AsArray(), "missing_by_calls") },
        { "tabela de decisão sem versão", ack => ack["rules"] = 0 }
    };

    private static JsonNode Detach(JsonArray array, int index)
    {
        var node = array[index]!;
        array.RemoveAt(index);
        return node;
    }

    private static void Drop(JsonArray spots, string kind)
    {
        foreach (var spot in spots.Where(spot => spot!["kind"]!.GetValue<string>() == kind).ToList()) spots.Remove(spot);
    }

    [Theory]
    [MemberData(nameof(OutOfContract))]
    public async Task Resposta_fora_do_contrato_e_recusada_inteira(string what, Action<JsonObject> change)
    {
        var error = await Assert.ThrowsAsync<EngineException>(() => Run("com-declaracoes", change));

        Assert.True(error.Code == EngineErrors.AiRuntimeInvalidResponse().Code, what);
    }

    [Fact]
    public async Task Runtime_que_nao_responde_no_prazo_vira_estado_desconhecido_com_o_motivo()
    {
        var runtime = new ParitySpaceClientTests.FakeRuntime { Delay = TimeSpan.FromSeconds(30), Reply = _ => Ack("sem-declaracao") };

        var report = await new ParityStateClient(runtime, Root, TimeSpan.FromMilliseconds(50)).ReadAsync(Pair, [], CancellationToken.None);

        Assert.False(report.Answered);
        Assert.Equal(ParityStateClient.Timeout, Assert.Single(report.Limitations).Code);
        Assert.Null(report.Summary);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(ParityMatchWire.MaxLimit + 1)]
    public async Task Limite_fora_da_faixa_e_recusado_antes_do_runtime(int limit)
    {
        var runtime = new ParitySpaceClientTests.FakeRuntime();

        var error = await Assert.ThrowsAsync<EngineException>(() => new ParityStateClient(runtime, Root).ReadAsync(Pair, [], CancellationToken.None, limit));

        Assert.Equal(ParityMatchClient.LimitInvalid, error.Code);
        Assert.Empty(runtime.Seen);
    }
}
