using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Network;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// T7, acessibilidade: o passo `a11y` do plano. As regras são decididas pelo motor sobre o retrato de acessibilidade da página, sem
// modelo. Aqui: as regras puras contra páginas escritas à mão com gabarito, o validador, e a execução inteira com um navegador de
// mentira (resultado por regra, evidência, relatório e redação). O retrato de verdade do navegador é medido no teste do navegador.
public sealed class AssessmentAccessibilityTests : IDisposable
{
    private const string Username = "ana.teste@exemplo.test";
    private const string Password = "Zx9-senha/secreta&de teste";

    // O que o navegador devolve, no formato do retrato de acessibilidade: a mesma página dá sempre o mesmo resultado.
    internal const string GoodPage = """
        - banner:
          - navigation "Principal":
            - link "Pedidos":
              - /url: /pedidos
        - main:
          - heading "Pedidos" [level=1]
          - heading "Filtro" [level=2]
          - textbox "Busca"
          - button "Buscar"
          - img "Logotipo"
          - dialog "Confirmar"
        """;

    internal const string BadPage = """
        - navigation:
          - link "Pedidos":
            - /url: /pedidos
          - link:
            - /url: /x
        - heading "Ruim" [level=1]
        - heading "Salto" [level=3]
        - heading [level=2]
        - button
        - button "Salvar"
        - button
        - img
        - textbox
        - textbox "E-mail"
        - combobox
        - dialog
        """;

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new();
    private readonly MemoryAudit _audit = new();
    private readonly FakeResolver _resolver = new();
    private readonly FakeBrowserDriver _driver = new();
    private readonly AssessmentSecrets _secrets;
    private readonly FileAssessmentStore _store;
    private readonly QualityAssessmentService _service;
    private readonly AssessmentExecutionService _execution;
    private readonly string _projectId;

    public AssessmentAccessibilityTests()
    {
        _secrets = new AssessmentSecrets(_clock);
        _store = new FileAssessmentStore(_project.DataDir);
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = workspace.Authorize(_project.Root).Project!.ProjectId;
        _resolver.Hosts["localhost"] = [IPAddress.Loopback];
        _service = new QualityAssessmentService(workspace, new GitRepositoryReader(new InterceptingRunner()), _store, new EnvironmentPolicy(_resolver),
            new EnvironmentChecker(new NetworkScopeGuard(_resolver), new FakeProbe(), _clock), _secrets, _clock, _audit);
        _execution = new AssessmentExecutionService(_service, _store,
            new ScenarioExecutor(_driver, new NetworkScopeGuard(_resolver), _store, _secrets, _clock),
            new RunTracker(), new FileRunStore(_project.DataDir), _secrets, _clock, _audit);
    }

    public void Dispose() => _project.Dispose();

    private static A11yRuleResult Rule(IReadOnlyList<A11yRuleResult> results, string rule) => results.Single(result => result.Rule == rule);

    private static IReadOnlyList<A11yRuleResult> All(string page, string? title = "Pedidos") => AccessibilityRules.Evaluate(page, title, A11yRules.All);

    // ---- as regras, contra páginas escritas à mão ----

    [Fact]
    public void Uma_pagina_que_atende_passa_em_todas_as_regras_e_o_que_nao_existe_nela_nao_se_aplica()
    {
        var results = All(GoodPage);

        Assert.Equal(A11yRules.All, results.Select(result => result.Rule));
        Assert.Equal(A11yStatuses.Passed, Rule(results, A11yRules.ButtonName).Status);
        Assert.Equal(A11yStatuses.Passed, Rule(results, A11yRules.MainLandmark).Status);
        Assert.Equal(A11yStatuses.Passed, Rule(results, A11yRules.DocumentTitle).Status);
        Assert.All(results, result => Assert.Equal(0, result.Violations));
        // Uma página sem botão não é aprovada na regra do botão: a regra não se aplica a ela.
        var noButtons = AccessibilityRules.Evaluate("- main:\n  - heading \"A\" [level=1]", "A", [A11yRules.ButtonName]);
        Assert.Equal(A11yStatuses.NotApplicable, Assert.Single(noButtons).Status);
    }

