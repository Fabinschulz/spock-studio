using System.Text.Json.Nodes;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Tests;

// As fixtures do contrato saem do fluxo de verdade do runtime de IA: o que o cliente lê aqui é o que o Python escreve.
public class ParityMatchClientTests
{
    private const string Root = "C:/dados/conhecimento";
    private static readonly ModernizationPair Pair = new("pair-dddddddddddd", "p-aaaaaaaaaaaa", "p-bbbbbbbbbbbb", new DateTimeOffset(2026, 12, 24, 10, 0, 0, TimeSpan.Zero));

    private static readonly string[] Completed = ["calculado", "lido", "cortado-pelo-limite", "sem-casamento", "desatualizado", "refeito", "lado-sem-indice"];

    internal static JsonObject Ack(string name, string kind = "valid") =>
        (JsonObject)ContractFiles.ReadFixture(Path.Combine("intelligence", kind), $"ai.parity.match.ack.v1--{name}.json")!;

    private static string[] Fixtures(string kind) =>
        [.. Directory.GetFiles(ContractFiles.Path_("fixtures", "intelligence", kind), "ai.parity.match.ack.v1--*.json")
            .Select(file => Path.GetFileNameWithoutExtension(file)["ai.parity.match.ack.v1--".Length..]).Order(StringComparer.Ordinal)];

    private static JsonObject For(JsonObject ack, JsonObject request)
    {
        ack["parityId"] = request.Text("parityId");
        return ack;
    }

    private static async Task<(ParityMatchReport Report, ParitySpaceClientTests.FakeRuntime Runtime)> Run(string fixture, Action<JsonObject>? change = null, string kind = "valid")
    {
        var source = Ack(fixture, kind);
        var runtime = new ParitySpaceClientTests.FakeRuntime
        {
            Reply = request =>
            {
                var ack = For(Ack(fixture, kind), request);
                change?.Invoke(ack);
                return ack;
            }
        };
        var client = new ParityMatchClient(runtime, Root);
        var limit = source["cut"]?["limit"]?.GetValue<int>() ?? ParityMatchWire.DefaultLimit;
        var report = source["action"]?.GetValue<string>() == ParityMatchActions.Run
            ? await client.RunAsync(Pair, CancellationToken.None, limit)
            : await client.ReadAsync(Pair, CancellationToken.None, limit);
        return (report, runtime);
    }

    [Theory]
    [InlineData(ParityMatchActions.Read, 1)]
    [InlineData(ParityMatchActions.Run, 500)]
    public void O_pedido_cumpre_o_schema_e_leva_so_os_dois_ids_a_raiz_dos_indices_e_o_limite(string action, int limit)
    {
        var request = ParityMatchWire.Request("pty-cccccccccccc", Pair, action, Root, limit);

        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.parity.match.start.v1.schema.json"), request));
        Assert.Equal(["action", "knowledgeRoot", "limit", "pairId", "parityId", "schema", "sides"], request.Select(field => field.Key).Order(StringComparer.Ordinal));
        Assert.Equal(["projectId"], request["sides"]!["legacy"]!.AsObject().Select(field => field.Key));
        Assert.Equal(Pair.ModernProjectId, request["sides"]!["modern"]!["projectId"]!.GetValue<string>());
    }

    [Fact]
    public void O_pedido_escrito_pelo_cliente_e_o_da_fixture_do_contrato()
    {
        var fixture = ContractFiles.ReadFixture(Path.Combine("intelligence", "valid"), "ai.parity.match.start.v1--read-com-limite.json")!.AsObject();

        var request = ParityMatchWire.Request(fixture.Text("parityId"), Pair, ParityMatchActions.Read, fixture.Text("knowledgeRoot"), fixture["limit"]!.GetValue<int>());

        Assert.True(JsonNode.DeepEquals(fixture, request), request.ToJsonString());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(501)]
    public async Task Limite_fora_da_faixa_e_recusado_antes_de_chamar_o_runtime(int limit)
    {
        var runtime = new ParitySpaceClientTests.FakeRuntime();

        var error = await Assert.ThrowsAsync<EngineException>(() => new ParityMatchClient(runtime, Root).ReadAsync(Pair, CancellationToken.None, limit));

        Assert.Equal(ParityMatchClient.LimitInvalid, error.Code);
        Assert.Empty(runtime.Seen);
    }

