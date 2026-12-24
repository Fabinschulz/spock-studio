using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Tests;

// EP-6: a avaliação final da entrega. Aqui, a função determinística com insumos montados à mão (casos de borda e reprodutibilidade);
// o git real e o protocolo estão em DeliveryEvaluationServiceTests.
public sealed class DeliveryEvaluationTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
    private int _sequence;

    private static ChangedFile File(string path, string status = FileStatuses.Modified, params string[] added)
    {
        DiffLine[] lines = [.. added.Select((text, index) => new DiffLine('+', null, index + 1, text))];
        return new ChangedFile(path, null, status, added.Length, 0, added.Length == 0 ? [] : [new DiffHunk(1, null, lines)], null);
    }

    private static ChangedFile Skipped(string path, string reason) => new(path, null, FileStatuses.Modified, 3, 0, [], reason);

    private static ChangedFile Deleted(string path) => new(path, null, FileStatuses.Deleted, 0, 4, [], null);

    private ReviewFinding Finding(string rule = ReviewRules.SecretProvider, string severity = QualitySeverities.High, string confidence = FindingConfidences.Confirmed,
        string path = "src/Pay.cs", int? line = 12)
    {
        var id = "f-" + (++_sequence).ToString("x12");
        return new ReviewFinding(id, rule, "rev-000000000001", "p-000000000001", path, line, line, true, FindingCategories.Security, severity, confidence,
            "Achado de teste", "Descrição.", new FindingEvidence("x", EvidenceRelations.AddedLine, "diff", null, []), "Esperado.", "Atual.", "Corrija.", null, null,
            "engine", "detector", FindingStatuses.Open, At);
    }

    private static JudgeResult Judge(string id, string verdict, string reason = "ok") => new(id, id, verdict, reason, [], [], true);

    private static List<JudgeResult> Judges(params JudgeResult[] overrides)
    {
        var all = new List<JudgeResult>
        {
            Judge(JudgeIds.Security, ReviewVerdicts.Approved), Judge(JudgeIds.Architecture, ReviewVerdicts.Approved), Judge(JudgeIds.CodeQuality, ReviewVerdicts.Approved),
            Judge(JudgeIds.Regression, ReviewVerdicts.Approved), Judge(JudgeIds.Requirements, ReviewVerdicts.NotRun, "Sem critérios."), Judge(JudgeIds.Dependency, ReviewVerdicts.NotRun, "Sem mapa."),
            Judge(JudgeIds.Model, ReviewVerdicts.NotRun, "Não pedida."), Judge(JudgeIds.Execution, ReviewVerdicts.NotRun, "Não pedida."), Judge(JudgeIds.Final, ReviewVerdicts.Approved)
        };
        foreach (var judge in overrides) all[all.FindIndex(item => item.Id == judge.Id)] = judge;
        return all;
    }

    private static GateResult Gate(string id, string kind, string state, int? exit = null) =>
        new(id, kind, "dotnet", "dotnet " + kind, ".", "detected", state, exit, 1000, "resumo", null);

    private ReviewView View(IReadOnlyList<ReviewFinding>? findings = null, IReadOnlyList<RequirementCheck>? requirements = null, IReadOnlyList<GateResult>? gates = null,
        IReadOnlyList<FindingDecision>? decisions = null, string mode = ReviewModes.WorkingTree, string? treeId = "tree-0123456789abcdef", IReadOnlyList<JudgeResult>? judges = null)
    {
        var list = findings ?? [];
        var review = new ReviewRecord(ReviewContract.Version, "rev-000000000001", "p-000000000001", mode, null, null, null, "0123456789abcdef", At, At.AddSeconds(5),
            ReviewVerdicts.Approved, "Resumo.", new ReviewCounts(2, 2, list.Count, list.Count, 0, 0, new Dictionary<string, int>()), [], list, judges ?? Judges(), [], [], ["Limite."], [],
            null, requirements, gates, null, null, null, null, treeId);
        var applied = decisions ?? [];
        var resolved = applied.Where(decision => FindingDecisions.Resolves(decision.Decision)).Select(decision => decision.FindingId).ToHashSet();
        var blocking = list.Count(finding => ReviewJudges.IsBlocking(finding) && !resolved.Contains(finding.Id));
        return new ReviewView(review, applied, new ReviewStatus(review.Verdict, blocking, 0, blocking == 0, null));
    }

    private static DeliveryInputs Inputs(ReviewView view, string freshness = DeliveryFreshnessValues.Fresh, DeliveryCriteria? criteria = null, DeliveryPlan? plan = null,
        IReadOnlyList<ChangedFile>? changes = null, IReadOnlyList<GateResult>? extraGates = null) => new(view, freshness, criteria, plan, changes, extraGates);

    private static DeliveryCriteria Informed(params string[] items) => new(items, CriteriaOrigins.Informed);

    private static DeliveryEvaluation Evaluate(DeliveryInputs inputs, GatePolicy? policy = null) => DeliveryEvaluator.Evaluate(inputs, policy);

    // Cobertura de requisitos

    [Fact]
    public void Criterio_que_cita_um_nome_entre_crases_ganha_evidencia_na_linha_adicionada()
    {
        var changes = new[] { File("src/Frete.cs", FileStatuses.Modified, "namespace App;", "public decimal CalculaFrete(Pedido p) => 10m;") };

        var coverage = Evaluate(Inputs(View(), criteria: Informed("O frete é calculado por `CalculaFrete` antes do pagamento"), changes: changes)).Indicators.Coverage;

        Assert.Equal(IndicatorStates.Measured, coverage.State);
        var item = Assert.Single(coverage.Items);
        Assert.True(item.Covered);
        Assert.Equal(EvidenceBases.AddedLine, item.Basis);
        var evidence = Assert.Single(coverage.Evidence);
        Assert.Equal(("src/Frete.cs", 2), (evidence.Path, evidence.Line));
        Assert.Equal((1, 1, 1.0), (coverage.Total, coverage.Covered, coverage.Ratio));
    }

    [Fact]
    public void Criterio_que_cita_um_caminho_so_conta_se_o_arquivo_tem_linha_adicionada()
    {
        var changes = new[] { File("src/Pagamento.cs", FileStatuses.Modified, "class Pagamento {}"), Deleted("src/Antigo.cs") };

        var coverage = Evaluate(Inputs(View(), criteria: Informed("Pagamento em src/Pagamento.cs aceita cartão", "Remover o legado de src/Antigo.cs"), changes: changes)).Indicators.Coverage;

        Assert.Equal(1, coverage.Covered);
        Assert.Contains(coverage.Items, item => item.Covered && item.Text.Contains("Pagamento.cs"));
        Assert.Contains(coverage.Items, item => !item.Covered && item.Text.Contains("Antigo.cs"));
        Assert.Equal(0.5, coverage.Ratio);
    }

    [Fact]
    public void Nome_que_so_aparece_em_arquivo_de_teste_vale_como_teste_e_o_de_producao_tem_prioridade()
    {
        var changes = new[]
        {
            File("tests/FreteTests.cs", FileStatuses.Modified, "Assert.Equal(1, CalculaFrete());"),
            File("src/Imposto.cs", FileStatuses.Modified, "decimal CalculaImposto() => 1;")
        };

        var coverage = Evaluate(Inputs(View(), criteria: Informed("Frete via `CalculaFrete`", "Imposto via `CalculaImposto`"), changes: changes)).Indicators.Coverage;

        Assert.Equal(EvidenceBases.TestChange, coverage.Items.Single(item => item.Text.StartsWith("Frete")).Basis);
        Assert.Equal(EvidenceBases.AddedLine, coverage.Items.Single(item => item.Text.StartsWith("Imposto")).Basis);
    }

    private static DeliveryCriteria Story(params string[] items) =>
        new(items, CriteriaOrigins.Backlog, [.. items.Select((text, index) => new CriterionMark(text, 8, index + 1))]);

    [Theory]
    [InlineData("src/orders/index.test.tsx", "it('US-8 CA2: mostra o motivo', () => {})")]
    [InlineData("src/orders/index.test.tsx", "describe(\"us-008 ca02\", () => {})")]
    [InlineData("tests/OrdersTests.cs", "public void US8_CA2_mostra_o_motivo()")]
    [InlineData("tests/test_orders.py", "def test_us8_ca2_mostra_o_motivo():")]
    public void Teste_que_cita_a_marca_do_criterio_e_evidencia(string path, string line)
    {
        var coverage = Evaluate(Inputs(View(), criteria: Story("Vejo a lista", "Vejo o motivo"), changes: [File(path, FileStatuses.Modified, line)])).Indicators.Coverage;

        var covered = Assert.Single(coverage.Items, item => item.Covered);
        Assert.Equal(("Vejo o motivo", EvidenceBases.TestChange), (covered.Text, covered.Basis));
        Assert.Contains("US-8 CA2", covered.Reason);
        Assert.Contains("US-8 CA1", coverage.Items.Single(item => !item.Covered).Reason);
    }

    [Theory]
    [InlineData("src/orders/index.tsx", "const titulo = 'US-8 CA1'")]
    [InlineData("src/orders/index.test.tsx", "// US-8 CA1 fica para depois")]
    [InlineData("src/orders/index.test.tsx", " * US-8 CA1")]
    [InlineData("src/orders/index.test.tsx", "it.todo('US-8 CA1: lista')")]
    [InlineData("src/orders/index.test.tsx", "it.skip('US-8 CA1: lista', () => {})")]
    [InlineData("src/orders/index.test.tsx", "xit('US-8 CA1: lista', () => {})")]
    [InlineData("tests/OrdersTests.cs", "[Fact(Skip = \"depois\", DisplayName = \"US-8 CA1\")]")]
    [InlineData("src/orders/index.test.tsx", "it('US-8 CA11: outro critério', () => {})")]
    [InlineData("src/orders/index.test.tsx", "it('US-18 CA1: outra história', () => {})")]
    [InlineData("src/orders/index.test.tsx", "it('US-8: lista os pedidos', () => {})")]
    public void Marca_fora_de_teste_que_roda_ou_de_outro_criterio_nao_conta(string path, string line)
    {
        var coverage = Evaluate(Inputs(View(), criteria: Story("Vejo a lista"), changes: [File(path, FileStatuses.Modified, line)])).Indicators.Coverage;

        Assert.Equal((1, 0), (coverage.Total, coverage.Covered));
    }

    [Fact]
    public void Criterio_em_prosa_sem_citar_codigo_fica_sem_evidencia_e_diz_por_que()
    {
        var changes = new[] { File("src/Frete.cs", FileStatuses.Modified, "public decimal Frete() => 10m;") };

        var coverage = Evaluate(Inputs(View(), criteria: Informed("O cliente vê o frete antes de pagar"), changes: changes)).Indicators.Coverage;

        Assert.Equal(IndicatorStates.Measured, coverage.State);
        Assert.Equal((1, 0, 0.0), (coverage.Total, coverage.Covered, coverage.Ratio));
        Assert.Contains("não cita código", coverage.Items[0].Reason);
        Assert.Empty(coverage.Evidence);
    }

    [Fact]
    public void Conferencia_de_modelo_gravada_com_linha_conta_como_evidencia_mas_parcial_nao()
    {
        var checks = new[]
        {
            new RequirementCheck(1, "O cliente vê o frete antes de pagar", RequirementStatuses.Met, "src/Tela.cs", 40, "x", null),
            new RequirementCheck(2, "O boleto vence em três dias", RequirementStatuses.Partial, "src/Boleto.cs", 3, "x", null)
        };

        var coverage = Evaluate(Inputs(View(requirements: checks), criteria: Informed("O cliente vê o frete antes de pagar", "O boleto vence em três dias"), changes: [])).Indicators.Coverage;

        Assert.Equal(1, coverage.Covered);
        Assert.Equal(EvidenceBases.ModelCheck, coverage.Items.Single(item => item.Covered).Basis);
        Assert.False(coverage.Items.Single(item => item.Text.StartsWith("O boleto")).Covered);
    }

    [Fact]
    public void Sem_criterios_a_cobertura_nao_e_mensuravel_e_nunca_zero()
    {
        var evaluation = Evaluate(Inputs(View(), changes: [File("src/A.cs", FileStatuses.Modified, "x")]));

        var coverage = evaluation.Indicators.Coverage;
        Assert.Equal(IndicatorStates.NotMeasurable, coverage.State);
        Assert.Null(coverage.Ratio);
        Assert.Contains("não inventa requisitos", coverage.Reason);
        Assert.Equal(0, coverage.Total);
    }

    [Fact]
    public void Sem_diff_e_sem_conferencia_gravada_nao_ha_o_que_medir_e_nao_vira_zero()
    {
        var coverage = Evaluate(Inputs(View(), criteria: Informed("Usa `Frete`"), changes: null)).Indicators.Coverage;

        Assert.Equal(IndicatorStates.NotMeasurable, coverage.State);
        Assert.Null(coverage.Ratio);
        Assert.Contains("diff", coverage.Reason);
    }

    [Fact]
    public void Criterios_repetidos_contam_uma_vez()
    {
        var coverage = Evaluate(Inputs(View(), criteria: Informed("Usa `Frete`", "  usa   `frete` ", "Outro critério"), changes: [])).Indicators.Coverage;

        Assert.Equal(2, coverage.Total);
    }

    // Aderência ao plano

    private static DeliveryPlan Plan(IReadOnlyList<DeliveryPlanStep> steps) => new("informed", steps);

    [Fact]
    public void Sem_plano_a_aderencia_nao_e_mensuravel()
    {
        var plan = Evaluate(Inputs(View(), changes: [File("src/A.cs")])).Indicators.Plan;

        Assert.Equal(IndicatorStates.NotMeasurable, plan.State);
        Assert.Null(plan.Ratio);
        Assert.Contains("Não há plano", plan.Reason);
    }

    [Fact]
    public void Plano_so_com_passos_de_processo_nao_e_conferivel_contra_o_diff()
    {
        var plan = Evaluate(Inputs(View(), plan: Plan([new("context", "Contexto", []), new("tests", "Rodar testes", [])]), changes: [File("src/A.cs")])).Indicators.Plan;

        Assert.Equal(IndicatorStates.NotMeasurable, plan.State);
        Assert.Equal(2, plan.Steps);
        Assert.Equal(0, plan.Mappable);
        Assert.Contains("etapas de processo", plan.Reason);
    }

    [Fact]
    public void Passos_com_caminhos_medem_a_aderencia_e_listam_o_escopo_extra()
    {
        var changes = new[]
        {
            File("src/Frete/Calculo.cs", FileStatuses.Modified, "a"), File("tests/Frete/CalculoTests.cs", FileStatuses.Modified, "t"),
            File("src/Outro/Coisa.cs", FileStatuses.Modified, "b"), File("README.md", FileStatuses.Modified, "doc"),
            Skipped("dist/app.js", SkipReasons.Generated), Skipped("pnpm-lock.yaml", SkipReasons.Generated)
        };
        var plan = Plan([new("s1", "Calcular o frete", ["src/Frete/"]), new("s2", "Exibir na tela", ["src/Tela/**"]), new("s3", "Rodar testes", [])]);

        var indicator = Evaluate(Inputs(View(), plan: plan, changes: changes)).Indicators.Plan;

        Assert.Equal(IndicatorStates.Measured, indicator.State);
        Assert.Equal((3, 2, 1, 0.5), (indicator.Steps, indicator.Mappable, indicator.Touched, indicator.Ratio));
        Assert.Equal(PlanStepStates.Touched, indicator.StepResults.Single(step => step.Id == "s1").State);
        Assert.Equal(PlanStepStates.Untouched, indicator.StepResults.Single(step => step.Id == "s2").State);
        Assert.Equal(PlanStepStates.Unmappable, indicator.StepResults.Single(step => step.Id == "s3").State);
        // O teste do arquivo coberto não é escopo extra; gerado e arquivo de bloqueio ficam de fora da conta.
        Assert.Equal(["README.md", "src/Outro/Coisa.cs"], indicator.ExtraScope);
        Assert.Equal(["dist/app.js", "pnpm-lock.yaml"], indicator.Ignored);
    }

    [Theory]
    [InlineData("src/**/*.cs", "src/a/b/C.cs", true)]
    [InlineData("src/*.cs", "src/a/C.cs", false)]
    [InlineData("src/Frete", "src/Frete/Calculo.cs", true)]
    [InlineData("src/Frete", "src/Fretes/Calculo.cs", false)]
    [InlineData("./src/Frete/", "src/Frete/Calculo.cs", true)]
    [InlineData("src\\Frete\\", "src/Frete/Calculo.cs", true)]
    [InlineData("Docs/Readme.md", "docs/readme.md", true)]
    public void Os_caminhos_do_plano_casam_pasta_arquivo_e_padrao(string pattern, string path, bool expected) =>
        Assert.Equal(expected, PlanPaths.Matches(pattern, path));

    // Qualidade dos testes

    [Fact]
    public void Sem_execucao_observada_o_estado_e_tests_not_observed_e_nada_se_infere()
    {
        var changes = new[] { File("src/Frete.cs", FileStatuses.Modified, "a"), File("tests/FreteTests.cs", FileStatuses.Modified, "t"), File("src/Imposto.cs", FileStatuses.Modified, "b") };

        var tests = Evaluate(Inputs(View(), changes: changes)).Indicators.Tests;

        Assert.Equal(IndicatorStates.Measured, tests.State);
        Assert.Equal(TestExecutionStates.NotObserved, tests.Execution);
        Assert.Equal((2, 1, 0.5), (tests.ProductionFilesChanged, tests.ProductionWithTest, tests.PairRatio));
        Assert.Equal(["src/Imposto.cs"], tests.ProductionWithoutTest);
        Assert.Contains(tests.Limitations, text => text.Contains("tests_not_observed"));
    }

    [Fact]
    public void Execucao_de_teste_observada_diz_passou_ou_falhou_e_build_nao_conta()
    {
        var passed = Evaluate(Inputs(View(gates: [Gate("test:.:dotnet", GateKinds.Test, GateStates.Passed, 0), Gate("build:.:dotnet", GateKinds.Build, GateStates.Failed, 1)]), changes: [])).Indicators.Tests;
        var failed = Evaluate(Inputs(View(gates: [Gate("test:.:dotnet", GateKinds.Test, GateStates.Failed, 1)]), changes: [])).Indicators.Tests;
        var notDone = Evaluate(Inputs(View(gates: [Gate("test:.:dotnet", GateKinds.Test, GateStates.TimedOut)]), changes: [])).Indicators.Tests;

        Assert.Equal(TestExecutionStates.Passed, passed.Execution);
        Assert.Equal(TestExecutionStates.Failed, failed.Execution);
        Assert.Equal(TestExecutionStates.NotObserved, notDone.Execution);
        Assert.Single(passed.Runs);
    }

    [Fact]
    public void Execucao_informada_fora_da_revisao_tambem_conta()
    {
        var tests = Evaluate(Inputs(View(), changes: [], extraGates: [Gate("test:.:pnpm", GateKinds.Test, GateStates.Passed, 0)])).Indicators.Tests;

        Assert.Equal(TestExecutionStates.Passed, tests.Execution);
    }

    [Fact]
    public void Teste_apagado_e_achados_de_regressao_aparecem_como_sinal()
    {
        var finding = Finding(ReviewRules.TestSkipped, QualitySeverities.Medium, FindingConfidences.Confirmed, "tests/A.cs", 3);

        var tests = Evaluate(Inputs(View([finding]), changes: [Deleted("tests/Velho.cs"), File("src/A.cs", FileStatuses.Modified, "x")])).Indicators.Tests;

        Assert.Equal(["tests/Velho.cs"], tests.DeletedTestFiles);
        Assert.Equal([finding.Id], tests.RegressionFindings);
        Assert.Contains(tests.Evidence, item => item.Kind == "deleted-test");
    }

    [Fact]
    public void Sem_diff_e_sem_execucao_a_qualidade_dos_testes_nao_e_mensuravel_mas_o_estado_de_execucao_aparece()
    {
        var tests = Evaluate(Inputs(View(), changes: null)).Indicators.Tests;

        Assert.Equal(IndicatorStates.NotMeasurable, tests.State);
        Assert.Equal(TestExecutionStates.NotObserved, tests.Execution);
        Assert.Null(tests.PairRatio);
    }

    [Theory]
    [InlineData("src/OrderService.cs", "tests/OrderServiceTests.cs", true)]
    [InlineData("web/src/Cart.tsx", "web/src/Cart.test.tsx", true)]
    [InlineData("app/pricing.py", "tests/test_pricing.py", true)]
    [InlineData("src/Contest.cs", "tests/ContestTests.cs", true)]
    [InlineData("src/Order.cs", "tests/OrderServiceTests.cs", false)]
    public void O_teste_corresponde_ao_arquivo_de_producao_pelo_nome(string production, string test, bool expected) =>
        Assert.Equal(expected, TestPairing.Pairs(File(production), File(test)));

    // Qualidade do código, risco, confiança

    [Fact]
    public void Qualidade_do_codigo_conta_achados_por_regra_gravidade_e_confianca_sem_nota()
    {
        var a = Finding(ReviewRules.SecretProvider, QualitySeverities.Critical, FindingConfidences.Confirmed);
        var b = Finding(ReviewRules.EmptyCatch, QualitySeverities.Medium, FindingConfidences.Heuristic);
        var c = Finding(ReviewRules.EmptyCatch, QualitySeverities.Medium, FindingConfidences.Heuristic);
        var decision = new FindingDecision(c.Id, FindingDecisions.FalsePositive, "não é erro engolido", At, "rev-000000000001");

        var evaluation = Evaluate(Inputs(View([a, b, c], decisions: [decision])));
        var code = evaluation.Indicators.Code;

        Assert.Equal((3, 2, 1), (code.Findings, code.Open, code.Resolved));
        Assert.Equal(2, code.ByRule.Single(item => item.Key == ReviewRules.EmptyCatch).Count);
        Assert.Equal(["critical", "medium"], code.BySeverity.Select(item => item.Key));
        Assert.Equal(1, code.ByConfidence.Single(item => item.Key == FindingConfidences.Confirmed).Count);
        Assert.DoesNotMatch(new System.Text.RegularExpressions.Regex("\"[A-Za-z]*score[A-Za-z]*\"\\s*:", System.Text.RegularExpressions.RegexOptions.IgnoreCase), JsonSerializer.Serialize(evaluation, IntegrationJson.Options));
    }

    [Fact]
    public void O_risco_residual_e_uma_lista_ordenada_e_nao_um_numero_magico()
    {
        var blocking = Finding();
        var warn = Finding(ReviewRules.EmptyCatch, QualitySeverities.Medium, FindingConfidences.Heuristic);
        var changes = new[] { File("src/Frete.cs", FileStatuses.Modified, "a"), File("src/Fora.cs", FileStatuses.Modified, "b") };

        var risk = Evaluate(Inputs(View([warn, blocking]), DeliveryFreshnessValues.Stale, Informed("O cliente vê o frete"), Plan([new("s1", "Frete", ["src/Frete.cs"])]), changes)).Indicators.Risk;

        Assert.Equal(risk.Total, risk.Items.Count);
        Assert.Equal(
            [RiskKinds.OpenBlockingFinding, RiskKinds.OpenNeedsCheckFinding, RiskKinds.CriterionWithoutEvidence, RiskKinds.JudgeNotRun, RiskKinds.ExtraScope, RiskKinds.ReviewNotFresh, RiskKinds.TestsNotObserved],
            risk.Items.Select(item => item.Kind).Distinct());
        Assert.Contains(risk.Items, item => item.Kind == RiskKinds.ExtraScope && item.Ref == "src/Fora.cs");
        Assert.Contains(risk.ByKind, item => item.Key == RiskKinds.JudgeNotRun && item.Count == 4);
    }

    [Fact]
    public void Confianca_depende_dos_indicadores_mensuraveis_do_frescor_e_da_origem_dos_criterios()
    {
        var changes = new[] { File("src/Frete.cs", FileStatuses.Modified, "CalculaFrete();") };
        var plan = Plan([new("s1", "Frete", ["src/"])]);
        var criteria = Informed("Usa `CalculaFrete`");

        var high = Evaluate(Inputs(View(), DeliveryFreshnessValues.Fresh, criteria, plan, changes)).Indicators.Confidence;
        var inferred = Evaluate(Inputs(View(), DeliveryFreshnessValues.Fresh, new DeliveryCriteria(criteria.Items, CriteriaOrigins.Inferred), plan, changes)).Indicators.Confidence;
        var unknown = Evaluate(Inputs(View(), DeliveryFreshnessValues.Unknown, criteria, plan, changes)).Indicators.Confidence;
        var stale = Evaluate(Inputs(View(), DeliveryFreshnessValues.Stale, criteria, plan, null)).Indicators.Confidence;
        var thin = Evaluate(Inputs(View(), DeliveryFreshnessValues.Fresh, null, null, changes)).Indicators.Confidence;

        Assert.Equal((ConfidenceLevels.High, 4), (high.Level, high.Measurable));
        Assert.Equal(ConfidenceLevels.Medium, inferred.Level);
        Assert.Equal(ConfidenceLevels.Medium, unknown.Level);
        Assert.Equal(ConfidenceLevels.Low, stale.Level);
        Assert.Equal((ConfidenceLevels.Low, 2), (thin.Level, thin.Measurable));
        Assert.Contains(inferred.Factors, factor => factor.Name == "criteria-origin" && factor.Effect == "lowers-one");
        Assert.Contains("evaluation-confidence/1", high.Method);
    }

    [Fact]
    public void A_similaridade_semantica_nao_e_implementada_e_diz_por_que()
    {
        var similarity = Evaluate(Inputs(View())).Indicators.Similarity;

        Assert.Equal(IndicatorStates.NotImplemented, similarity.State);
        Assert.Contains("índice vetorial", similarity.Reason);
    }

    [Fact]
    public void Todo_indicador_carrega_estado_metodo_com_versao_fontes_e_limitacoes()
    {
        var indicators = Evaluate(Inputs(View([Finding()]), criteria: Informed("Usa `X`"), changes: [File("src/A.cs", FileStatuses.Modified, "X")])).Indicators;

        Indicator[] all = [indicators.Coverage, indicators.Plan, indicators.Tests, indicators.Code, indicators.Risk, indicators.Confidence, indicators.Similarity];
        Assert.All(all, indicator =>
        {
            Assert.Matches(@"^[a-z-]+/\d+", indicator.Method);
            Assert.NotEmpty(indicator.Limitations);
            Assert.False(string.IsNullOrWhiteSpace(indicator.Name));
        });
        Assert.All(all.Where(indicator => indicator.State != IndicatorStates.NotImplemented), indicator => Assert.NotEmpty(indicator.Sources));
        Assert.All(all.Where(indicator => indicator.State == IndicatorStates.NotMeasurable), indicator => Assert.False(string.IsNullOrWhiteSpace(indicator.Reason)));
    }

    // Gates

    private static GateOutcome Gate(DeliveryEvaluation evaluation, string id) => evaluation.Gates.Results.Single(result => result.Id == id);

    private DeliveryEvaluation Healthy(Func<ReviewView, ReviewView>? view = null, string freshness = DeliveryFreshnessValues.Fresh, GatePolicy? policy = null, bool tests = true, DeliveryPlan? plan = null)
    {
        var changes = new[] { File("src/Frete.cs", FileStatuses.Modified, "CalculaFrete();"), File("tests/FreteTests.cs", FileStatuses.Modified, "t") };
        var baseView = View(gates: tests ? [Gate("test:.:dotnet", GateKinds.Test, GateStates.Passed, 0)] : null);
        return Evaluate(Inputs(view?.Invoke(baseView) ?? baseView, freshness, Informed("Usa `CalculaFrete`"), plan, changes), policy);
    }

    [Fact]
    public void Entrega_com_tudo_em_ordem_passa_em_todos_os_gates_e_cada_um_diz_o_porque()
    {
        var evaluation = Healthy();

        Assert.Equal(DeliveryGateStatuses.Passed, evaluation.Gates.Outcome);
        Assert.False(evaluation.Gates.BlocksAutomaticCompletion);
        Assert.Equal(DeliveryGateCatalog.All.Count, evaluation.Gates.Results.Count);
        Assert.All(evaluation.Gates.Results, result =>
        {
            Assert.Contains(result.Id, result.Why);
            Assert.False(string.IsNullOrWhiteSpace(result.Observed));
            Assert.False(string.IsNullOrWhiteSpace(result.Limit));
        });
    }

    [Fact]
    public void Achado_critico_em_aberto_bloqueia_e_o_porque_mostra_o_numero_e_o_limite()
    {
        var evaluation = Healthy(view => View([Finding(ReviewRules.SecretProvider, QualitySeverities.Critical)], gates: view.Review.Gates));

        var gate = Gate(evaluation, DeliveryGateIds.NoOpenCritical);
        Assert.Equal(DeliveryGateStatuses.Blocked, gate.Status);
        Assert.True(evaluation.Gates.BlocksAutomaticCompletion);
        Assert.Contains("1 achado(s) bloqueante(s) e 1 crítico(s) em aberto", gate.Why);
        Assert.Contains("limite: nenhum em aberto", gate.Why);
        Assert.Equal(DeliveryGateStatuses.Blocked, evaluation.Gates.Outcome);
    }

    [Fact]
    public void Achado_critico_descartado_pela_pessoa_deixa_de_bloquear()
    {
        var finding = Finding(ReviewRules.SecretProvider, QualitySeverities.Critical);
        var decision = new FindingDecision(finding.Id, FindingDecisions.FalsePositive, "valor de exemplo no teste", At, "rev-000000000001");

        var evaluation = Healthy(view => View([finding], gates: view.Review.Gates, decisions: [decision]));

        Assert.Equal(DeliveryGateStatuses.Passed, Gate(evaluation, DeliveryGateIds.NoOpenCritical).Status);
    }

    [Fact]
    public void Revisao_desatualizada_bloqueia_e_frescor_desconhecido_pede_entrada()
    {
        var stale = Healthy(freshness: DeliveryFreshnessValues.Stale);
        var unknown = Healthy(freshness: DeliveryFreshnessValues.Unknown);
        var branch = Healthy(freshness: DeliveryFreshnessValues.NotApplicable);

        Assert.Equal(DeliveryGateStatuses.Blocked, Gate(stale, DeliveryGateIds.ReviewFresh).Status);
        Assert.Equal(DeliveryGateStatuses.NeedsInput, Gate(unknown, DeliveryGateIds.ReviewFresh).Status);
        Assert.Equal(DeliveryGateStatuses.Passed, Gate(branch, DeliveryGateIds.ReviewFresh).Status);
    }

    [Fact]
    public void Testes_nao_observados_pedem_entrada_e_testes_que_falharam_bloqueiam()
    {
        var notObserved = Healthy(tests: false);
        var failed = Healthy(view => View(gates: [Gate("test:.:dotnet", GateKinds.Test, GateStates.Failed, 1)]));

        var gate = Gate(notObserved, DeliveryGateIds.TestsObserved);
        Assert.Equal(DeliveryGateStatuses.NeedsInput, gate.Status);
        Assert.Contains("tests_not_observed", gate.Observed);
        Assert.Equal(DeliveryGateStatuses.NeedsInput, notObserved.Gates.Outcome);
        Assert.Equal(DeliveryGateStatuses.Blocked, Gate(failed, DeliveryGateIds.TestsObserved).Status);
    }

    [Fact]
    public void Sem_criterios_o_contexto_minimo_pede_entrada_e_a_cobertura_nao_aprova()
    {
        var evaluation = Evaluate(Inputs(View(gates: [Gate("test:.:dotnet", GateKinds.Test, GateStates.Passed, 0)]), changes: []));

        Assert.Equal(DeliveryGateStatuses.NeedsInput, Gate(evaluation, DeliveryGateIds.CriteriaPresent).Status);
        Assert.Equal(DeliveryGateStatuses.NeedsInput, Gate(evaluation, DeliveryGateIds.CriteriaWithEvidence).Status);
        Assert.Equal(DeliveryGateStatuses.NeedsInput, evaluation.Gates.Outcome);
    }

    [Fact]
    public void Cobertura_abaixo_do_minimo_pede_conferencia_por_padrao_e_o_projeto_pode_endurecer_ou_afrouxar()
    {
        var changes = new[] { File("src/A.cs", FileStatuses.Modified, "UsaA();") };
        var inputs = Inputs(View(gates: [Gate("test:.:dotnet", GateKinds.Test, GateStates.Passed, 0)]), criteria: Informed("Usa `UsaA`", "Usa `UsaB`"), changes: changes);

        var byDefault = Evaluate(inputs);
        var stricter = Evaluate(inputs, DeliveryGatePolicyResolver.Resolve(DeliveryGatePolicyReader.Parse("deliveryGates:\n  - id: DG-005\n    mode: blocking\n")));
        var looser = Evaluate(inputs, DeliveryGatePolicyResolver.Resolve(DeliveryGatePolicyReader.Parse("deliveryGates:\n  - id: DG-005\n    minCoverage: 0.5\n")));

        Assert.Equal(DeliveryGateStatuses.NeedsInput, Gate(byDefault, DeliveryGateIds.CriteriaWithEvidence).Status);
        Assert.Contains("cobertura 50% (1 de 2 critérios)", Gate(byDefault, DeliveryGateIds.CriteriaWithEvidence).Why);
        Assert.Equal(DeliveryGateStatuses.Blocked, Gate(stricter, DeliveryGateIds.CriteriaWithEvidence).Status);
        Assert.Equal(GateSources.Project, Gate(stricter, DeliveryGateIds.CriteriaWithEvidence).Source);
        Assert.Equal(DeliveryGateStatuses.Passed, Gate(looser, DeliveryGateIds.CriteriaWithEvidence).Status);
        Assert.Equal(GateSources.Project, stricter.Gates.PolicySource);
    }

    [Fact]
    public void Escopo_extra_so_informa_por_padrao_e_pode_ser_endurecido()
    {
        var plan = Plan([new("s1", "Frete", ["src/Frete.cs"])]);
        var changes = new[] { File("src/Frete.cs", FileStatuses.Modified, "a"), File("src/Fora.cs", FileStatuses.Modified, "b") };
        var inputs = Inputs(View(), plan: plan, criteria: Informed("Usa `a`"), changes: changes);

        var informative = Gate(Evaluate(inputs), DeliveryGateIds.ScopeWithinPlan);
        var strict = Gate(Evaluate(inputs, DeliveryGatePolicyResolver.Resolve(DeliveryGatePolicyReader.Parse("deliveryGates:\n  - id: DG-006\n    mode: warning\n"))), DeliveryGateIds.ScopeWithinPlan);
        var tolerant = Gate(Evaluate(inputs, DeliveryGatePolicyResolver.Resolve(DeliveryGatePolicyReader.Parse("deliveryGates:\n  - id: DG-006\n    mode: blocking\n    maxExtraFiles: 1\n"))), DeliveryGateIds.ScopeWithinPlan);

        Assert.Equal(DeliveryGateStatuses.Passed, informative.Status);
        Assert.Contains("informativo", informative.Why);
        Assert.Equal(DeliveryGateStatuses.NeedsInput, strict.Status);
        Assert.Equal(DeliveryGateStatuses.Passed, tolerant.Status);
    }

    [Fact]
    public void Gate_do_piso_nao_se_afrouxa_e_o_aviso_diz_por_que()
    {
        var policy = DeliveryGatePolicyResolver.Resolve(DeliveryGatePolicyReader.Parse("deliveryGates:\n  - id: DG-003\n    mode: informative\n  - id: DG-002\n    mode: warning\n  - id: DG-004\n    mode: blocking\n"));

        Assert.Equal(RuleModesBlocking, policy.Gates.Single(gate => gate.Definition.Id == DeliveryGateIds.NoOpenCritical).Mode);
        Assert.Equal(2, policy.Issues.Count(issue => issue.Code == GatePolicyIssueCodes.MandatoryWeakened));
        Assert.Contains(policy.Issues, issue => issue.GateId == "DG-003" && issue.Message.Contains("não afrouxá-lo"));

        var evaluation = Healthy(view => View([Finding(ReviewRules.SecretProvider, QualitySeverities.Critical)], gates: view.Review.Gates), policy: policy);
        Assert.Equal(DeliveryGateStatuses.Blocked, Gate(evaluation, DeliveryGateIds.NoOpenCritical).Status);
        Assert.Equal(2, evaluation.Gates.PolicyIssues.Count);
    }

    private const string RuleModesBlocking = "blocking";

    [Fact]
    public void Tela_alterada_num_projeto_com_a_conferencia_pede_a_execucao_observada()
    {
        var screen = new[] { File("src/features/orders/index.tsx", FileStatuses.Modified, "export const Orders = () => null") };
        var other = new[] { File("src/Frete.cs", FileStatuses.Modified, "a") };
        GateOutcome Check(bool offered, ChangedFile[]? changes, string? run = null) => Gate(Evaluate(Inputs(View(), changes: changes,
            extraGates: run is null ? null : [Gate("visual:.:npm", GateKinds.Visual, run, 0)]) with { VisualCheckOffered = offered }), DeliveryGateIds.ScreensChecked);

        Assert.Equal(DeliveryGateStatuses.Passed, Check(false, screen).Status);
        Assert.Equal(DeliveryGateStatuses.Passed, Check(true, other).Status);
        Assert.Contains("visual_not_observed", Check(true, screen).Why);
        Assert.Equal(DeliveryGateStatuses.NeedsInput, Check(true, screen).Status);
        // Sem o diff não dá para saber que tela não mudou.
        Assert.Equal(DeliveryGateStatuses.NeedsInput, Check(true, null).Status);
        Assert.Equal(DeliveryGateStatuses.NeedsInput, Check(true, screen, GateStates.Blocked).Status);
        Assert.Equal(DeliveryGateStatuses.Blocked, Check(true, screen, GateStates.Failed).Status);
        Assert.Equal(DeliveryGateStatuses.Passed, Check(true, screen, GateStates.Passed).Status);
    }

    [Fact]
    public void A_conferencia_das_telas_nao_se_afrouxa()
    {
        var policy = DeliveryGatePolicyResolver.Resolve(DeliveryGatePolicyReader.Parse("deliveryGates:\n  - id: DG-007\n    mode: informative\n"));

        Assert.Equal(RuleModesBlocking, policy.Gates.Single(gate => gate.Definition.Id == DeliveryGateIds.ScreensChecked).Mode);
        Assert.Contains(policy.Issues, issue => issue.Code == GatePolicyIssueCodes.MandatoryWeakened);
    }

    [Fact]
    public void A_politica_recusa_o_que_nao_vale_e_nunca_derruba_a_avaliacao()
    {
        const string yaml = """
            deliveryGates:
              - id: DG-999
              - id: DG-005
                mode: loud
                minCoverage: 1.5
              - id: DG-001
                minCoverage: 0.3
              - id: DG-006
                maxExtraFiles: -2
              - mode: blocking
              - id: DG-006
                mode: warning
            """;

        var declared = DeliveryGatePolicyReader.Parse(yaml);
        var policy = DeliveryGatePolicyResolver.Resolve(declared);

        string[] codes = [.. policy.Issues.Select(issue => issue.Code)];
        Assert.Contains(GatePolicyIssueCodes.MissingId, codes);
        Assert.Contains(GatePolicyIssueCodes.UnknownGate, codes);
        Assert.Contains(GatePolicyIssueCodes.InvalidMode, codes);
        Assert.Contains(GatePolicyIssueCodes.InvalidThreshold, codes);
        Assert.Contains(GatePolicyIssueCodes.ParameterNotApplicable, codes);
        Assert.Contains(GatePolicyIssueCodes.Duplicate, codes);
        Assert.Equal(DeliveryGatePolicyResolver.Resolve(ProjectGateDeclarations.None).Gates.Select(gate => gate.Mode), policy.Gates.Select(gate => gate.Mode));
    }

    [Fact]
    public void Secao_ausente_ou_ilegivel_vira_padrao_ou_aviso()
    {
        Assert.True(DeliveryGatePolicyReader.Parse("rules:\n  - id: QR-REL-002\n").IsEmpty);
        Assert.True(DeliveryGatePolicyReader.Parse("").IsEmpty);
        var broken = DeliveryGatePolicyReader.Parse("deliveryGates:\n  - id: DG-005\n    minCoverage: muito\n");
        Assert.Equal(GatePolicyIssueCodes.SectionInvalid, Assert.Single(broken.Issues).Code);
        Assert.Equal(GateSources.Engine, DeliveryGatePolicyResolver.Resolve(broken).Source);
    }

    // Reprodutibilidade

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, IntegrationJson.Options);

    [Fact]
    public void Os_mesmos_insumos_dao_o_mesmo_resultado_qualquer_que_seja_a_ordem_de_entrada()
    {
        var f1 = Finding(ReviewRules.EmptyCatch, QualitySeverities.Medium, FindingConfidences.Heuristic, "src/B.cs", 4);
        var f2 = Finding(ReviewRules.SecretProvider, QualitySeverities.Critical, FindingConfidences.Confirmed, "src/A.cs", 9);
        var f3 = Finding(ReviewRules.TestSkipped, QualitySeverities.Medium, FindingConfidences.Confirmed, "tests/A.cs", 2);
        ChangedFile[] files =
        [
            File("src/Frete.cs", FileStatuses.Modified, "CalculaFrete();", "Outra();"), File("tests/FreteTests.cs", FileStatuses.Modified, "t"), File("src/Fora.cs", FileStatuses.Modified, "b"),
            Skipped("dist/x.js", SkipReasons.Generated), Deleted("tests/Velho.cs")
        ];
        GateResult[] gates = [Gate("test:.:dotnet", GateKinds.Test, GateStates.Passed, 0), Gate("build:.:dotnet", GateKinds.Build, GateStates.Passed, 0)];
        string[] criteria = ["Usa `CalculaFrete`", "O cliente vê o frete", "Imposto em src/Fora.cs"];
        DeliveryPlanStep[] steps = [new("s1", "Frete", ["src/Frete.cs", "tests/"]), new("s2", "Tela", ["web/**"]), new("s3", "Processo", [])];

        var first = Evaluate(Inputs(View([f1, f2, f3], gates: gates), criteria: Informed(criteria), plan: Plan(steps), changes: files));
        var repeated = Evaluate(Inputs(View([f1, f2, f3], gates: gates), criteria: Informed(criteria), plan: Plan(steps), changes: files));
        var shuffled = Evaluate(Inputs(View([f3, f1, f2], gates: [.. gates.Reverse()]), criteria: Informed([.. criteria.Reverse()]),
            plan: Plan([.. steps.Reverse().Select(step => step with { Paths = [.. step.Paths.Reverse()] })]), changes: [.. files.Reverse()]));

        Assert.Equal(Json(first), Json(repeated));
        Assert.Equal(Json(first), Json(shuffled));
        Assert.StartsWith("dlv-", first.InputsHash);
    }

    [Fact]
    public void Mudar_um_insumo_muda_o_hash_dos_insumos_e_so_o_que_depende_dele()
    {
        var changes = new[] { File("src/Frete.cs", FileStatuses.Modified, "CalculaFrete();") };
        var baseline = Evaluate(Inputs(View(), criteria: Informed("Usa `CalculaFrete`"), changes: changes));
        var other = Evaluate(Inputs(View(), criteria: Informed("Usa `CalculaImposto`"), changes: changes));

        Assert.NotEqual(baseline.InputsHash, other.InputsHash);
        Assert.NotEqual(Json(baseline.Indicators.Coverage), Json(other.Indicators.Coverage));
        Assert.Equal(Json(baseline.Indicators.Code), Json(other.Indicators.Code));
        Assert.Equal(DeliveryContract.MethodVersion, baseline.MethodVersion);
    }

    [Fact]
    public void Cada_indicador_cita_os_ids_e_hashes_das_fontes()
    {
        var evaluation = Evaluate(Inputs(View(), criteria: Informed("Usa `X`"), changes: [File("src/A.cs", FileStatuses.Modified, "X")], plan: Plan([new("s1", "A", ["src/"])])));

        Assert.Contains(evaluation.Indicators.Coverage.Sources, source => source.Kind == "review" && source.Id == "rev-000000000001" && source.Hash == "tree-0123456789abcdef");
        Assert.Contains(evaluation.Indicators.Coverage.Sources, source => source.Kind == "criteria" && source.Id == CriteriaOrigins.Informed && source.Hash is { Length: 16 });
        Assert.Contains(evaluation.Indicators.Coverage.Sources, source => source.Kind == "diff" && source.Hash is { Length: 16 });
        Assert.Contains(evaluation.Indicators.Plan.Sources, source => source.Kind == "plan");
    }

    // Juízes e independência

    private sealed class FixedJudge(string independence) : IDeliveryJudge
    {
        public string Id => "model-x";
        public string Independence => independence;
        public JudgeOpinion Opine(DeliveryInputs inputs) => new(Id, independence, ReviewVerdicts.Approved, "parece bom");
    }

    [Fact]
    public void Uma_opiniao_de_juiz_extra_so_e_registrada_e_nunca_muda_indicador_nem_gate()
    {
        var inputs = Inputs(View(), criteria: Informed("Usa `X`"), changes: [File("src/A.cs", FileStatuses.Modified, "X")]);

        var without = Evaluate(inputs);
        var with = DeliveryEvaluator.Evaluate(inputs, null, [new FixedJudge(JudgeIndependence.ModelSameContext)]);

        Assert.Empty(without.Opinions);
        Assert.Equal(JudgeIndependence.ModelSameContext, Assert.Single(with.Opinions).Independence);
        Assert.Equal(Json(without.Indicators), Json(with.Indicators));
        Assert.Equal(Json(without.Gates), Json(with.Gates));
    }

    [Theory]
    [InlineData(JudgeIndependence.Deterministic, true)]
    [InlineData(JudgeIndependence.Execution, true)]
    [InlineData(JudgeIndependence.ModelSameContext, false)]
    [InlineData(JudgeIndependence.ModelOtherProvider, false)]
    public void So_regra_deterministica_e_execucao_real_contam_como_independentes(string kind, bool counts) =>
        Assert.Equal(counts, JudgeIndependence.Counts(kind));

    [Fact]
    public void A_avaliacao_diz_que_nao_e_estimativa_calibrada_nem_nota_unica_nem_bloqueio_de_pr()
    {
        var limitations = string.Join(' ', Evaluate(Inputs(View())).Limitations);

        Assert.Contains("não tem precisão estatística", limitations);
        Assert.Contains("Não há nota única", limitations);
        Assert.Contains("outra entrega", limitations);
    }
}
