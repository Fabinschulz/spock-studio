using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Management.Impact;
using Mariliz.Application.Models;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Tests;

// As fixtures do contrato são o ack de verdade do runtime: o que o cliente lê aqui é o que o Python escreve.
public class ChangeImpactTests
{
    private const string ImpactId = "imp-aaaaaaaaaaaa";
    private static readonly ChangeToAnalyze Change = new(["src/core.ts", "Loja/Pedido.cs"], [], "");

    private sealed class FakeRuntime : IChangeImpactRuntime
    {
        public Func<JsonObject, JsonObject>? Reply { get; set; }
        public TimeSpan Delay { get; set; }
        public JsonObject? Seen { get; private set; }

        public async Task<JsonObject> AnalyzeImpactAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct)
        {
            Seen = request.DeepClone().AsObject();
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct);
            return Reply!(request);
        }
    }

    private sealed class FakeModelAccess(bool configured = true) : IModelAccess
    {
        public bool Configured { get; } = configured;
        public List<string> Purposes { get; } = [];
        public List<string> Closed { get; } = [];

        public ModelGrant Open(string executionId, string purpose)
        {
            Purposes.Add(purpose);
            return new ModelGrant("http://127.0.0.1:49152/v1/model", new string('t', 43), 45_000);
        }

        public ModelUsage Close(string executionId)
        {
            Closed.Add(executionId);
            return new ModelUsage(1, 100, 50, 0);
        }

        public IReadOnlyList<ModelCallRecord> Calls(string executionId) => [];
    }

    private static JsonObject Ack(string name) => (JsonObject)ContractFiles.ReadFixture(Path.Combine("intelligence", "valid"), $"ai.impact.ack.v1--{name}.json")!;

    private static JsonObject WithId(JsonObject ack, string id)
    {
        ack["impactId"] = id;
        return ack;
    }

    private static async Task<(ChangeImpact Result, JsonObject Request)> Run(string fixture, IModelAccess? models = null)
    {
        var runtime = new FakeRuntime { Reply = request => WithId(Ack(fixture), request.Text("impactId")) };
        var result = await new ChangeImpactClient(runtime, models).AnalyzeAsync("p-cccccccccccc", "C:/dados/indice", Change, CancellationToken.None);
        return (result, runtime.Seen!);
    }

    private static string Text(JsonObject item, string name) => item[name]?.GetValue<string>() ?? "";

    [Fact]
    public void O_pedido_sem_modelo_cumpre_o_schema_e_nao_leva_proxy_nem_orcamento()
    {
        var request = ChangeImpactWire.Request(ImpactId, "ex-bbbbbbbbbbbb", "p-cccccccccccc", "C:/dados/indice", Change with { Text = "trocar o nucleo" }, null);

        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.impact.start.v1.schema.json"), request));
        Assert.False(request["policy"]!["modelAllowed"]!.GetValue<bool>());
        Assert.Null(request["broker"]);
        Assert.Equal(0, request["limits"]!["maxTokens"]!.GetValue<int>());
    }

    [Fact]
    public async Task O_pedido_com_modelo_leva_o_proxy_do_motor_o_orcamento_dele_e_fecha_a_concessao()
    {
        var models = new FakeModelAccess();

        var (_, request) = await Run("completa", models);

        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.impact.start.v1.schema.json"), request));
        Assert.True(request["policy"]!["modelAllowed"]!.GetValue<bool>());
        Assert.Equal(45_000, request["limits"]!["maxTokens"]!.GetValue<int>());
        Assert.Equal("http://127.0.0.1:49152/v1/model", request["broker"]!["url"]!.GetValue<string>());
        Assert.Equal([ModelPurposes.Workflow], models.Purposes);
        Assert.Single(models.Closed);
    }

    [Fact]
    public async Task Modelo_nao_configurado_pede_sem_modelo_e_nao_abre_concessao()
    {
        var models = new FakeModelAccess(configured: false);

        var (_, request) = await Run("sem-modelo", models);

        Assert.False(request["policy"]!["modelAllowed"]!.GetValue<bool>());
        Assert.Empty(models.Purposes);
    }

    [Fact]
    public async Task O_texto_da_pessoa_vai_no_pedido_e_o_pedido_nunca_leva_texto_de_arquivo()
    {
        var runtime = new FakeRuntime { Reply = request => WithId(Ack("sem-modelo"), request.Text("impactId")) };

        await new ChangeImpactClient(runtime).AnalyzeAsync("p-cccccccccccc", "C:/dados/indice", Change with { Text = "trocar o nucleo" }, CancellationToken.None);

        Assert.Equal("trocar o nucleo", runtime.Seen!["change"]!["text"]!.GetValue<string>());
        Assert.Equal(["change", "executionId", "impactId", "knowledgeRoot", "limits", "policy", "projectId", "schema"], runtime.Seen.Select(item => item.Key).Order().ToArray());
    }

    [Fact]
    public async Task O_ack_completo_vira_o_impacto_com_faixa_forca_e_pontos_cegos()
    {
        var (result, _) = await Run("completa");

        Assert.Equal("completed", result.Status);
        Assert.Equal(3, result.Depth);
        Assert.Equal(6, result.DependentsTotal);
        Assert.Equal(6, result.Dependents.Count);
        Assert.All(result.Dependents, item => Assert.Contains(item.Strength, new[] { "strong", "probable", "possible" }));
        Assert.Contains(result.Dependents, item => item.File == "src/c.ts" && item.Distance == 3);
        Assert.NotEmpty(result.Attention);
        Assert.All(result.Attention, item => Assert.Contains(item.Band, new[] { "baixa", "média", "alta atenção" }));
        Assert.Equal(new[] { "alta atenção", "baixa", "média" }, result.BandRules.Select(rule => rule.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.All(result.BandRules, rule => Assert.NotEmpty(rule.Rule));
        Assert.Single(result.Tests);
        Assert.NotEmpty(result.BlindSpots);
        Assert.Equal("model", result.Narrative.Source);
        Assert.NotNull(result.Narrative.Summary);
        Assert.Equal("src/core.ts", result.Narrative.LookFirst[0].File);
        Assert.Empty(result.Limitations);
    }

    [Fact]
    public async Task Sem_modelo_o_resultado_e_valido_sem_narrativa_e_com_o_aviso()
    {
        var (result, _) = await Run("sem-modelo");

        Assert.Equal("completed_with_limitations", result.Status);
        Assert.Equal("none", result.Narrative.Source);
        Assert.Null(result.Narrative.Summary);
        Assert.Empty(result.Narrative.LookFirst);
        Assert.Contains(result.Limitations, item => item.Code == "IMPACT_NO_MODEL");
        Assert.NotEmpty(result.BlindSpots);
        Assert.NotEmpty(result.Dependents);
    }

    [Fact]
    public async Task Mapa_vazio_vem_sem_dependentes_e_com_os_pontos_cegos_e_o_aviso()
    {
        var (result, _) = await Run("mapa-vazio");

        Assert.Empty(result.Dependents);
        Assert.Empty(result.Attention);
        Assert.Contains(result.Limitations, item => item.Code == "IMPACT_NOT_INDEXED");
        Assert.NotEmpty(result.BlindSpots);
    }

    [Fact]
    public async Task Ciclo_e_fronteira_de_modulo_chegam_ao_resultado()
    {
        var (result, _) = await Run("com-ciclo-e-fronteira");

        var crossing = Assert.Single(result.Crossings);
        Assert.Equal(("web", "src", 3), (crossing.DependentModule, crossing.ChangedModule, crossing.Relations));
        Assert.Contains(result.Attention, item => item.Signals.Any(signal => signal.Name == "cycle"));
    }

    [Fact]
    public async Task Recusa_e_falha_do_runtime_viram_erro_do_motor_com_codigo_proprio()
    {
        var rejected = new FakeRuntime { Reply = request => WithId(Ack("recusada"), request.Text("impactId")) };
        var failed = new FakeRuntime { Reply = request => WithId(Ack("falhou"), request.Text("impactId")) };

        var first = await Assert.ThrowsAsync<EngineException>(() => new ChangeImpactClient(rejected).AnalyzeAsync("p-cccccccccccc", "x", Change, CancellationToken.None));
        var second = await Assert.ThrowsAsync<EngineException>(() => new ChangeImpactClient(failed).AnalyzeAsync("p-cccccccccccc", "x", Change, CancellationToken.None));

        Assert.Equal("IMPACT_REJECTED", first.Code);
        Assert.Equal("IMPACT_FAILED", second.Code);
        Assert.Contains("IMPACT_NO_SEEDS", second.Message);
    }

    [Fact]
    public void Ack_de_outro_pedido_de_outro_schema_ou_com_vocabulario_novo_e_resposta_invalida()
    {
        var cases = new Dictionary<string, JsonObject>
        {
            ["outro pedido"] = WithId(Ack("completa"), "imp-bbbbbbbbbbbb"),
            ["outro schema"] = Edit(Ack("completa"), ack => ack["schema"] = "ai.investigation.ack.v1"),
            ["status novo"] = Edit(Ack("completa"), ack => ack["status"] = "unknown"),
            ["faixa nova"] = Edit(Ack("completa"), ack => ack["attention"]!["order"]![0]!["band"] = "crítica"),
            ["força nova"] = Edit(Ack("completa"), ack => ack["graph"]!["dependents"]!["items"]![0]!["strength"] = "certain"),
            ["caminho absoluto"] = Edit(Ack("completa"), ack => ack["graph"]!["dependents"]!["items"]![0]!["file"] = "/etc/passwd"),
            ["caminho com ponto ponto"] = Edit(Ack("completa"), ack => ack["graph"]!["dependents"]!["items"]![0]!["file"] = "a/../b.cs"),
            ["narrativa sem modelo com texto"] = Edit(Ack("sem-modelo"), ack => ack["narrative"]!["summary"] = new JsonObject { ["text"] = "x", ["evidence"] = new JsonArray("a") }),
            ["sem o grafo"] = Edit(Ack("completa"), ack => ack.Remove("graph"))
        };

        foreach (var (name, ack) in cases)
        {
            var error = Assert.Throws<EngineException>(() => ChangeImpactWire.Read(ack, ImpactId));
            Assert.True(error.Code is "AI_RUNTIME_INVALID_RESPONSE" or "AI_RUNTIME_INVALID", $"{name}: {error.Code}");
        }
    }

    [Fact]
    public async Task Passar_do_prazo_e_falha_dita_e_a_concessao_do_modelo_fecha_do_mesmo_jeito()
    {
        var models = new FakeModelAccess();
        var runtime = new FakeRuntime { Reply = request => throw new InvalidOperationException("nao deve ser chamado"), Delay = TimeSpan.FromHours(1) };
        using var cts = new CancellationTokenSource();

        var pending = new ChangeImpactClient(runtime, models).AnalyzeAsync("p-cccccccccccc", "x", Change, cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Single(models.Closed);
    }

    private static JsonObject Edit(JsonObject ack, Action<JsonObject> change)
    {
        change(ack);
        return ack;
    }
}
