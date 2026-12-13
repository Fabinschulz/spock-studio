using System.Text.RegularExpressions;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Tests;

// O veredito, a taxa de aprovação, a cobertura do mapa e o relatório de 15 seções: contas sobre texto e números, sem navegador, git nem modelo.
public sealed class AssessmentVerdictTests
{
    private static readonly DateTimeOffset Moment = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static PlanScenario Planned(string id, string? criticality = null, string? origin = null, IReadOnlyList<string>? acceptance = null, params PlanStep[] steps) =>
        new(id, id.ToUpperInvariant(), steps.Length > 0 ? steps : [new PlanStep(StepKinds.Open, Path: "/")], null, null, criticality, null, acceptance, origin);

    private static StoredPlan Plan(string hash = Hash, params PlanScenario[] scenarios) => new(hash, Moment, new AssessmentPlan(PlanContract.Version, scenarios));

    private static ScenarioResult Result(string id, string state, string? code = null) =>
        new(id, id.ToUpperInvariant(), state, code, code is null ? null : "motivo", [], [], []);

    private static ExecutionRecord Execution(string state, string planHash, params ScenarioResult[] scenarios) => new(ExecutionContract.Version, "asm-aaaaaaaaaaaa", "run-bbbbbbbbbbbb",
        planHash, state, Moment, Moment.AddMinutes(1), null, scenarios, ExecutionTotals.Of(scenarios), []);

    private static AssessmentVerdict Verdict(ExecutionRecord execution, StoredPlan? plan) => VerdictRules.Decide(execution, plan)!;

    // ---- o veredito por regra ----

    [Theory]
    [InlineData(ScenarioStates.Passed, null, Criticalities.Critical, VerdictCodes.Approved)]
    // Nunca "aprovado" com cenário crítico que não concluiu, qualquer que seja o motivo.
    [InlineData(ScenarioStates.Blocked, ExecutionCodes.CredentialsMissing, Criticalities.Critical, VerdictCodes.Inconclusive)]
    [InlineData(ScenarioStates.NotRun, ExecutionCodes.BrowserUnavailable, Criticalities.Critical, VerdictCodes.Inconclusive)]
    [InlineData(ScenarioStates.Inconclusive, ExecutionCodes.EvidenceMissing, Criticalities.Critical, VerdictCodes.Inconclusive)]
    // Crítico ou alto que falhou por comportamento da aplicação reprova.
    [InlineData(ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet, Criticalities.Critical, VerdictCodes.Rejected)]
    [InlineData(ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet, Criticalities.High, VerdictCodes.Rejected)]
    [InlineData(ScenarioStates.Failed, ExecutionCodes.A11yViolation, Criticalities.Critical, VerdictCodes.Rejected)]
    // Sem classe de problema o motor não afirma que não foi a aplicação.
    [InlineData(ScenarioStates.Failed, null, Criticalities.Critical, VerdictCodes.Rejected)]
    // Falha que não é da aplicação não reprova: o cenário não disse nada sobre ela.
    [InlineData(ScenarioStates.Failed, ExecutionCodes.BrowserFailed, Criticalities.Critical, VerdictCodes.Inconclusive)]
    [InlineData(ScenarioStates.Failed, ExecutionCodes.ScenarioTimeout, Criticalities.Critical, VerdictCodes.Inconclusive)]
    [InlineData(ScenarioStates.Failed, ExecutionCodes.BrowserFailed, Criticalities.High, VerdictCodes.ApprovedWithCaveats)]
    // O que não é crítico nem alto vira ressalva, não reprovação.
    [InlineData(ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet, Criticalities.Medium, VerdictCodes.ApprovedWithCaveats)]
    [InlineData(ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet, Criticalities.Low, VerdictCodes.ApprovedWithCaveats)]
    [InlineData(ScenarioStates.Blocked, ExecutionCodes.CredentialsMissing, Criticalities.High, VerdictCodes.ApprovedWithCaveats)]
    [InlineData(ScenarioStates.NotRun, ExecutionCodes.BrowserUnavailable, Criticalities.Low, VerdictCodes.ApprovedWithCaveats)]
    // Sem criticidade no plano o cenário vale média.
    [InlineData(ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet, null, VerdictCodes.ApprovedWithCaveats)]
    public void O_veredito_de_um_cenario_segue_a_regra_da_criticidade(string state, string? code, string? criticality, string expected)
    {
        var plan = Plan(Hash, Planned("a", criticality));

        var verdict = Verdict(Execution(ExecutionStates.Finished, Hash, Result("a", state, code)), plan);

        Assert.Equal(expected, verdict.Code);
        Assert.Equal(VerdictCodes.Label(expected), verdict.Label);
    }