    [Fact]
    public async Task Toda_resposta_concluida_do_contrato_e_lida_e_traz_os_pontos_cegos_fixos()
    {
        Assert.Equal([.. Completed.Append("falhou").Append("recusada").Order(StringComparer.Ordinal)], Fixtures("valid"));
        foreach (var fixture in Completed)
        {
            var (report, runtime) = await Run(fixture);

            Assert.True(report.Answered, fixture);
            Assert.Equal(Ack(fixture).Text("action"), report.Action);
            Assert.Equal(report.Action, Assert.Single(runtime.Seen).Text("action"));
            Assert.All(ParityMatchWire.FixedBlindSpots, kind => Assert.Contains(report.BlindSpots, spot => spot.Kind == kind));
            Assert.DoesNotContain(report.BlindSpots, spot => spot.Kind == "no_matching");
            Assert.Equal(Pair.LegacyProjectId, report.Legacy.ProjectId);
            Assert.Equal(report.Matching.Valid, report.Counts is not null);
            Assert.Equal(report.Matching.Valid, report.LegacyCapabilities is not null && report.ModernCapabilities is not null);
            if (!report.Matching.Valid)
            {
                Assert.Empty(report.Correspondences);
                Assert.NotEmpty(report.Limitations);
            }
        }
    }

    [Fact]
    public async Task Casamento_calculado_traz_cada_correspondencia_com_as_evidencias_a_favor_as_contrarias_e_a_menor_classe()
    {
        var (report, _) = await Run("calculado");

        Assert.Equal((ParityMatchStates.Ready, ParityMatchChanges.Computed, ParitySpaceChanges.Created), (report.Matching.State, report.Matching.Change, report.Space.Change));
        Assert.Equal(
            [(ParityCorrespondenceKinds.Matched, "/entrar", "/entrar"), (ParityCorrespondenceKinds.Matched, "/pedidos", "/encomendas"),
                (ParityCorrespondenceKinds.Conflicting, "/relatorios", "/relatorios"), (ParityCorrespondenceKinds.Candidate, "/clientes", "/clientes/novo")],
            report.Correspondences.Select(item => (item.Kind, item.Legacy.Path!, item.Modern.Path!)));
        Assert.Equal(new ParityMatchCounts(4, 2, 1, 0, 1, 2, 2, 0, 1, 0), report.Counts);

        var byCalls = report.Correspondences[1];
        Assert.Equal([ParityEvidenceKinds.Calls], byCalls.Basis);
        Assert.Equal(("calls_same", 3, 1), (byCalls.For[0].Finding, byCalls.For[0].Count, byCalls.For[0].VerbUnknown));
        Assert.Equal(("route_differs", "/pedidos", "/encomendas"), (byCalls.Against[0].Finding, byCalls.Against[0].Legacy, byCalls.Against[0].Modern));
        Assert.Equal("inferred", byCalls.Confidence);
        Assert.Contains(byCalls.For[0].Calls, call => call is { Method: "DELETE", Path: "/api/pedidos/{}" });

        var conflict = report.Correspondences[2];
        Assert.Equal("calls_disjoint", Assert.Single(conflict.Against).Finding);

        var candidate = report.Correspondences[3];
        Assert.Equal(("ambiguous", "cliente"), (candidate.Confidence, Assert.Single(candidate.For[0].Tokens)));
        Assert.Equal(["calls_modern_empty"], candidate.NotCompared);
        Assert.Equal(["/clientes", "/relatorios"], report.UnmatchedLegacy.Select(item => item.Capability.Path));
        Assert.Equal((1, 0), (report.UnmatchedLegacy[0].Candidates, report.UnmatchedLegacy[0].Conflicting));
        Assert.Equal(["/ajuda", "/clientes/novo", "/relatorios"], report.UnmatchedModern.Select(item => item.Capability.Path));
        Assert.Equal((4, 2, 2, 6, 3, 1), (report.LegacyCapabilities!.Capabilities, report.LegacyCapabilities.Paired, report.LegacyCapabilities.Unmatched,
            report.LegacyCapabilities.CallsCut, report.LegacyCapabilities.CallsUnresolved, report.LegacyCapabilities.CallsWithoutVerb));
        Assert.Empty(report.Limitations);
    }

    [Fact]
    public async Task O_limite_corta_a_resposta_e_o_relatorio_diz_quanto_ficou_de_fora()
    {
        var (report, runtime) = await Run("cortado-pelo-limite");

        Assert.Equal(1, runtime.Seen[0]["limit"]!.GetValue<int>());
        Assert.Single(report.Correspondences);
        Assert.Equal(new ParityMatchCut(1, 3, 1, 2, 5000, 0), report.Cut);
        Assert.Equal(4, report.Counts!.Correspondences);
        Assert.Equal("MATCH_TRUNCATED", Assert.Single(report.Limitations).Code);
    }