    [Fact]
    public void Cada_regra_acha_o_que_o_gabarito_da_pagina_ruim_manda_achar()
    {
        var results = All(BadPage, title: "");

        // regra: (verificados, violações)
        var expected = new Dictionary<string, (int Checked, int Violations)>
        {
            [A11yRules.ButtonName] = (3, 2),
            [A11yRules.LinkName] = (2, 1),
            [A11yRules.ImageAlt] = (1, 1),
            [A11yRules.FieldName] = (3, 2),
            [A11yRules.HeadingName] = (3, 1),
            [A11yRules.HeadingOrder] = (3, 1),
            [A11yRules.MainLandmark] = (1, 1),
            [A11yRules.DialogName] = (1, 1),
            [A11yRules.DocumentTitle] = (1, 1)
        };
        foreach (var (rule, (count, violations)) in expected)
        {
            var result = Rule(results, rule);
            Assert.True((count, violations, A11yStatuses.Violated) == (result.Checked, result.Violations, result.Status), $"{rule}: {result.Checked}/{result.Violations} {result.Status}");
        }
    }

    [Fact]
    public void A_ordem_dos_titulos_so_reclama_de_descida_com_salto()
    {
        string Order(string headings) => Rule(AccessibilityRules.Evaluate(headings, "t", [A11yRules.HeadingOrder]), A11yRules.HeadingOrder).Status;

        Assert.Equal(A11yStatuses.Violated, Order("- heading \"a\" [level=1]\n- heading \"b\" [level=3]"));
        Assert.Equal(A11yStatuses.Passed, Order("- heading \"a\" [level=1]\n- heading \"b\" [level=2]\n- heading \"c\" [level=3]"));
        // O primeiro título pode ser de qualquer nível, e subir de nível não tem limite.
        Assert.Equal(A11yStatuses.Passed, Order("- heading \"a\" [level=2]\n- heading \"b\" [level=3]\n- heading \"c\" [level=1]"));
        Assert.Equal(A11yStatuses.NotApplicable, Order("- main:\n  - button \"x\""));
    }

    [Fact]
    public void O_achado_diz_dentro_de_que_regiao_esta_e_so_os_primeiros_sao_listados()
    {
        var page = "- form \"Entrar\":\n" + string.Concat(Enumerable.Range(0, 14).Select(_ => "  - button\n"));

        var result = Rule(AccessibilityRules.Evaluate(page, "t", [A11yRules.ButtonName]), A11yRules.ButtonName);

        Assert.Equal(14, result.Violations);
        Assert.Equal(AccessibilityRules.MaxFindings, result.Findings.Count);
        Assert.All(result.Findings, finding => Assert.Equal("botão sem nome, dentro de form \"Entrar\"", finding));
    }

    [Fact]
    public void Linhas_de_texto_e_de_atributo_e_nomes_com_aspas_escapadas_nao_confundem_a_leitura()
    {
        const string page = """
            - main:
              - text: botão sem nome fingindo ser linha
              - link "Ver \"tudo\"":
                - /url: /tudo
              - button "Salvar" [disabled]
              - textbox "E-mail": ana@exemplo.test
              - textbox: valor sem nome
            """;

        var results = AccessibilityRules.Evaluate(page, "t", [A11yRules.ButtonName, A11yRules.LinkName, A11yRules.FieldName]);

        Assert.Equal(A11yStatuses.Passed, Rule(results, A11yRules.ButtonName).Status);
        Assert.Equal(A11yStatuses.Passed, Rule(results, A11yRules.LinkName).Status);
        // O campo sem nome com valor digitado continua sem nome: o valor não é rótulo.
        Assert.Equal((2, 1), (Rule(results, A11yRules.FieldName).Checked, Rule(results, A11yRules.FieldName).Violations));
    }

    [Fact]
    public void Escolher_uma_regra_confere_so_ela_e_a_ordem_e_sempre_a_do_catalogo()
    {
        var results = AccessibilityRules.Evaluate(BadPage, "", [A11yRules.DocumentTitle, A11yRules.ButtonName]);

        Assert.Equal([A11yRules.ButtonName, A11yRules.DocumentTitle], results.Select(result => result.Rule));
    }

    // ---- o validador ----

