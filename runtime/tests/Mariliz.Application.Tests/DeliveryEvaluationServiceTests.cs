using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// EP-6: a avaliação final montada sobre git de verdade e uma revisão de verdade (a do CodeReviewService), sem fixture sintética de revisão.
public sealed class DeliveryEvaluationServiceTests : IDisposable
{
    private const string FreteCode = "namespace App;\n\npublic class Frete\n{\n    public decimal CalculaFrete(decimal total) => total * 0.1m;\n}\n";
    private const string FreteTests = "namespace App.Tests;\n\npublic class FreteTests\n{\n    [Fact]\n    public void Calcula() { }\n}\n";

    private readonly TempProject _project = new();
    private readonly LocalEngine _engine;
    private readonly string _projectId;
    private readonly FileReviewStore _store;
    private readonly CodeReviewService _review;
    private readonly DeliveryEvaluationService _delivery;
    private readonly EngineSession _session;

    public DeliveryEvaluationServiceTests()
    {
        _engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _project.Write("README.md", "# App\n");
        Commit("inicio", init: true);
        _projectId = _engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        var files = new TestFilesFactory();
        var git = new GitChangeReader(new SystemProcessRunner(), files);
        _store = new FileReviewStore(_project.DataDir);
        var clock = new FakeClock();
        var decisions = new ReviewDecisionService(_engine.Workspace, _store, clock, new MemoryAudit());
        _review = new CodeReviewService(_engine.Workspace, git, _store, clock, files, new MemoryAudit());
        _delivery = new DeliveryEvaluationService(_engine.Workspace, git, _store, decisions, files);
        _session = new EngineSession("test", workspace: _engine.Workspace, quality: _review, qualityDecisions: decisions, qualityDelivery: _delivery);
    }

    public void Dispose() => _project.Dispose();

    private void Commit(string message, bool init = false)
    {
        if (init) _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", message);
    }

    private static DeliveryPlan Plan(params (string Id, string Title, string[] Paths)[] steps) =>
        new("informed", [.. steps.Select(step => new DeliveryPlanStep(step.Id, step.Title, step.Paths))]);

    private Task<DeliveryEvaluation> Evaluate(string? reviewId = null, IReadOnlyList<string>? criteria = null, DeliveryPlan? plan = null) =>
        _delivery.EvaluateAsync(new DeliveryRequest(_projectId, reviewId, null, null, criteria, plan), CancellationToken.None);

    private static GateOutcome Gate(DeliveryEvaluation evaluation, string id) => evaluation.Gates.Results.Single(result => result.Id == id);

    private static readonly string[] Criteria = ["O cálculo do frete usa `CalculaFrete`", "O cliente vê o frete na tela de pagamento"];

    [Fact]
    public async Task Pasta_de_trabalho_real_cobre_o_criterio_que_cita_o_codigo_e_deixa_sem_evidencia_o_de_prosa()
    {
        _project.Write("src/Frete.cs", FreteCode);
        _project.Write("tests/FreteTests.cs", FreteTests);
        var review = await _review.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        var evaluation = await Evaluate(review.Id, Criteria, Plan(("s1", "Calcular o frete", ["src/"]), ("s2", "Mostrar na tela", ["web/**"])));

        Assert.Equal(DeliveryFreshnessValues.Fresh, evaluation.Freshness);
        Assert.Equal(review.Id, evaluation.ReviewId);
        var coverage = evaluation.Indicators.Coverage;
        Assert.Equal((IndicatorStates.Measured, 2, 1), (coverage.State, coverage.Total, coverage.Covered));
        var covered = Assert.Single(coverage.Items, item => item.Covered);
        Assert.Equal(EvidenceBases.AddedLine, covered.Basis);
        Assert.Contains("CalculaFrete", covered.Text);
        Assert.Contains(coverage.Evidence, item => item.Path == "src/Frete.cs" && item.Line is 5);
        Assert.Contains(evaluation.Indicators.Risk.Items, item => item.Kind == RiskKinds.CriterionWithoutEvidence);

        var plan = evaluation.Indicators.Plan;
        Assert.Equal(IndicatorStates.Measured, plan.State);
        Assert.Empty(plan.ExtraScope);
        Assert.Equal(PlanStepStates.Untouched, plan.StepResults.Single(step => step.Id == "s2").State);

        Assert.Equal(TestExecutionStates.NotObserved, evaluation.Indicators.Tests.Execution);
        Assert.Equal(1, evaluation.Indicators.Tests.ProductionWithTest);
        Assert.NotEqual(DeliveryGateStatuses.Passed, Gate(evaluation, DeliveryGateIds.TestsObserved).Status);
        Assert.True(evaluation.Gates.BlocksAutomaticCompletion || evaluation.Gates.Outcome != DeliveryGateStatuses.Passed);
        Assert.Contains("não", Gate(evaluation, DeliveryGateIds.TestsObserved).Why, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task O_mesmo_repositorio_e_a_mesma_revisao_dao_o_mesmo_resultado()
    {
        _project.Write("src/Frete.cs", FreteCode);
        var review = await _review.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        var first = await Evaluate(review.Id, Criteria);
        var second = await Evaluate(review.Id, [.. Criteria.Reverse()]);

        Assert.Equal(first.InputsHash, second.InputsHash);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(first, IntegrationJson.Options), System.Text.Json.JsonSerializer.Serialize(second, IntegrationJson.Options));
    }

    [Fact]
    public async Task Mudar_a_pasta_depois_da_revisao_deixa_a_avaliacao_velha_e_o_gate_diz_por_que()
    {
        _project.Write("src/Frete.cs", FreteCode);
        var review = await _review.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);
        _project.Write("src/Outro.cs", "namespace App;\n\npublic class Outro { }\n");

        var evaluation = await Evaluate(review.Id, Criteria);

        Assert.Equal(DeliveryFreshnessValues.Stale, evaluation.Freshness);
        var fresh = Gate(evaluation, DeliveryGateIds.ReviewFresh);
        Assert.Equal(DeliveryGateStatuses.Blocked, fresh.Status);
        Assert.Equal(DeliveryGateStatuses.Blocked, evaluation.Gates.Outcome);
        Assert.True(evaluation.Gates.BlocksAutomaticCompletion);
        Assert.False(string.IsNullOrWhiteSpace(fresh.Why));
        // O diff de agora não é o que a revisão leu: nenhum critério ganha evidência com ele.
        Assert.NotEqual(IndicatorStates.Measured, evaluation.Indicators.Coverage.State);
        Assert.Equal(ConfidenceLevels.Low, evaluation.Indicators.Confidence.Level);
    }