    [Fact]
    public async Task Sem_casamento_e_com_casamento_desatualizado_nada_e_listado_e_o_motivo_vai_dito()
    {
        var (absent, _) = await Run("sem-casamento");
        var (stale, _) = await Run("desatualizado");
        var (missing, _) = await Run("lado-sem-indice");

        Assert.Equal((ParityMatchStates.Absent, (string?)null), (absent.Matching.State, absent.Matching.ComputedAt));
        Assert.Contains(absent.Limitations, limit => limit.Code == "MATCH_ABSENT");
        Assert.Equal(ParityMatchStates.Stale, stale.Matching.State);
        Assert.NotNull(stale.Matching.ComputedAt);
        Assert.Equal([ParityRoles.Legacy], stale.Space.StaleSides);
        Assert.Contains(stale.Limitations, limit => limit.Code == "MATCH_STALE");
        Assert.Equal(ParityIndexStates.Missing, missing.Modern.Index);
        Assert.Contains(missing.Limitations, limit => limit.Code == "MATCH_NOT_RUN");
        Assert.All(new[] { absent, stale, missing }, report => Assert.Null(report.Counts));
    }

    [Fact]
    public async Task Refazer_depois_da_revisao_mudar_volta_pronto_e_diz_que_recalculou()
    {
        var (report, _) = await Run("refeito");

        Assert.Equal((ParitySpaceChanges.Rebuilt, ParityMatchChanges.Recomputed, true), (report.Space.Change, report.Matching.Change, report.Matching.Valid));
        Assert.Equal(2, report.Space.RecordedLegacy);
    }

    [Fact]
    public async Task Arquivo_do_par_ilegivel_volta_como_limitacao_e_nao_como_par_sem_correspondencia()
    {
        var (report, _) = await Run("falhou");

        Assert.True(report.Answered);
        Assert.Equal((ParityMatchStates.Unknown, ParitySpaceStates.Unknown), (report.Matching.State, report.Space.State));
        Assert.False(report.Matching.Valid);
        Assert.Null(report.Counts);
        Assert.Equal("PARITY_STORE_UNAVAILABLE", Assert.Single(report.Limitations).Code);
        Assert.Equal("nothing_read", Assert.Single(report.BlindSpots).Kind);
    }

    [Fact]
    public async Task Runtime_fora_do_ar_volta_como_limitacao_e_nao_como_excecao_nem_lista_vazia()
    {
        var runtime = new ParitySpaceClientTests.FakeRuntime { Reply = _ => throw EngineErrors.AiRuntimeUnavailable("o processo não subiu") };

        var report = await new ParityMatchClient(runtime, Root).RunAsync(Pair, CancellationToken.None);

        Assert.False(report.Answered);
        Assert.Equal(ParityMatchStates.Unknown, report.Matching.State);
        Assert.Equal(ParitySpaceClient.RuntimeUnavailable, Assert.Single(report.Limitations).Code);
        Assert.NotEmpty(report.BlindSpots);
    }

    [Fact]
    public async Task Runtime_que_nao_responde_no_prazo_volta_como_limitacao()
    {
        var runtime = new ParitySpaceClientTests.FakeRuntime { Reply = request => For(Ack("lido"), request), Delay = TimeSpan.FromSeconds(30) };

        var report = await new ParityMatchClient(runtime, Root, TimeSpan.FromMilliseconds(50)).ReadAsync(Pair, CancellationToken.None);

        Assert.False(report.Answered);
        Assert.Equal(ParityMatchClient.Timeout, Assert.Single(report.Limitations).Code);
    }