    [Fact]
    public void Um_cenario_critico_bloqueado_nunca_deixa_o_veredito_em_aprovado_mesmo_com_o_resto_passando()
    {
        var plan = Plan(Hash, Planned("a", Criticalities.Critical), Planned("b", Criticalities.Low), Planned("c", Criticalities.Medium));
        var execution = Execution(ExecutionStates.Finished, Hash, Result("a", ScenarioStates.Blocked, ExecutionCodes.CredentialsMissing), Result("b", ScenarioStates.Passed), Result("c", ScenarioStates.Passed));

        var verdict = Verdict(execution, plan);

        Assert.Equal(VerdictCodes.Inconclusive, verdict.Code);
        Assert.NotEqual(VerdictCodes.Approved, verdict.Code);
        var finding = Assert.Single(verdict.Findings);
        Assert.Equal(("a", Criticalities.Critical, true), (finding.ScenarioId, finding.Criticality, finding.Declared));
    }

    [Fact]
    public void A_reprovacao_vem_antes_do_nao_conclusivo()
    {
        var plan = Plan(Hash, Planned("a", Criticalities.Critical), Planned("b", Criticalities.High));
        var execution = Execution(ExecutionStates.Finished, Hash, Result("a", ScenarioStates.Blocked, ExecutionCodes.CredentialsMissing), Result("b", ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet));

        Assert.Equal(VerdictCodes.Rejected, Verdict(execution, plan).Code);
    }

    [Fact]
    public void Um_critico_que_passou_com_um_medio_que_falhou_e_aprovado_com_ressalvas()
    {
        var plan = Plan(Hash, Planned("a", Criticalities.Critical), Planned("b", Criticalities.Medium));
        var execution = Execution(ExecutionStates.Finished, Hash, Result("a", ScenarioStates.Passed), Result("b", ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet));

        var verdict = Verdict(execution, plan);

        Assert.Equal(VerdictCodes.ApprovedWithCaveats, verdict.Code);
        Assert.Equal(["b"], verdict.Findings.Select(item => item.ScenarioId));
    }

    [Theory]
    [InlineData(ExecutionStates.Cancelled)]
    [InlineData(ExecutionStates.Interrupted)]
    [InlineData(ExecutionStates.Failed)]
    public void Execucao_que_nao_chegou_ao_fim_e_nao_conclusiva_mesmo_com_o_que_rodou_passando(string state)
    {
        var plan = Plan(Hash, Planned("a", Criticalities.Critical));

        Assert.Equal(VerdictCodes.Inconclusive, Verdict(Execution(state, Hash, Result("a", ScenarioStates.Passed)), plan).Code);
    }

    [Fact]
    public void Execucao_em_andamento_nao_tem_veredito_e_plano_sem_cenario_e_nao_conclusivo()
    {
        Assert.Null(VerdictRules.Decide(Execution(ExecutionStates.Running, Hash), null));
        Assert.Equal(VerdictCodes.Inconclusive, Verdict(Execution(ExecutionStates.Finished, Hash), null).Code);
    }

    [Fact]
    public void Plano_que_mudou_depois_da_execucao_nao_empresta_criticidade_ao_resultado()
    {
        var other = new string('b', 64);
        var plan = Plan(other, Planned("a", Criticalities.Critical));
        var execution = Execution(ExecutionStates.Finished, Hash, Result("a", ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet));

        var verdict = Verdict(execution, plan);

        // Sem a criticidade conferida, o cenário vale média: ressalva, e a conta diz que o plano não declarou.
        Assert.Equal(VerdictCodes.ApprovedWithCaveats, verdict.Code);
        Assert.False(Assert.Single(verdict.Findings).Declared);
    }

    [Fact]
    public void Todos_passando_e_aprovado_sem_nada_pesando()
    {
        var verdict = Verdict(Execution(ExecutionStates.Finished, Hash, Result("a", ScenarioStates.Passed), Result("b", ScenarioStates.Passed)), Plan(Hash, Planned("a", Criticalities.Critical), Planned("b")));

        Assert.Equal(VerdictCodes.Approved, verdict.Code);
        Assert.Empty(verdict.Findings);
    }

