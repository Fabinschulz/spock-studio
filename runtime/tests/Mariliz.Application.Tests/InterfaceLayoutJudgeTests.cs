using Mariliz.Application.Audit;
using Mariliz.Application.Design;
using Mariliz.Application.Execution;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O juiz do formato da interface compara as telas NOVAS da alteração com o padrão que o desenho decidiu para o recurso. Heurístico: pede conferência,
// nunca bloqueia sozinho, e sem a análise gravada não existe.
public sealed class InterfaceLayoutJudgeTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly CodeReviewService _service;

    public InterfaceLayoutJudgeTests()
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

    // Clientes: 3 campos (janela), Produtos: 10 campos (página), os dois com filtros e paginação.
    private void Decide()
    {
        var resources = new[]
        {
            new ResourceSignal("Clientes", Create: true, Update: true, Delete: true, Fields: 3, Filters: 2, Paginated: true),
            new ResourceSignal("Produtos", Create: true, Update: true, Delete: true, Fields: 10, Filters: 2, Paginated: true)
        };
        var layout = InterfaceLayoutAnalyzer.Analyze(new InterfaceSignals(resources, [], 1, true, false, false, true, true, false, 6));
        _project.Write(".spock/arquitetura/interface.json", "{\"layout\": " + layout.ToJson().ToJsonString() + "}");
        Commit("formato da interface");
    }

    private static IEnumerable<string> Rules(ReviewRecord review) => review.Findings.Select(finding => finding.RuleId).Distinct().Where(rule => rule is ReviewRules.UiOffDecidedPattern or ReviewRules.UiListWithoutDecidedParts);

    private const string FormPage = """
        import { FormProvider } from 'react-hook-form'

        export function CreateCustomer() {
          return (
            <main>
              <h1>Novo cliente</h1>
              <FormProvider><form><input /></form></FormProvider>
            </main>
          )
        }
        """;

    private const string DrawerForm = """
        import { Drawer } from '@mariliz/ui-kit'

        export function ProductsPage() {
          return (
            <main>
              <h1>Produtos</h1>
              <Drawer open title="Novo produto"><form><input /></form></Drawer>
            </main>
          )
        }
        """;

    private const string ListWithoutParts = """
        import { DataTable } from '@mariliz/ui-kit'

        export function CustomersPage() {
          return (
            <main>
              <h1>Clientes</h1>
              <DataTable rows={[]} columns={[]} />
            </main>
          )
        }
        """;

    private const string CompleteList = """
        import { DataTable } from '@mariliz/ui-kit'

        export function CustomersPage() {
          const [page, setPage] = useState(0)
          return (
            <main>
              <h1>Clientes</h1>
              <FilterBar onSearch={() => {}} />
              <DataTable rows={[]} columns={[]} page={page} onPageChange={setPage} />
            </main>
          )
        }
        """;

    private const string DeleteWithoutConfirmation = """
        export function CustomersPage() {
          return (
            <main>
              <h1>Clientes</h1>
              <button onClick={() => deleteCustomer(1)}>Apagar</button>
            </main>
          )
        }
        """;

    [Fact]
    public async Task Formulario_curto_criado_como_pagina_quando_o_desenho_decidiu_janela_e_apontado()
    {
        Decide();
        _project.Write("src/pages/clientes/clientes-create-page.tsx", FormPage);

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        var finding = Assert.Single(review.Findings, item => item.RuleId == ReviewRules.UiOffDecidedPattern);
        Assert.Equal("src/pages/clientes/clientes-create-page.tsx", finding.Path);
        Assert.Contains("o desenho decidiu janela", finding.Description);
        var judge = Assert.Single(review.Judges, item => item.Id == JudgeIds.Interface);
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, judge.Verdict);
        Assert.NotEqual(ReviewVerdicts.Rejected, review.Verdict);
    }

    [Fact]
    public async Task Formulario_de_recurso_decidido_como_pagina_montado_em_gaveta_e_apontado()
    {
        Decide();
        _project.Write("src/pages/produtos/produtos-page.tsx", DrawerForm);

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        var finding = Assert.Single(review.Findings, item => item.RuleId == ReviewRules.UiOffDecidedPattern);
        Assert.Contains("o desenho decidiu página própria", finding.Description);
    }

    [Fact]
    public async Task Lista_nova_sem_filtro_nem_paginacao_decididos_e_apontada_e_a_completa_passa()
    {
        Decide();
        _project.Write("src/pages/clientes/clientes-page.tsx", ListWithoutParts);
        var incomplete = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        var finding = Assert.Single(incomplete.Findings, item => item.RuleId == ReviewRules.UiListWithoutDecidedParts);
        Assert.Contains("formulário de filtros", finding.Description);
        Assert.Contains("paginação", finding.Description);

        _project.Write("src/pages/clientes/clientes-page.tsx", CompleteList);
        var complete = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);
        Assert.Empty(Rules(complete));
    }

    [Fact]
    public async Task Apagar_sem_confirmacao_e_apontado()
    {
        Decide();
        _project.Write("src/pages/clientes/clientes-page.tsx", DeleteWithoutConfirmation);

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        Assert.Contains("apaga sem pedir confirmação", Assert.Single(review.Findings, item => item.RuleId == ReviewRules.UiOffDecidedPattern).Description);
    }

    [Fact]
    public async Task Tela_de_recurso_que_o_desenho_nao_conhece_e_tela_antiga_nao_sao_cobradas()
    {
        Decide();
        _project.Write("src/pages/pedidos/pedidos-create-page.tsx", FormPage);
        _project.Write("src/pages/clientes/clientes-page.tsx", ListWithoutParts);
        Commit("telas antigas");
        _project.Write("src/pages/clientes/clientes-page.tsx", ListWithoutParts.Replace("Clientes", "Clientes ativos"));

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        Assert.Empty(Rules(review));
    }

    [Fact]
    public async Task Sem_a_analise_gravada_o_juiz_do_formato_nao_age()
    {
        _project.Write("src/pages/clientes/clientes-create-page.tsx", FormPage);
        _project.Write("src/pages/clientes/clientes-page.tsx", ListWithoutParts);

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        Assert.Empty(Rules(review));
        Assert.DoesNotContain(review.RulesApplied, rule => rule is ReviewRules.UiOffDecidedPattern or ReviewRules.UiListWithoutDecidedParts);
    }
}