    private static PlanCheck Check(params PlanStep[] steps) => PlanValidator.Check(new AssessmentPlan(PlanContract.Version, [new PlanScenario("a", "A", steps)]));

    private static IReadOnlyList<string> Codes(PlanCheck check) => [.. check.Problems.Select(problem => problem.Code)];

    [Fact]
    public void O_passo_a11y_vale_como_expectativa_com_ou_sem_regra()
    {
        var open = new PlanStep(StepKinds.Open, Path: "/");

        Assert.True(Check(open, new PlanStep(StepKinds.A11y)).Accepted);
        Assert.True(Check(open, new PlanStep(StepKinds.A11y, Text: A11yRules.ButtonName)).Accepted);
        Assert.True(StepKinds.IsExpectation(StepKinds.A11y));
        Assert.Contains(StepKinds.A11y, StepKinds.All);
    }

    [Fact]
    public void O_validador_recusa_regra_desconhecida_campo_que_nao_e_do_passo_e_a11y_sem_abrir_a_pagina()
    {
        var open = new PlanStep(StepKinds.Open, Path: "/");

        Assert.Contains(PlanProblems.A11yRule, Codes(Check(open, new PlanStep(StepKinds.A11y, Text: "contraste"))));
        Assert.Contains(PlanProblems.StepUnexpected, Codes(Check(open, new PlanStep(StepKinds.A11y, Path: "/x"))));
        Assert.Contains(PlanProblems.OpenFirst, Codes(Check(new PlanStep(StepKinds.A11y))));
        // Num cenário só de API não há página para conferir.
        Assert.Contains(PlanProblems.ApiMixed, Codes(Check(new PlanStep(StepKinds.Request, Path: "/api/a", Method: "GET", Status: 200), new PlanStep(StepKinds.A11y))));
    }

    [Fact]
    public void Um_plano_sem_a11y_continua_com_o_mesmo_texto_normalizado()
    {
        var plan = new AssessmentPlan(PlanContract.Version, [new PlanScenario("a", "a", [new PlanStep(StepKinds.Open, Path: "/"), new PlanStep(StepKinds.ConsoleClean)], [])]);

        Assert.DoesNotContain("a11y", JsonSerializer.Serialize(PlanValidator.Check(plan).Plan, IntegrationJson.Options), StringComparison.Ordinal);
    }

    // ---- a execução ----