    [Fact]
    public async Task Sem_criterios_nem_plano_nem_teste_a_avaliacao_diz_o_que_nao_mediu()
    {
        _project.Write("src/Frete.cs", FreteCode);
        var review = await _review.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        var evaluation = await Evaluate(review.Id);

        Assert.Equal(IndicatorStates.NotMeasurable, evaluation.Indicators.Coverage.State);
        Assert.Equal(IndicatorStates.NotMeasurable, evaluation.Indicators.Plan.State);
        Assert.Equal(TestExecutionStates.NotObserved, evaluation.Indicators.Tests.Execution);
        Assert.Equal(IndicatorStates.NotImplemented, evaluation.Indicators.Similarity.State);
        Assert.NotEqual(DeliveryGateStatuses.Passed, Gate(evaluation, DeliveryGateIds.CriteriaPresent).Status);
        Assert.Equal(ConfidenceLevels.Low, evaluation.Indicators.Confidence.Level);
    }

    [Fact]
    public async Task Escopo_fora_do_plano_aparece_na_lista_e_nos_riscos()
    {
        _project.Write("src/Frete.cs", FreteCode);
        _project.Write("src/Imposto.cs", "namespace App;\n\npublic class Imposto { }\n");
        var review = await _review.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        var evaluation = await Evaluate(review.Id, plan: Plan(("s1", "Calcular o frete", ["src/Frete.cs"])));

        Assert.Equal(["src/Imposto.cs"], evaluation.Indicators.Plan.ExtraScope);
        Assert.Contains(evaluation.Indicators.Risk.Items, item => item.Kind == RiskKinds.ExtraScope && item.Ref == "src/Imposto.cs");
    }

    [Fact]
    public async Task Revisao_de_ramo_usa_o_diff_do_ramo_e_perde_a_validade_quando_a_ponta_muda()
    {
        _project.Git("checkout", "-b", "feat/frete");
        _project.Write("src/Frete.cs", FreteCode);
        Commit("frete");
        var review = await _review.ReviewBranchAsync(_projectId, "main", "feat/frete", CancellationToken.None);

        var evaluation = await Evaluate(review.Id, Criteria);

        Assert.Equal(DeliveryFreshnessValues.NotApplicable, evaluation.Freshness);
        Assert.Equal(1, evaluation.Indicators.Coverage.Covered);

        _project.Write("src/Outro.cs", "namespace App;\n\npublic class Outro { }\n");
        Commit("outro");
        var later = await Evaluate(review.Id, Criteria);

        Assert.Equal(DeliveryFreshnessValues.Stale, later.Freshness);
        Assert.Equal(DeliveryGateStatuses.Blocked, Gate(later, DeliveryGateIds.ReviewFresh).Status);
    }

    [Fact]
    public async Task Revisao_de_commit_usa_o_diff_do_commit()
    {
        _project.Write("src/Frete.cs", FreteCode);
        Commit("frete");
        var sha = _project.GitOutput("rev-parse", "HEAD");
        var review = await _review.ReviewCommitAsync(_projectId, sha, ReviewOptions.Default, CancellationToken.None);

        var evaluation = await Evaluate(review.Id, Criteria);

        Assert.Equal(DeliveryFreshnessValues.NotApplicable, evaluation.Freshness);
        Assert.Equal(1, evaluation.Indicators.Coverage.Covered);
    }

