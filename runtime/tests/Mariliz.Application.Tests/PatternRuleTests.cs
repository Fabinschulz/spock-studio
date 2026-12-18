using Mariliz.Application.Harness;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Validation;
using Mariliz.Core.Plan;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Tests;

// W3-1: React e Angular recebiam a mesma regra de stack. Agora cada framework recebe os padrões da pasta Organização que valem
// para ele, uma linha por padrão, gerados do catálogo.
public class PatternRuleTests
{
    private static readonly HarnessNaming Naming = HarnessNaming.Spock;

    private static ComponentDecision Decision(ConfigurationPlan plan, string id) => Assert.Single(plan.Decisions, decision => decision.ComponentId == id);

    private static async Task<(Journey Journey, ConfigurationPlan Plan)> Planned(TempProject project)
    {
        // O instalador falso deixa a estrutura de especificação instalada, como numa máquina com o npx.
        var journey = new Journey(project, Journey.FakeInstaller(project));
        return (journey, await journey.PlanAsync());
    }

    private static async Task<TempProject> Applied(TempProject project)
    {
        var (journey, plan) = await Planned(project);
        await journey.ApplyAsync(plan);
        return project;
    }

    private static TempProject Angular()
    {
        var project = new TempProject();
        project.Write("portal/package.json", "{\"name\":\"portal\",\"dependencies\":{\"@angular/core\":\"^19.0.0\"},\"scripts\":{\"test\":\"ng test\"}}");
        return project;
    }

    private static TempProject React(string extra = "")
    {
        var project = new TempProject();
        project.Write("web/package.json", "{\"name\":\"web\",\"dependencies\":{\"react\":\"^19.0.0\"" + extra + "},\"scripts\":{\"test\":\"vitest run\"}}");
        return project;
    }

    [Fact]
    public async Task Projeto_Angular_recebe_os_padroes_Angular_e_nenhum_padrao_React()
    {
        using var project = Angular();

        var (journey, plan) = await Planned(project);

        Assert.Equal(ComponentDecisions.Enable, Decision(plan, Catalog.RulePatternsAngular).Decision);
        Assert.NotEqual(ComponentDecisions.Enable, Decision(plan, Catalog.RulePatternsReact).Decision);
        var change = Assert.Single(plan.Changes, change => change.ComponentId == Catalog.RulePatternsAngular);
        Assert.Equal(Naming.PatternRule("angular"), change.Path);
        Assert.DoesNotContain(plan.Changes, item => item.Path == Naming.PatternRule("react"));

        await journey.ApplyAsync(plan);
        var rule = project.Read(Naming.PatternRule("angular"))!;
        Assert.Contains("  - \"portal/**/*.ts\"", rule);
        Assert.Contains("  - \"portal/**/*.html\"", rule);
        Assert.Contains("- `REF-A2` ", rule);
        Assert.DoesNotContain("REF-R", rule);
        Assert.Contains("analysis of 2026-11-17", rule);
        Assert.Contains("spock_architecture_reference", rule);
    }

    [Fact]
    public async Task Projeto_React_recebe_os_padroes_React_um_por_linha_e_o_aviso_do_kit_quando_o_usa()
    {
        using var plain = await Applied(React());
        var rule = plain.Read(Naming.PatternRule("react"))!;
        Assert.Contains("  - \"web/**/*.tsx\"", rule);
        Assert.Equal(26, rule.Split('\n').Count(line => line.StartsWith("- `REF-R", StringComparison.Ordinal)));
        Assert.DoesNotContain("REF-A", rule);
        // Sem decisão e sem o kit, o projeto React que já existe recebe o kit como opção com critérios objetivos, não como imposição.
        Assert.Contains("This React project does not use `@mariliz/ui-kit`", rule);
        Assert.Contains("React 18 or 19", rule);
        Assert.DoesNotContain("Provider", rule);
        Assert.False(plain.Exists(Naming.PatternRule("angular")));
        Assert.False(plain.Exists(Naming.PatternRule("fullstack")));

        using var kit = await Applied(React(",\"@mariliz/ui-kit\":\"^0.6.1\""));
        var withKit = kit.Read(Naming.PatternRule("react"))!;
        Assert.Contains("This project already depends on `@mariliz/ui-kit`", withKit);
        Assert.Contains("`Provider`", withKit);
    }

    private const string KitDecision = """{"designSystem": {"choice": "kit", "package": "@mariliz/ui-kit", "reason": "Padrão da organização.", "requirements": ["NFR-02"]}, "accessibilityRequired": true}""";