    // ---- a taxa de aprovação ----

    [Fact]
    public void A_taxa_de_aprovacao_nao_conta_bloqueados_nem_nao_rodados()
    {
        var rate = PassRate.Of(new ExecutionTotals(3, 1, 2, 1, 4));

        // passaram ÷ (passaram + falharam + sem conclusão) = 3 ÷ 5.
        Assert.Equal(0.6, rate.Rate);
        Assert.Equal(5, rate.Base);
        Assert.Equal((2, 4), (rate.Blocked, rate.NotRun));
        Assert.Contains("Bloqueados e não rodados não entram na conta", PassRate.Formula, StringComparison.Ordinal);
    }

    [Fact]
    public void Sem_cenario_que_passou_falhou_ou_ficou_sem_conclusao_nao_ha_taxa_e_nao_zero()
    {
        Assert.Null(PassRate.Of(new ExecutionTotals(0, 0, 2, 0, 1)).Rate);
        Assert.Equal(0d, PassRate.Of(new ExecutionTotals(0, 2, 0, 0, 0)).Rate);
    }

    // ---- a cobertura do mapa ----

    private static SurfaceItem Page(string? path, string file, int line, string origin = SurfaceOrigins.Code) =>
        new(SurfaceKinds.Page, "react-router", path, file, line, origin, null, path is not null, null, null, null, null, false, "linha");

    private static SurfaceItem Endpoint(string method, string path, string file, int line) =>
        new(SurfaceKinds.Endpoint, "aspnet", path, file, line, SurfaceOrigins.Code, method, true, null, null, null, null, false, "linha");

    private static SurfaceItem Other(string kind, string path) =>
        new(kind, "react-router", path, "web/src/routes.tsx", 1, SurfaceOrigins.Code, null, true, null, null, null, null, false, "linha");

    private static readonly SurfaceItem[] Map =
    [
        Page("/", "web/src/routes.tsx", 10), Page("/pedidos", "web/src/routes.tsx", 20), Page("/clientes/:id", "web/src/routes.tsx", 30),
        Endpoint("GET", "/api/pedidos", "api/Program.cs", 5),
        // Fora da conta: curinga, caminho montado em execução, moldura, redirecionamento e o que só a aplicação aberta mostrou.
        Page("/*", "web/src/routes.tsx", 40), Page(null, "web/src/routes.tsx", 50), Other(SurfaceKinds.Layout, "/"), Other(SurfaceKinds.Redirect, "/antigo"),
        Page("/so-no-navegador", "web/src/routes.tsx", 60, SurfaceOrigins.Observed)
    ];

    private static AssessmentPlan CoveragePlan() => new(PlanContract.Version,
    [
        Planned("home", steps: new PlanStep(StepKinds.Open, Path: "/")), Planned("pedidos", steps: new PlanStep(StepKinds.Open, Path: "/pedidos")),
        Planned("cliente", steps: new PlanStep(StepKinds.Open, Path: "/clientes/7"))
    ]);

    private static readonly Dictionary<string, string> Outcome = new()
    {
        ["home"] = ScenarioStates.Passed, ["pedidos"] = ScenarioStates.Failed, ["cliente"] = ScenarioStates.NotRun
    };

    [Fact]
    public void A_cobertura_conta_so_o_que_um_cenario_que_passou_percorre_e_diz_o_que_ficou_fora_da_conta()
    {
        var (summary, items) = CoverageCalculator.Calculate(Map, CoveragePlan(), Outcome, null);

        Assert.Equal(4, summary.Total);
        Assert.Equal(3, summary.WithScenario);
        Assert.Equal(1, summary.Covered);
        Assert.Equal((3, 1, 1, 0), (summary.Pages, summary.PagesCovered, summary.Endpoints, summary.EndpointsCovered));
        // O curinga e o caminho montado em execução: a tela precisa dizer quantos.
        Assert.Equal(2, summary.OutOfCalculation);
        Assert.Equal(0.25, summary.Rate);
        Assert.DoesNotContain(items, item => item.Item.Path is "/*" or "/so-no-navegador" or null);
    }