    [Fact]
    public async Task A_politica_do_projeto_no_spock_yaml_vale_e_o_piso_dos_gates_obrigatorios_nao_cede()
    {
        _project.Write("spock.yaml", "deliveryGates:\n  - id: DG-005\n    mode: blocking\n    minCoverage: 1.0\n  - id: DG-002\n    mode: informative\n");
        _project.Write("src/Frete.cs", FreteCode);
        var review = await _review.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        var evaluation = await Evaluate(review.Id, Criteria);

        Assert.Equal(GateSources.Project, evaluation.Gates.PolicySource);
        Assert.Equal(DeliveryGateStatuses.Blocked, Gate(evaluation, DeliveryGateIds.CriteriaWithEvidence).Status);
        Assert.Contains(evaluation.Gates.PolicyIssues, issue => issue.GateId == DeliveryGateIds.ReviewFresh && issue.Code == GatePolicyIssueCodes.MandatoryWeakened);
        Assert.True(Gate(evaluation, DeliveryGateIds.ReviewFresh).Mandatory);
        Assert.NotEqual("informative", Gate(evaluation, DeliveryGateIds.ReviewFresh).Mode);
    }

    [Fact]
    public async Task Sem_revisao_no_projeto_o_servico_recusa_com_o_motivo()
    {
        var error = await Assert.ThrowsAsync<Mariliz.Application.Execution.EngineException>(() => Evaluate());

        Assert.Equal("DELIVERY_REVIEW_NOT_FOUND", error.Code);
        Assert.Contains("revisão", error.Message);
    }

    // Protocolo

    private JsonObject Call(JsonObject parameters, string method = ProtocolMethods.QualityDeliveryEvaluate) =>
        _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    [Fact]
    public void O_metodo_e_anunciado_no_hello_e_roda_como_lento()
    {
        var hello = _session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "h", ["method"] = "engine.hello",
            ["params"] = new JsonObject { ["protocol"] = new JsonArray(1), ["hostVersion"] = "t" }
        }.ToJsonString()).Response["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();

        Assert.Contains(ProtocolMethods.QualityDeliveryEvaluate, hello);
        Assert.Contains(ProtocolMethods.QualityDeliveryEvaluate, ProtocolMethods.Slow);
    }

    [Fact]
    public async Task A_avaliacao_pelo_protocolo_tem_o_formato_do_contrato()
    {
        _project.Write("src/Frete.cs", FreteCode);
        _project.Write("tests/FreteTests.cs", FreteTests);
        var review = await _review.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        var response = Call(new JsonObject
        {
            ["projectId"] = _projectId,
            ["reviewId"] = review.Id,
            ["criteria"] = new JsonArray(Criteria.Select(text => (JsonNode)JsonValue.Create(text)!).ToArray()),
            ["plan"] = new JsonObject
            {
                ["source"] = "informed",
                ["steps"] = new JsonArray(
                    new JsonObject { ["id"] = "s1", ["title"] = "Calcular o frete", ["paths"] = new JsonArray("src/") },
                    new JsonObject { ["id"] = "s2", ["title"] = "Mostrar na tela", ["paths"] = new JsonArray("web/**") })
            }
        });

        var result = response["result"]?.AsObject() ?? throw new InvalidOperationException(response.ToJsonString());
        var evaluation = result["evaluation"]!;
        Assert.Equal(DeliveryContract.Version, evaluation["contract"]!.GetValue<string>());
        Assert.Equal("fresh", evaluation["freshness"]!.GetValue<string>());
        Assert.Equal("measured", evaluation["indicators"]!["coverage"]!["state"]!.GetValue<string>());
        Assert.Equal("not_implemented", evaluation["indicators"]!["similarity"]!["state"]!.GetValue<string>());
        Assert.Equal("tests_not_observed", evaluation["indicators"]!["tests"]!["execution"]!.GetValue<string>());
        GoldenFixtures.Check("quality-delivery-evaluation", Scrub(result));
    }

    [Fact]
    public void Sem_revisao_o_protocolo_responde_erro_com_o_codigo()
    {
        var response = Call(new JsonObject { ["projectId"] = _projectId });

        Assert.Contains("DELIVERY_REVIEW_NOT_FOUND", response["error"]!.ToJsonString());
    }

    [Fact]
    public void Parametros_mal_formados_sao_recusados()
    {
        Assert.NotNull(Call(new JsonObject())["error"]);
        Assert.NotNull(Call(new JsonObject { ["projectId"] = _projectId, ["reviewId"] = "não-é-id" })["error"]);
        Assert.NotNull(Call(new JsonObject { ["projectId"] = _projectId, ["criteria"] = "texto solto" })["error"]);
    }

    private JsonNode Scrub(JsonObject node)
    {
        var text = GoldenFixtures.Normalize(node, _projectId, Path.GetFileName(_project.Root)).ToJsonString();
        text = System.Text.RegularExpressions.Regex.Replace(text, "rev-[0-9a-f]{12}", "rev-000000000000");
        text = System.Text.RegularExpressions.Regex.Replace(text, "dlv-[0-9a-f]+", "dlv-0000000000000000");
        return JsonNode.Parse(text)!;
    }
}