    [Fact]
    public async Task Com_a_decisao_do_kit_a_regra_manda_usar_o_Provider_os_componentes_o_FormProvider_e_os_estados()
    {
        using var project = React();
        project.Write(".spock/arquitetura/interface.json", KitDecision);

        var rule = (await Applied(project)).Read(Naming.PatternRule("react"))!;

        Assert.Contains("The project's recorded design-system decision is `@mariliz/ui-kit`", rule);
        Assert.Contains("Wrap the app once in `Provider`", rule);
        Assert.Contains("`LinkBehavior`", rule);
        Assert.Contains("Lato", rule);
        Assert.Contains("instead of raw `<button>`, `<input>`, `<select>`, `<textarea>`, `<table>`", rule);
        Assert.Contains("`FormProvider` with `resolver={zodResolver(schema)}`", rule);
        Assert.Contains("loading, empty and error states", rule);
        Assert.Contains("`REF-R10`", rule);
        Assert.Contains("QR-UI-001 to QR-UI-004", rule);
        Assert.DoesNotContain("does not use `@mariliz/ui-kit`", rule);
    }

    private static string KitWithLayout(int resources)
    {
        string[] names = ["Vagas", "Candidatos", "Empresas", "Entrevistas", "Usuários", "Perfis", "Relatórios", "Planos", "Pagamentos"];
        var list = names.Take(resources).Select((name, index) => new Design.ResourceSignal(name, Create: true, Update: true, Delete: true, Fields: index == 0 ? 10 : 4, Filters: 2, Paginated: true, Area: index < 4 ? "Recrutamento" : "Administração")).ToList();
        var layout = Design.InterfaceLayoutAnalyzer.Analyze(new Design.InterfaceSignals(list, ["Recrutamento", "Administração"], 1, true, false, false, true, true, false, resources * 3));
        return "{\"designSystem\": {\"choice\": \"kit\", \"package\": \"@mariliz/ui-kit\", \"reason\": \"Padrão.\", \"requirements\": []}, \"accessibilityRequired\": true, \"layout\": " + layout.ToJson().ToJsonString() + "}";
    }

    [Fact]
    public async Task Com_a_analise_do_formato_gravada_a_regra_manda_seguir_a_navegacao_e_o_padrao_de_cada_recurso()
    {
        using var project = React();
        project.Write(".spock/arquitetura/interface.json", KitWithLayout(9));

        var rule = (await Applied(project)).Read(Naming.PatternRule("react"))!;

        Assert.Contains("## Interface layout (decided from the project scope)", rule);
        Assert.Contains("recorded in `.spock/arquitetura/interface.json`", rule);
        Assert.Contains("- Navigation: Side menu.", rule);
        Assert.Contains("a side menu that collapses to icons, grouped by area", rule);
        Assert.Contains("  - Vagas (`/recrutamento/vagas`): list as table", rule);
        Assert.Contains("create in its own page (route)", rule);
        Assert.Contains("`REF-R13` to `REF-R21`", rule);
        Assert.Contains("## Code structure (decided with the interface layout)", rule);
        Assert.Contains("QR-UI-005 and QR-UI-006", rule);
    }

    [Fact]
    public async Task Projeto_react_que_ja_existe_sem_nenhum_sinal_de_escopo_nao_ganha_recomendacao_inventada()
    {
        using var project = React();

        var rule = (await Applied(project)).Read(Naming.PatternRule("react"))!;

        Assert.DoesNotContain("Interface layout (decided", rule);
    }

    [Fact]
    public async Task Projeto_novo_so_planejado_recebe_o_formato_calculado_da_especificacao_com_as_perguntas_em_aberto()
    {
        using var project = new TempProject();
        project.Write(".spock/arquitetura/arquitetura.md", "# Arquitetura\n\n## Stack\n\n- **frontend**: React com Vite. Painel interno.\n");
        project.Write(".spock/arquitetura/especificacao.md", "# Especificação\n\n## Requisitos funcionais\n\n- FR-01: A pessoa lista, cria, edita e remove clientes.\n- FR-02: A pessoa lista, cria, edita e remove produtos.\n");

        var rule = (await Applied(project)).Read(Naming.PatternRule("react"))!;

        Assert.Contains("## Interface layout (decided from the project scope)", rule);
        Assert.Contains("has no recorded interface layout yet", rule);
    }

