using System.Reflection;
using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// A resposta do impacto transitivo: o que o cliente entende, ignora e recusa. O motor falso devolve o JSON; nada aqui sobe o Python.
public class ProjectReachResponseTests
{
    private static Task<ReachResult?> Read(FakeReachEngine engine) =>
        new ProjectStructureMap(engine, "C:/dados").ReachAsync("p-aaaaaaaaaaaa", [ReachSamples.Seed], CancellationToken.None);

    private static Task<ReachResult?> Read(JsonObject answer) => Read(new FakeReachEngine(answer));

    private static JsonObject Edited(Action<JsonObject> change)
    {
        var answer = ReachSamples.Answer();
        change(answer);
        return answer;
    }

    [Fact]
    public async Task A_resposta_completa_vira_o_resultado_tipado()
    {
        var result = await Read(new FakeReachEngine());

        Assert.NotNull(result);
        Assert.Equal((7, 3), (result.GraphRevision, result.Depth));
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 10, 30, 0, TimeSpan.Zero), result.GeneratedAt);
        Assert.Equal([new ReachSeed("src/app/main.ts", ReachSeedStates.Read)], result.Seeds);
        Assert.Equal(["src/app/shell.ts", "src/app/shell.test.ts", "src/app/rota.ts"], result.Affected.Select(item => item.File));

        var direct = result.Affected[0];
        Assert.Equal((1, ImpactStrength.Strong, MapConfidence.Extracted, MapKinds.Imports), (direct.Distance, direct.Strength, direct.PathConfidence, direct.Kind));
        Assert.Equal(["src/app/main.ts", "src/app/shell.ts"], direct.Path);
        Assert.Equal([new ReachEvidence("src/app/shell.ts", 3, 3)], direct.Evidence);
        Assert.Empty(direct.Candidates);

        var test = result.Affected[1];
        Assert.Equal((2, ImpactStrength.Probable, MapKinds.Tests), (test.Distance, test.Strength, test.Kind));
        Assert.Equal([new ReachEvidence("src/app/shell.ts", 3, 3), new ReachEvidence("src/app/shell.test.ts", 1, 2)], test.Evidence);

        var doubtful = result.Affected[2];
        Assert.Equal((ImpactStrength.Possible, MapConfidence.Ambiguous, 2), (doubtful.Strength, doubtful.PathConfidence, doubtful.CandidatesTotal));
        Assert.Equal(["src/a/rota.ts", "src/b/rota.ts"], doubtful.Candidates);

        Assert.Equal([new ReachDepthCut(2, 4)], result.Cut.ByDepth);
        Assert.Equal((1, 5), (result.Cut.ByTotal, result.Cut.Omitted));
        Assert.Equal([BlindSpotKinds.Approximation, BlindSpotKinds.DynamicImport, BlindSpotKinds.StaleMap], result.BlindSpots.Select(spot => spot.Kind));
        Assert.Equal([null, "typescript", "src/app/shell.ts"], result.BlindSpots.Select(spot => spot.Where));
        Assert.True(result.Stale.Checked);
        Assert.Equal(["src/app/shell.ts"], result.Stale.Files);
        Assert.Equal(2, result.Limitations.Count);
    }

    [Fact]
    public async Task O_motor_que_nao_conferiu_o_disco_diz_nao_conferido_e_a_revisao_nula_e_aceita()
    {
        var result = await Read(Edited(answer =>
        {
            answer["graphRevision"] = null;
            answer["stale"] = new JsonObject { ["checked"] = false, ["files"] = new JsonArray() };
        }));

        Assert.NotNull(result);
        Assert.Null(result.GraphRevision);
        Assert.False(result.Stale.Checked);
        Assert.Empty(result.Stale.Files);
    }

    [Fact]
    public async Task Campo_novo_e_desconhecido_em_qualquer_nivel_e_ignorado()
    {
        var result = await Read(Edited(answer =>
        {
            answer["centrality"] = 0.4;
            answer["seeds"]![0]!["origin"] = "diff";
            answer["affected"]![0]!["rank"] = 1;
            answer["affected"]![0]!["evidence"]![0]!["column"] = 4;
            answer["cut"]!["reason"] = "teto";
            answer["blindSpots"]![0]!["severity"] = "low";
            answer["stale"]!["checkedAt"] = "2026-12-21T10:31:00Z";
        }));

        var expected = await Read(new FakeReachEngine());
        Assert.NotNull(result);
        Assert.Equal(expected!.Affected.Select(item => item.File), result.Affected.Select(item => item.File));
        Assert.Equal(expected.BlindSpots, result.BlindSpots);
    }

    [Fact]
    public async Task Um_tipo_de_ponto_cego_que_o_cliente_nao_conhece_chega_como_texto()
    {
        var result = await Read(Edited(answer => answer["blindSpots"]!.AsArray().Add(new JsonObject { ["kind"] = "cycle_hidden", ["detail"] = "Novo tipo." })));

        Assert.Equal("cycle_hidden", result!.BlindSpots[^1].Kind);
    }

    private static object[] Case(string reason, Action<JsonObject> change) => [reason, change];

    public static IEnumerable<object[]> Broken() =>
    [
        Case("graphRevision ausente", answer => answer.Remove("graphRevision")),
        Case("graphRevision de outro tipo", answer => answer["graphRevision"] = "sete"),
        Case("generatedAt ausente", answer => answer.Remove("generatedAt")),
        Case("generatedAt que não é data", answer => answer["generatedAt"] = "ontem"),
        Case("depth ausente", answer => answer.Remove("depth")),
        Case("depth zero", answer => answer["depth"] = 0),
        Case("seeds ausente", answer => answer.Remove("seeds")),
        Case("semente sem estado", answer => answer["seeds"]![0]!.AsObject().Remove("state")),
        Case("affected ausente", answer => answer.Remove("affected")),
        Case("affected que não é lista", answer => answer["affected"] = "nada"),
        Case("afetado sem arquivo", answer => answer["affected"]![0]!.AsObject().Remove("file")),
        Case("afetado sem distância", answer => answer["affected"]![0]!.AsObject().Remove("distance")),
        Case("afetado com distância zero", answer => answer["affected"]![0]!["distance"] = 0),
        Case("afetado sem força", answer => answer["affected"]![0]!.AsObject().Remove("strength")),
        Case("força fora do vocabulário", answer => answer["affected"]![0]!["strength"] = "certain"),
        Case("afetado sem classe do caminho", answer => answer["affected"]![0]!.AsObject().Remove("pathConfidence")),
        Case("afetado sem tipo", answer => answer["affected"]![0]!.AsObject().Remove("kind")),
        Case("tipo de relação fora do vocabulário", answer => answer["affected"]![0]!["kind"] = "calls"),
        Case("afetado sem caminho", answer => answer["affected"]![0]!.AsObject().Remove("path")),
        Case("afetado sem evidências", answer => answer["affected"]![0]!.AsObject().Remove("evidence")),
        Case("evidência sem linha", answer => answer["affected"]![0]!["evidence"]![0]!.AsObject().Remove("startLine")),
        Case("candidatos que não são lista", answer => answer["affected"]![2]!["candidates"] = "src/a/rota.ts"),
        Case("cut ausente", answer => answer.Remove("cut")),
        Case("cut sem total", answer => answer["cut"]!.AsObject().Remove("omitted")),
        Case("corte por salto sem contagem", answer => answer["cut"]!["byDepth"]![0]!.AsObject().Remove("omitted")),
        Case("blindSpots ausente", answer => answer.Remove("blindSpots")),
        Case("blindSpots vazio", answer => answer["blindSpots"] = new JsonArray()),
        Case("ponto cego sem detalhe", answer => answer["blindSpots"]![0]!.AsObject().Remove("detail")),
        Case("stale ausente", answer => answer.Remove("stale")),
        Case("stale sem checked", answer => answer["stale"]!.AsObject().Remove("checked")),
        Case("stale.files que não é lista", answer => answer["stale"]!["files"] = 3),
        Case("limitations ausente", answer => answer.Remove("limitations")),
        Case("limitations vazio", answer => answer["limitations"] = new JsonArray())
    ];

    [Theory, MemberData(nameof(Broken))]
    public async Task Campo_obrigatorio_ausente_ou_fora_do_tipo_recusa_a_resposta_inteira(string reason, Action<JsonObject> change)
    {
        Assert.False(string.IsNullOrEmpty(reason));
        var broken = Edited(change);

        Assert.Null(await Read(broken));
    }

    [Fact]
    public async Task O_motor_fora_do_ar_ou_recusando_o_pedido_devolve_nulo_como_as_outras_perguntas()
    {
        foreach (var failure in new Exception[] { new EngineException("contract_error", "recusou"), new HttpRequestException("fora do ar"), new IOException("pipe"), new InvalidOperationException("parado") })
            Assert.Null(await Read(new FakeReachEngine { Fails = failure }));
    }

    [Fact]
    public async Task Projeto_sem_indice_devolve_nulo_e_nao_excecao()
    {
        Assert.Null(await Read(new FakeReachEngine { Indexed = false }));
    }

    [Fact]
    public async Task Resposta_de_outro_schema_ou_sem_o_resultado_do_reach_devolve_nulo()
    {
        Assert.Null(await Read(new FakeReachEngine { AckSchema = "ai.knowledge.sync.ack.v1" }));
        Assert.Null(await Read(new FakeReachEngine { RawGraph = new JsonObject { ["neighbors"] = new JsonObject() } }));
        Assert.Null(await Read(new FakeReachEngine { RawGraph = new JsonObject { ["reach"] = "nada" } }));
    }

    // O resultado nunca guarda número que se pareça com chance: a força é uma faixa nomeada. Se alguém acrescentar um campo numérico de nota, este teste cai.
    [Fact]
    public void Nenhum_tipo_do_resultado_tem_campo_de_probabilidade()
    {
        var types = typeof(ReachResult).Assembly.GetTypes().Where(type => type.Namespace == typeof(ReachResult).Namespace && type.Name.StartsWith("Reach", StringComparison.Ordinal)
            && type != typeof(ReachQuery) && !type.IsAbstract).ToList();
        Assert.Contains(typeof(ReachAffected), types);

        var floating = types.SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(property => property.PropertyType == typeof(double) || property.PropertyType == typeof(float) || property.PropertyType == typeof(decimal))
            .Select(property => $"{property.DeclaringType!.Name}.{property.Name}").ToList();
        Assert.Empty(floating);

        var names = types.SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(property => new[] { "probab", "score", "chance", "likelihood", "percent" }.Any(word => property.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .Select(property => $"{property.DeclaringType!.Name}.{property.Name}");
        Assert.Empty(names);
    }

    [Fact]
    public async Task Um_campo_de_probabilidade_que_o_motor_mandar_nao_chega_ao_resultado()
    {
        var result = await Read(Edited(answer => answer["affected"]![0]!["probability"] = 0.93));

        Assert.NotNull(result);
        Assert.DoesNotContain("probability", System.Text.Json.JsonSerializer.Serialize(result), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("0.93", System.Text.Json.JsonSerializer.Serialize(result), StringComparison.Ordinal);
    }
}