    [Fact]
    public async Task Cancelamento_de_quem_pediu_nao_vira_limitacao()
    {
        var runtime = new ParitySpaceClientTests.FakeRuntime { Reply = request => For(Ack("lido"), request), Delay = TimeSpan.FromSeconds(30) };
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ParityMatchClient(runtime, Root).ReadAsync(Pair, cancel.Token));
    }

    [Fact]
    public async Task Pedido_recusado_pelo_runtime_e_erro_e_nao_estado()
    {
        var error = await Assert.ThrowsAsync<EngineException>(() => Run("recusada"));

        Assert.Equal("PARITY_MATCH_REJECTED", error.Code);
    }

    [Fact]
    public async Task Toda_resposta_que_o_schema_recusa_o_leitor_tambem_recusa()
    {
        var invalid = Fixtures("invalid");

        Assert.Contains("com-probabilidade", invalid);
        Assert.Contains("com-pontuacao", invalid);
        Assert.Contains("com-percentual-de-migracao", invalid);
        Assert.Contains("equivalente", invalid);
        Assert.Contains("casada-so-por-nome", invalid);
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
        { "resposta de outra ação", ack => ack["action"] = ParityMatchActions.Read },
        { "resposta do contrato do espaço", ack => ack["schema"] = "ai.parity.ack.v1" },
        { "lado com outro projeto", ack => ack["sides"]!["legacy"]!["projectId"] = "p-ffffffffffff" },
        { "limite diferente do pedido", ack => ack["cut"]!["limit"] = 10 },
        { "estado do casamento fora do vocabulário", ack => ack["matching"]!["state"] = "migrated" },
        { "casamento pronto com espaço desatualizado", ack => ack["space"]!["state"] = "stale" },
        { "casamento pronto sem data de cálculo", ack => ack["matching"]!["computedAt"] = null },
        { "nota na correspondência", ack => ack["correspondences"]![0]!["score"] = 0.87 },
        { "probabilidade na evidência", ack => ack["correspondences"]![0]!["evidence"]!["for"]![0]!["probability"] = 0.9 },
        { "percentual nas contagens", ack => ack["counts"]!["migratedPercent"] = 50 },
        { "contagens que não são objeto", ack => ack["counts"] = 4 },
        { "percentual no lado", ack => ack["capabilities"]!["modern"]!["coverage"] = 80 },
        { "contagem fracionada", ack => ack["correspondences"]![0]!["evidence"]!["for"]![0]!["count"] = 1.5 },
        { "contagem negativa", ack => ack["counts"]!["routeOnly"] = -1 },
        { "tipo equivalente", ack => ack["correspondences"]![0]!["kind"] = "equivalent" },
        { "casada sustentada por nome", ack => ack["correspondences"]![0]!["basis"] = new JsonArray("route", "name") },
        { "casada sustentada pela forma", ack => ack["correspondences"]![1]!["basis"] = new JsonArray("shape") },
        { "base sem evidência a favor que a sustente", ack => ack["correspondences"]![1]!["basis"] = new JsonArray("route") },
        { "candidato com classe firme", ack => ack["correspondences"]![3]!["confidence"] = "extracted" },
        { "conflito sem evidência contrária", ack => ack["correspondences"]![2]!["evidence"]!["against"] = new JsonArray() },
        { "classe fora do vocabulário", ack => ack["correspondences"]![0]!["confidence"] = "certain" },
        { "achado fora do vocabulário", ack => ack["correspondences"]![0]!["evidence"]!["for"]![0]!["finding"] = "same_behavior" },
        { "motivo de não comparado fora do vocabulário", ack => ack["correspondences"]![3]!["notCompared"] = new JsonArray("src/app/page.tsx") },
        { "id de correspondência fora do formato", ack => ack["correspondences"]![0]!["id"] = "cor-1" },
        { "capacidade sem id", ack => ack["unmatched"]!["legacy"]![0]!["capability"]!["id"] = "" },
        { "sem um ponto cego fixo", ack => ack["blindSpots"]!.AsArray().RemoveAt(1) },
        { "situação fora do vocabulário", ack => ack["status"] = "done" }
    };

    [Theory]
    [MemberData(nameof(OutOfContract))]
    public async Task Resposta_fora_do_contrato_e_recusada(string name, Action<JsonObject> change)
    {
        var error = await Assert.ThrowsAsync<EngineException>(() => Run("calculado", change));

        Assert.True(error.Code == EngineErrors.AiRuntimeInvalidResponse().Code, name);
    }

    [Fact]
    public void Nenhum_campo_do_relatorio_e_fracionario_nem_carrega_nota_percentual_ou_estado_de_paridade()
    {
        Type[] records =
        [
            typeof(ParityMatchReport), typeof(ParityMatching), typeof(ParityCorrespondence), typeof(ParityEvidence), typeof(ParityCapabilityRef), typeof(ParityCall),
            typeof(ParityUnmatched), typeof(ParitySideCapabilities), typeof(ParityMatchCounts), typeof(ParityMatchCut)
        ];
        string[] forbidden = ["score", "probab", "percent", "ratio", "similar", "likel", "weight", "rank", "equivalen", "migrat", "status"];

        foreach (var property in records.SelectMany(record => record.GetProperties()))
        {
            Assert.False(property.PropertyType == typeof(double) || property.PropertyType == typeof(float) || property.PropertyType == typeof(decimal), property.Name);
            // Por palavra do nome: "CallsCore" não é nota, e a busca por trecho acharia "score" ali.
            var words = System.Text.RegularExpressions.Regex.Matches(property.Name, "[A-Z][a-z0-9]*").Select(word => word.Value.ToLowerInvariant()).ToList();
            Assert.DoesNotContain(words, word => forbidden.Any(word.StartsWith));
        }
        Assert.DoesNotContain("equivalent", ParityCorrespondenceKinds.All);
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