    [Fact]
    public async Task Com_outra_identidade_a_regra_a_segue_e_nao_traz_o_kit()
    {
        using var project = React();
        project.Write(".spock/arquitetura/interface.json", """{"designSystem": {"choice": "other", "identity": "Guia de marca do cliente", "reason": "O cliente exige a marca."}}""");

        var rule = (await Applied(project)).Read(Naming.PatternRule("react"))!;

        Assert.Contains("another identity: Guia de marca do cliente", rule);
        Assert.Contains("Do not add `@mariliz/ui-kit` without a new decision", rule);
        Assert.DoesNotContain("Wrap the app once in `Provider`", rule);
    }

    [Fact]
    public async Task Projeto_novo_so_planejado_sem_decisao_manda_decidir_antes_da_interface()
    {
        using var project = new TempProject();
        project.Write(".spock/arquitetura/arquitetura.md", "# Arquitetura\n\n## Stack\n\n- **frontend**: React com Vite. Painel interno.\n");

        var rule = (await Applied(project)).Read(Naming.PatternRule("react"))!;

        Assert.Contains("decide the design system first", rule);
        Assert.Contains("The Organization default for React is `@mariliz/ui-kit`", rule);
        Assert.Contains("Do not build screens in raw HTML and CSS", rule);
    }

    [Fact]
    public async Task Padroes_de_integracao_NET_so_entram_quando_o_projeto_integra()
    {
        using var plain = await Applied(TempProject.Dotnet());
        var rule = plain.Read(Naming.PatternRule("dotnet"))!;
        Assert.Contains("- `REF-N10` ", rule);
        Assert.DoesNotContain("- `REF-N1` ", rule);
        Assert.Contains("External integrations (REF-N1 to REF-N9) are left out", rule);

        using var integrated = TempProject.Dotnet();
        integrated.Write("backend/src/Hub/Hub.csproj",
            "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><PackageReference Include=\"Microsoft.Extensions.Http.Resilience\" Version=\"10.0.0\" /></ItemGroup></Project>");
        var full = (await Applied(integrated)).Read(Naming.PatternRule("dotnet"))!;
        Assert.Contains("- `REF-N1` ", full);
        Assert.DoesNotContain("are left out", full);
    }

    [Fact]
    public async Task Fullstack_e_frontend_com_backend_no_mesmo_repositorio_sem_caminho()
    {
        using var project = TempProject.Dotnet();
        project.Write("web/package.json", "{\"name\":\"web\",\"dependencies\":{\"react\":\"^19.0.0\"}}");

        var rule = (await Applied(project)).Read(Naming.PatternRule("fullstack"))!;

        Assert.StartsWith("# fullstack patterns from the Organization", rule);
        Assert.Contains("- `REF-M1` ", rule);
    }

    [Fact]
    public async Task Raiz_de_ferramentas_do_monorepo_de_frontend_nao_e_backend_mas_um_servidor_Node_e()
    {
        using var tooling = React();
        tooling.Write("package.json", "{\"name\":\"monorepo\",\"private\":true,\"scripts\":{\"lint\":\"eslint .\"}}");
        var (_, plan) = await Planned(tooling);
        Assert.NotEqual(ComponentDecisions.Enable, Decision(plan, Catalog.RulePatternsFullstack).Decision);

        using var server = React();
        server.Write("api/package.json", "{\"name\":\"api\",\"dependencies\":{\"fastify\":\"^5.0.0\"}}");
        (_, plan) = await Planned(server);
        Assert.Equal(ComponentDecisions.Enable, Decision(plan, Catalog.RulePatternsFullstack).Decision);
    }

    [Fact]
    public async Task Validacao_exige_a_regra_de_padroes_que_o_plano_gera()
    {
        using var project = Angular();
        var (journey, plan) = await Planned(project);
        var all = Journey.ApproveAll(plan);
        var without = all with { ChangeIds = all.ChangeIds.Where(id => plan.Changes.Single(change => change.Id == id).Path != Naming.PatternRule("angular")).ToList() };

        Assert.Equal("failed", Journey.Status(await journey.ApplyAsync(plan, without), EvalIds.Requirements));
    }

    [Fact]
    public async Task Excluida_no_spock_yaml_a_regra_de_padroes_nao_e_gerada()
    {
        using var project = await Applied(Angular());
        var declaration = project.Read(Naming.Declaration)!;
        project.Write(Naming.Declaration, declaration.Replace("  exclude: []", $"  exclude:\n    - {Catalog.RulePatternsAngular}"));

        var (_, plan) = await Planned(project);

        Assert.Equal(ComponentDecisions.Skip, Decision(plan, Catalog.RulePatternsAngular).Decision);
        Assert.DoesNotContain(plan.Changes, change => change.ComponentId == Catalog.RulePatternsAngular && change.Action == ChangeAction.Create);
    }
}
