using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O juiz de interface lê o que o diff acrescenta de tela React contra a decisão de design system do projeto. Só existe com a decisão:
// sem ela, a revisão é a de sempre. Cada achado é um ponto para conferir, nunca um defeito provado, e o juiz nunca bloqueia sozinho.
public sealed class InterfaceJudgeTests : IDisposable
{
    private const string KitDecision = """{"designSystem": {"choice": "kit", "package": "@mariliz/ui-kit", "reason": "Padrão.", "requirements": ["NFR-02"], "theme": {"proposal": "kit", "mode": "system", "density": "comfortable", "chosenBy": "pessoa"}}, "accessibilityRequired": true}""";
    private const string OtherDecision = """{"designSystem": {"choice": "other", "identity": "Guia de marca", "reason": "x", "requirements": ["NFR-02"]}, "accessibilityRequired": true}""";

    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly CodeReviewService _service;

    public InterfaceJudgeTests()
    {
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _project.Write("package.json", """{"name": "web", "dependencies": {"react": "19.0.0"}}""");
        _project.Git("init", "-b", "main");
        Commit("inicio");
        _projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        var files = new TestFilesFactory();
        _service = new CodeReviewService(engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), new FileReviewStore(_project.DataDir), new FakeClock(), files, new MemoryAudit());
    }

    public void Dispose() => _project.Dispose();

    private void Commit(string message)
    {
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", message);
    }

    private void Decide(string json)
    {
        _project.Write(".spock/arquitetura/interface.json", json);
        Commit("decisao de design system");
    }

    private const string RawScreen = """
        export function Orders() {
          return (
            <main>
              <h1>Pedidos</h1>
              <table><tbody /></table>
              <button onClick={() => {}}>Atualizar</button>
            </main>
          )
        }
        """;

    private const string KitScreen = """
        import { Button } from '@mariliz/ui-kit'

        export function Orders() {
          return (
            <main>
              <h1>Pedidos</h1>
              <Button variant="contained">Atualizar</Button>
            </main>
          )
        }
        """;

    private const string MainWithoutProvider = """
        import { createRoot } from 'react-dom/client'
        import { Orders } from './screens/Orders'

        createRoot(document.getElementById('root')!).render(<Orders />)
        """;

    private const string MainWithProvider = """
        import { Provider } from '@mariliz/ui-kit'
        import { createRoot } from 'react-dom/client'
        import { Orders } from './screens/Orders'

        createRoot(document.getElementById('root')!).render(<Provider theme={theme}><Orders /></Provider>)
        """;

    private const string AxeTest = """
        import { axe } from 'axe-core'
        import { it } from 'vitest'

        it('não tem violações de acessibilidade', async () => { await axe.run(document.body) })
        """;

    private static IEnumerable<string> Rules(ReviewRecord review) => review.Findings.Select(finding => finding.RuleId).Distinct().Where(rule => rule.StartsWith("QR-UI-", StringComparison.Ordinal));

    [Fact]
    public async Task Tela_nova_com_html_cru_sem_provider_e_sem_teste_de_acessibilidade_e_apontada_pelo_juiz_de_interface()
    {
        Decide(KitDecision);
        _project.Write("src/screens/Orders.tsx", RawScreen);
        _project.Write("src/main.tsx", MainWithoutProvider);

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        string[] expected = [ReviewRules.UiKitNotUsed, ReviewRules.RawHtmlElement, ReviewRules.UiWithoutProvider, ReviewRules.UiWithoutAccessibilityTest];
        Assert.Equal(expected.Order(), Rules(review).Order());
        var raw = review.Findings.Where(finding => finding.RuleId == ReviewRules.RawHtmlElement).ToList();
        Assert.Equal([5, 6], raw.Select(finding => finding.StartLine!.Value).Order());
        Assert.All(raw, finding => Assert.Equal("src/screens/Orders.tsx", finding.Path));
        var provider = Assert.Single(review.Findings, finding => finding.RuleId == ReviewRules.UiWithoutProvider);
        Assert.Equal("src/main.tsx", provider.Path);
        Assert.Equal(4, provider.StartLine);

        var judge = Assert.Single(review.Judges, item => item.Id == JudgeIds.Interface);
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, judge.Verdict);
        Assert.NotEqual(ReviewVerdicts.Rejected, review.Verdict);
        Assert.Contains(ReviewRules.RawHtmlElement, review.RulesApplied);
    }

    [Fact]
    public async Task Tela_com_o_kit_o_provider_e_o_teste_de_acessibilidade_passa_limpa()
    {
        Decide(KitDecision);
        _project.Write("src/screens/Orders.tsx", KitScreen);
        _project.Write("src/screens/Orders.test.tsx", AxeTest);
        _project.Write("src/main.tsx", MainWithProvider);

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        Assert.Empty(Rules(review));
        Assert.Equal(ReviewVerdicts.Approved, Assert.Single(review.Judges, item => item.Id == JudgeIds.Interface).Verdict);
    }

    [Fact]
    public async Task Sem_a_decisao_de_design_system_o_juiz_nao_aparece_e_a_revisao_e_a_de_sempre()
    {
        _project.Write("src/screens/Orders.tsx", RawScreen);
        _project.Write("src/main.tsx", MainWithoutProvider);

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        Assert.Empty(Rules(review));
        Assert.DoesNotContain(review.Judges, judge => judge.Id == JudgeIds.Interface);
        Assert.DoesNotContain(review.RulesApplied, rule => rule.StartsWith("QR-UI-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Com_outra_identidade_so_a_lacuna_de_teste_de_acessibilidade_vale()
    {
        Decide(OtherDecision);
        _project.Write("src/screens/Orders.tsx", RawScreen);

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        Assert.Equal(ReviewRules.UiWithoutAccessibilityTest, Assert.Single(Rules(review)));
        Assert.Contains("requisito não funcional de acessibilidade", review.Findings.Single(finding => finding.RuleId == ReviewRules.UiWithoutAccessibilityTest).Description);
    }

    [Fact]
    public async Task Elemento_cru_em_comentario_ou_em_teste_nao_e_apontado_e_tela_alterada_nao_pede_o_kit_de_novo()
    {
        Decide(KitDecision);
        _project.Write("src/screens/Old.tsx", KitScreen);
        Commit("tela antiga");
        _project.Write("src/screens/Old.tsx", KitScreen.Replace("<h1>Pedidos</h1>", "{/* era <button> */}\n      <h1>Pedidos</h1>\n      <p>Novo</p>"));
        _project.Write("src/screens/Old.test.tsx", AxeTest + "\n// <button> cru\n");

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        Assert.Empty(Rules(review));
    }

    // O esqueleto do Spock cria App.tsx (só rotas) e o link-behavior (só um componente): nenhum dos dois é tela, e o juiz não pode apontá-los.
    [Fact]
    public async Task Arquivo_novo_so_com_componentes_e_tipos_genericos_nao_e_tela_sem_o_kit()
    {
        Decide(KitDecision);
        _project.Write("src/App.tsx", "import { lazy } from 'react'\nimport { Route, Routes } from 'react-router-dom'\nimport { RouteBoundary } from '@/shared/ui/feedback/route-boundary'\n\nconst HomePage = lazy(() => import('@/pages/home/home-page').then((module) => ({ default: module.HomePage })))\n\nexport default function App() {\n  return (\n    <RouteBoundary routeKey=\"/\">\n      <Routes>\n        <Route path=\"/\" element={<HomePage />} />\n      </Routes>\n    </RouteBoundary>\n  )\n}\n");
        _project.Write("src/state.tsx", "import { useState } from 'react'\n\nexport const useName = () => useState<string | null>(null)\n");
        _project.Write("src/pages/home/home-page.test.tsx", AxeTest);

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        Assert.Empty(Rules(review));
    }
}