    [Fact]
    public void Os_tres_sinais_de_risco_ficam_lado_a_lado_e_a_ordem_nao_e_uma_nota()
    {
        var changes = new Dictionary<string, int> { ["web/src/routes.tsx"] = 5, ["api/program.cs"] = 1 };

        var (_, items) = CoverageCalculator.Calculate(Map, CoveragePlan(), Outcome, changes);

        var byPath = items.ToDictionary(item => $"{item.Item.Method} {item.Item.Path}".Trim());
        Assert.Equal((5, true, ScenarioStates.Failed, false), (byPath["/pedidos"].Changes, byPath["/pedidos"].HasScenario, byPath["/pedidos"].LastResult, byPath["/pedidos"].Covered));
        Assert.Equal((5, true, ScenarioStates.Passed, true), (byPath["/"].Changes, byPath["/"].HasScenario, byPath["/"].LastResult, byPath["/"].Covered));
        Assert.Equal((5, true, ScenarioStates.NotRun, false), (byPath["/clientes/:id"].Changes, byPath["/clientes/:id"].HasScenario, byPath["/clientes/:id"].LastResult, byPath["/clientes/:id"].Covered));
        Assert.Equal((1, false, CoverageResults.None, false), (byPath["GET /api/pedidos"].Changes, byPath["GET /api/pedidos"].HasScenario, byPath["GET /api/pedidos"].LastResult, byPath["GET /api/pedidos"].Covered));
        // Falhou primeiro, depois quem não tem cenário, depois o resto.
        Assert.Equal(["/pedidos", "/api/pedidos", "/", "/clientes/:id"], items.Select(item => item.Item.Path));
    }

    [Fact]
    public void Sem_o_git_lido_o_sinal_de_mudancas_fica_sem_valor_e_nao_zero()
    {
        var (_, items) = CoverageCalculator.Calculate(Map, CoveragePlan(), Outcome, null);

        Assert.All(items, item => Assert.Null(item.Changes));
    }

    [Fact]
    public void Item_de_um_arquivo_que_nao_mudou_tem_zero_mudancas_quando_o_git_foi_lido()
    {
        var (_, items) = CoverageCalculator.Calculate(Map, CoveragePlan(), Outcome, new Dictionary<string, int>());

        Assert.All(items, item => Assert.Equal(0, item.Changes));
    }

    [Fact]
    public void Plano_que_mudou_depois_da_execucao_nao_liga_o_resultado_aos_itens()
    {
        var execution = Execution(ExecutionStates.Finished, Hash, Result("home", ScenarioStates.Passed));
        var changed = Plan(new string('c', 64), Planned("home"));

        var results = CoverageCalculator.ResultsOf(execution, changed);
        var (summary, _) = CoverageCalculator.Calculate(Map, changed.Plan, results, null);

        Assert.Empty(results);
        Assert.False(CoverageCalculator.ResultsMatch(execution, changed));
        Assert.Equal((1, 0), (summary.WithScenario, summary.Covered));
    }

    [Fact]
    public void O_item_que_o_endpoint_declarado_para_escrita_percorre_tambem_conta()
    {
        var plan = new AssessmentPlan(PlanContract.Version,
        [
            new PlanScenario("novo", "Criar", [new PlanStep(StepKinds.Request, Path: "/api/pedidos", Method: "POST", Status: 201)], [new DeclaredWrite("POST", "/api/pedidos")])
        ]);
        var map = new[] { Endpoint("POST", "/api/pedidos", "api/Program.cs", 9), Endpoint("GET", "/api/pedidos", "api/Program.cs", 5) };

        var (summary, items) = CoverageCalculator.Calculate(map, plan, new Dictionary<string, string> { ["novo"] = ScenarioStates.Passed }, null);

        Assert.Equal((2, 1, 1), (summary.Total, summary.WithScenario, summary.Covered));
        Assert.Equal("POST", Assert.Single(items, item => item.Covered).Item.Method);
    }

    // ---- o relatório de 15 seções ----

    private static AssessmentRecord Assessment() => new(AssessmentContract.Version, "asm-aaaaaaaaaaaa", "proj-1", Moment, Moment, AssessmentStates.Open,
        new AssessmentEnvironment(EnvironmentKinds.Staging, "https://homolog.exemplo.test/", ["https://homolog.exemplo.test"], [], false, []),
        new AssessmentSource(GitStates.Repository, "main", "0123456789abcdef0123456789abcdef01234567", false),
        new EnvironmentCheck(Moment, true, 200, "https://homolog.exemplo.test/", [], AuthenticationHints.None, null, null), [], ["Há alterações locais sem commit."]);