    private async Task<string> NewAssessment() =>
        (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, "http://localhost:3000", [], [], false), CancellationToken.None)).Assessment.Id;

    // Cada caminho aberto mostra a página do roteiro; o título vem do mesmo roteiro.
    private void Pages(Dictionary<string, (string Snapshot, string Title)> pages)
    {
        _driver.PageFactory = page =>
        {
            string PathOf() => new Uri(page.Steps.Last(step => step.Kind == StepKinds.Open).Url!).AbsolutePath;
            page.Snapshot = () => pages[PathOf()].Snapshot;
            page.Observe = _ => new PageObservation("http://localhost:3000" + PathOf(), pages[PathOf()].Title, []);
        };
    }

    private async Task<(string Id, ExecutionRecord Record)> RunPlan(string json)
    {
        var id = await NewAssessment();
        _service.SetCredentials(_projectId, id, Username, Password);
        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(json));
        Assert.True(submission.Accepted, string.Join("; ", submission.Problems.Select(problem => $"{problem.Code} {problem.Where} {problem.Message}")));
        var run = _execution.Start(_projectId, id, submission.Stored!.Hash, []);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        return (id, _execution.GetExecution(_projectId, id)!);
    }

    private const string TwoPages = """
        { "contract": "quality.plan.v1", "scenarios": [
          { "id": "boa", "title": "Pagina boa", "steps": [
            { "kind": "open", "path": "/boa" },
            { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Pedidos" } },
            { "kind": "a11y" } ] },
          { "id": "ruim", "title": "Pagina ruim", "steps": [
            { "kind": "open", "path": "/ruim" },
            { "kind": "a11y" } ] },
          { "id": "so-botao", "title": "So o botao", "steps": [
            { "kind": "open", "path": "/ruim" },
            { "kind": "a11y", "text": "link-name" } ] } ] }
        """;

    [Fact]
    public async Task A_pagina_boa_passa_a_ruim_falha_com_o_codigo_proprio_e_o_resultado_por_regra_fica_no_passo()
    {
        Pages(new() { ["/boa"] = (GoodPage, "Pedidos"), ["/ruim"] = (BadPage, "") });

        var (_, record) = await RunPlan(TwoPages);

        var good = record.Scenarios.Single(scenario => scenario.ScenarioId == "boa");
        var bad = record.Scenarios.Single(scenario => scenario.ScenarioId == "ruim");
        Assert.Equal(ScenarioStates.Passed, good.State);
        Assert.Equal((ScenarioStates.Failed, ExecutionCodes.A11yViolation), (bad.State, bad.Code));
        Assert.Equal(A11yRules.All.Count, good.Steps[2].Accessibility!.Count);
        Assert.Null(good.Steps[2].Code);
        var step = bad.Steps[1];
        Assert.Equal((StepStates.Unmet, ExecutionCodes.A11yViolation), (step.State, step.Code));
        Assert.Contains("button-name: 2", step.Detail, StringComparison.Ordinal);
        Assert.Equal(2, step.Accessibility!.Single(rule => rule.Rule == A11yRules.ButtonName).Violations);
        Assert.Equal(ScenarioJudge.Reason(ExecutionCodes.A11yViolation), bad.Reason);
        // Quem pediu só o link vê só o link, e a mesma página que reprovou todas as regras passa.
        var one = record.Scenarios.Single(scenario => scenario.ScenarioId == "so-botao");
        Assert.Equal((ScenarioStates.Failed, 1), (one.State, one.Steps[1].Accessibility!.Count));
        Assert.Equal(A11yRules.LinkName, one.Steps[1].Accessibility![0].Rule);
    }

    [Fact]
    public async Task A_evidencia_e_o_resultado_por_regra_no_disco_e_nao_o_retrato_da_pagina()
    {
        Pages(new() { ["/boa"] = (GoodPage, "Pedidos"), ["/ruim"] = (BadPage + "\n- text: conteudo-que-nao-e-evidencia", "") });

        var (id, record) = await RunPlan(TwoPages);

        var evidence = Assert.Single(record.Scenarios.Single(scenario => scenario.ScenarioId == "ruim").Evidence);
        Assert.Equal("a11y", evidence.Kind);
        Assert.True(_store.VerifyEvidence(_projectId, id, evidence));
        var text = File.ReadAllText(Path.Combine(_project.DataDir, "projects", _projectId, "assessments", id, evidence.File));
        Assert.Contains("button-name: violated, 3 verificado(s), 2 violação(ões)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("conteudo-que-nao-e-evidencia", text, StringComparison.Ordinal);
        Assert.DoesNotContain("/url", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_titulo_da_pagina_vem_da_observacao_fixa_e_pagina_sem_titulo_reprova()
    {
        Pages(new() { ["/boa"] = (GoodPage, ""), ["/ruim"] = (BadPage, "Tem titulo") });
        const string plan = """
            { "contract": "quality.plan.v1", "scenarios": [
              { "id": "titulo", "title": "Titulo", "steps": [
                { "kind": "open", "path": "/boa" },
                { "kind": "a11y", "text": "document-title" } ] } ] }
            """;

        var (_, record) = await RunPlan(plan);

        var step = record.Scenarios[0].Steps[1];
        Assert.Equal((StepStates.Unmet, 1), (step.State, step.Accessibility![0].Violations));
        Assert.Contains("não tem título", step.Accessibility![0].Findings[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quando_o_retrato_nao_pode_ser_lido_o_passo_fica_bloqueado_e_nao_aprovado()
    {
        _driver.PageFactory = page => page.Snapshot = () => throw new InvalidOperationException("o navegador caiu");
        const string plan = """
            { "contract": "quality.plan.v1", "scenarios": [
              { "id": "a", "title": "A", "steps": [ { "kind": "open", "path": "/" }, { "kind": "a11y" } ] } ] }
            """;

        var (_, record) = await RunPlan(plan);

        var scenario = record.Scenarios[0];
        Assert.Equal(ScenarioStates.Blocked, scenario.State);
        Assert.Equal((StepStates.Blocked, ExecutionCodes.StepError), (scenario.Steps[1].State, scenario.Steps[1].Code));
        Assert.Null(scenario.Steps[1].Accessibility);
    }

    [Fact]
    public async Task O_segredo_que_a_pagina_mostra_nao_chega_aos_achados_nem_ao_disco()
    {
        // Um botão cujo nome é a senha de teste: a violação é a regra de quem não tem nome, mas o nome aparece como achado de outra regra.
        var leaking = $"- form \"{Password}\":\n  - button\n  - heading \"x\" [level=1]";
        Pages(new() { ["/boa"] = (leaking, "t"), ["/ruim"] = (leaking, "t") });
        const string plan = """
            { "contract": "quality.plan.v1", "scenarios": [
              { "id": "vaza", "title": "Vaza", "steps": [ { "kind": "open", "path": "/boa" }, { "kind": "a11y", "text": "button-name" } ] } ] }
            """;

        var (_, record) = await RunPlan(plan);

        var everything = string.Join("\n", Directory.EnumerateFiles(_project.DataDir, "*", SearchOption.AllDirectories).Select(File.ReadAllText))
            + JsonSerializer.Serialize(record, IntegrationJson.Options);
        Assert.Contains("botão sem nome, dentro de form", everything, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, everything, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_relatorio_traz_a_tabela_por_regra_e_os_achados_e_diz_o_que_a_conferencia_nao_cobre()
    {
        Pages(new() { ["/boa"] = (GoodPage, "Pedidos"), ["/ruim"] = (BadPage, "") });
        var (id, record) = await RunPlan(TwoPages);

        var markdown = _execution.GetReport(_projectId, id)!.Markdown;

        Assert.Contains("Acessibilidade, passo 2", markdown, StringComparison.Ordinal);
        Assert.Contains("| botão com nome (`button-name`) | não atende | 3 | 2 |", markdown, StringComparison.Ordinal);
        Assert.Contains("| região principal (main) (`landmark-main`) | não atende | 1 | 1 |", markdown, StringComparison.Ordinal);
        Assert.Contains("`link-name`: link sem nome, dentro de navigation", markdown, StringComparison.Ordinal);
        Assert.Contains("conferir todas as regras de acessibilidade da página", markdown, StringComparison.Ordinal);
        Assert.Contains("Contraste, teclado, foco e idioma não foram avaliados", markdown, StringComparison.Ordinal);
        Assert.Contains("Nenhuma violação achada não quer dizer que a página é acessível", markdown, StringComparison.Ordinal);
        Assert.Contains(record.Limitations, limit => limit.Contains("Nenhuma violação achada", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Um_plano_sem_a11y_nao_ganha_o_campo_nem_o_limite_novo()
    {
        Pages(new() { ["/boa"] = (GoodPage, "Pedidos") });
        const string plan = """
            { "contract": "quality.plan.v1", "scenarios": [
              { "id": "a", "title": "A", "steps": [ { "kind": "open", "path": "/boa" }, { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Pedidos" } } ] } ] }
            """;

        var (_, record) = await RunPlan(plan);

        Assert.DoesNotContain("accessibility", JsonSerializer.Serialize(record, IntegrationJson.Options), StringComparison.Ordinal);
        Assert.DoesNotContain(record.Limitations, limit => limit.Contains("Nenhuma violação achada", StringComparison.Ordinal));
    }

    [Fact]
    public async Task O_resultado_com_acessibilidade_e_o_que_a_tela_le()
    {
        Pages(new() { ["/boa"] = (GoodPage, "Pedidos"), ["/ruim"] = (BadPage, "") });
        var (_, record) = await RunPlan(TwoPages);

        var node = new JsonObject { ["execution"] = IntegrationJson.Node(record) };
        var text = GoldenFixtures.Normalize(node, _projectId, Path.GetFileName(_project.Root)).ToJsonString();
        text = System.Text.RegularExpressions.Regex.Replace(text, "asm-[0-9a-f]{12}", "asm-000000000000");

        GoldenFixtures.Check("quality-assessment-accessibility", JsonNode.Parse(text)!);
    }
}