    private static string[] SectionTitles(string markdown) => [.. markdown.Split('\n').Where(line => Regex.IsMatch(line, @"^## \d+\. ")).Select(line => Regex.Replace(line, @"^## \d+\. ", ""))];

    private static readonly string[] Titles =
    [
        "Resumo executivo", "Contexto e versão do plano", "Escopo e o que ficou de fora", "Ambiente", "Análise de impacto", "Cenários e resultado",
        "Esperado × observado", "Falhas classificadas", "Evidências", "Dados de teste e limpeza", "Métricas e fórmulas", "Riscos e lacunas de cobertura",
        "Limites da execução", "Recomendações", "Histórico e próximos passos"
    ];

    private static StoredSurface MapOf() => new(SurfaceContract.Version, "asm-aaaaaaaaaaaa", Moment.AddDays(-1), 3, 3, 0, new SurfaceCounts(3, 0, 0, 1, 2, 0), Map, []);

    [Fact]
    public void O_relatorio_tem_sempre_as_15_secoes_na_mesma_ordem_mesmo_sem_plano_mapa_nem_dados()
    {
        var markdown = AssessmentReportRenderer.Render(Assessment(), Execution(ExecutionStates.Finished, Hash, Result("a", ScenarioStates.Passed)), null);

        Assert.Equal(Titles, SectionTitles(markdown));
        // Sem dado, a seção diz que não há, em vez de sumir.
        Assert.Contains("o mapa de rotas desta avaliação não foi lido", markdown, StringComparison.Ordinal);
        Assert.Contains("não usou plano de dados de teste", markdown, StringComparison.Ordinal);
        Assert.Contains("não é gravada com a execução", markdown, StringComparison.Ordinal);
        Assert.Contains("Nenhuma evidência foi gravada", markdown, StringComparison.Ordinal);
        Assert.Contains("não tem versão de plano gravada", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void O_relatorio_cheio_tambem_tem_as_15_secoes_e_dado_em_cada_uma()
    {
        var plan = Plan(Hash, Planned("home", Criticalities.Critical, "A tela de entrada mudou", ["O saldo aparece na tela"]), Planned("pedidos", Criticalities.High, null, null, new PlanStep(StepKinds.Open, Path: "/pedidos")));
        var execution = Execution(ExecutionStates.Finished, Hash, Result("home", ScenarioStates.Passed), Result("pedidos", ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet)) with
        {
            Timeline = [new TimelineEvent(Moment, TimelineKinds.RunStarted)]
        };

        var markdown = AssessmentReportRenderer.Render(Assessment(), execution, plan, null, [new PlanVersion(1, Hash, Moment, [], null)], MapOf());

        Assert.Equal(Titles, SectionTitles(markdown));
        Assert.Contains("**Veredito: Reprovado.**", markdown, StringComparison.Ordinal);
        Assert.Contains("A tela de entrada mudou", markdown, StringComparison.Ordinal);
        Assert.Contains("O saldo aparece na tela", markdown, StringComparison.Ordinal);
        Assert.Contains("O Spock **não os executa**", markdown, StringComparison.Ordinal);
        Assert.Contains("Criticidade: crítica.", markdown, StringComparison.Ordinal);
        Assert.Contains("cobertura do mapa = 1 de 4 telas e endpoints (25%)", markdown, StringComparison.Ordinal);
        Assert.Contains("o mapa foi lido do código em 2026-12-11", markdown, StringComparison.Ordinal);
        Assert.Contains("| `/pedidos` | sim | falhou |", markdown, StringComparison.Ordinal);
        Assert.Contains("| GET `/api/pedidos` | não | sem resultado |", markdown, StringComparison.Ordinal);
        Assert.Contains("| 1 (a que rodou) |", markdown, StringComparison.Ordinal);
        Assert.Contains("### Linha do tempo", markdown, StringComparison.Ordinal);
        Assert.Contains("**Recomendação:**", markdown, StringComparison.Ordinal);
        Assert.Contains("2 tela(s) ou endpoint(s) do mapa não têm cenário", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void O_relatorio_imprime_o_veredito_a_regra_e_a_formula_e_o_bloqueado_nao_entra_na_taxa()
    {
        var plan = Plan(Hash, Planned("a", Criticalities.Critical), Planned("b", Criticalities.Medium));
        var execution = Execution(ExecutionStates.Finished, Hash, Result("a", ScenarioStates.Blocked, ExecutionCodes.CredentialsMissing), Result("b", ScenarioStates.Passed));

        var markdown = AssessmentReportRenderer.Render(Assessment(), execution, plan);

        // A taxa é 100% (1 ÷ 1) porque o bloqueado não entra, e mesmo assim o veredito não é "aprovado".
        Assert.Contains("**Veredito: Não conclusivo.**", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("Veredito: Aprovado", markdown, StringComparison.Ordinal);
        Assert.Contains("Taxa de aprovação: 100% (1 ÷ 1). Bloqueados: 1. Não rodados: 0.", markdown, StringComparison.Ordinal);
        Assert.Contains(PassRate.Formula, markdown, StringComparison.Ordinal);
        Assert.Contains(VerdictRules.Statements[3], markdown, StringComparison.Ordinal);
        Assert.Contains("- A: bloqueado, criticidade crítica.", markdown, StringComparison.Ordinal);
        Assert.Contains("vale média", VerdictRules.CriticalityNote, StringComparison.Ordinal);
    }

    [Fact]
    public void Sem_nenhum_cenario_na_base_da_conta_o_relatorio_diz_que_nao_ha_taxa()
    {
        var execution = Execution(ExecutionStates.Finished, Hash, Result("a", ScenarioStates.Blocked, ExecutionCodes.CredentialsMissing));

        var markdown = AssessmentReportRenderer.Render(Assessment(), execution, null);

        Assert.Contains("Taxa de aprovação: sem valor, porque nenhum cenário passou, falhou ou ficou sem conclusão.", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Plano_trocado_depois_diz_que_a_criticidade_nao_foi_conferida_e_a_cobertura_zera()
    {
        var plan = Plan(new string('d', 64), Planned("home", Criticalities.Critical));
        var execution = Execution(ExecutionStates.Finished, Hash, Result("home", ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet));

        var markdown = AssessmentReportRenderer.Render(Assessment(), execution, plan, null, null, MapOf());

        Assert.Contains("não foram conferidas para este resultado", markdown, StringComparison.Ordinal);
        Assert.Contains("**Inferência:** o plano gravado agora não é o que rodou", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("Criticidade: crítica.", markdown, StringComparison.Ordinal);
        Assert.Contains("(o plano não diz: vale média)", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void O_texto_do_plano_nos_criterios_e_na_origem_nao_vira_estrutura_do_relatorio()
    {
        var hostile = "ok\n## 99. Falsa seção\n| a | b |\n<script>x</script>";
        var plan = Plan(Hash, Planned("a", Criticalities.High, hostile, [hostile]));
        var markdown = AssessmentReportRenderer.Render(Assessment(), Execution(ExecutionStates.Finished, Hash, Result("a", ScenarioStates.Passed)), plan);

        Assert.Equal(Titles, SectionTitles(markdown));
        Assert.DoesNotContain("<script>", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("\n## 99.", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void O_esperado_e_o_observado_so_listam_o_passo_que_nao_se_cumpriu()
    {
        var steps = new[]
        {
            new StepResult(0, StepKinds.Open, StepStates.Done, null, null, 4),
            new StepResult(1, StepKinds.WaitText, StepStates.Unmet, ExecutionCodes.ExpectationNotMet, "o texto não apareceu", 900)
        };
        var plan = Plan(Hash, Planned("a", steps: [new PlanStep(StepKinds.Open, Path: "/"), new PlanStep(StepKinds.WaitText, Text: "Bem-vinda")]));
        var failed = new ScenarioResult("a", "A", ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet, "motivo", steps, [], []);

        var markdown = AssessmentReportRenderer.Render(Assessment(), Execution(ExecutionStates.Finished, Hash, failed), plan);

        Assert.Contains("| A | 2 | esperar o texto \"Bem-vinda\" | não se cumpriu: o texto não apareceu (`EXPECTATION_NOT_MET`) |", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("| A | 1 |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void O_relatorio_continua_sem_a_senha_nem_o_usuario_de_teste()
    {
        var markdown = AssessmentReportRenderer.Render(Assessment(), Execution(ExecutionStates.Finished, Hash, Result("a", ScenarioStates.Passed)), Plan(Hash, Planned("a")), null, null, MapOf());

        Assert.DoesNotContain("senha/secreta", markdown, StringComparison.Ordinal);
        Assert.Contains("A senha de teste ficou só na memória do Spock", markdown, StringComparison.Ordinal);
    }
}
