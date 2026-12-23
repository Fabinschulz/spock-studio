using Mariliz.Application.Design;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// Onde fica e como se chama cada arquivo: o teste ao lado da unidade e com o nome dela, os transversais em src/test, nada solto na raiz e nada nomeado
// por rodada ou tarefa. Os casos vêm de um frontend real gerado ciclo por ciclo, com um arquivo de teste novo na raiz a cada tarefa.
public sealed class SourceLayoutTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly CodeReviewService _service;

    public SourceLayoutTests()
    {
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _project.Write("frontend/package.json", """{"name": "web", "dependencies": {"react": "19.0.0"}}""");
        _project.Write("frontend/src/main.tsx", "export {}\n");
        _project.Write("frontend/src/features/home/index.tsx", "export function HomePage() {\n  return <h1>Início</h1>\n}\n");
        _project.Git("init", "-b", "main");
        _projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        var files = new TestFilesFactory();
        _service = new CodeReviewService(engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), new FileReviewStore(_project.DataDir), new FakeClock(), files, new MemoryAudit());
        Decide();
    }

    public void Dispose() => _project.Dispose();

    private void Commit(string message)
    {
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", message);
    }

    private void Decide(DeclaredLayout? declared = null)
    {
        var resources = new[] { new ResourceSignal("Clientes", Create: true, Update: true, Delete: true, Fields: 3, Filters: 2, Paginated: true) };
        var json = InterfaceLayoutAnalyzer.Analyze(new InterfaceSignals(resources, [], 1, true, false, false, true, true, false, 3), declared).ToJson();
        _project.Write(".spock/arquitetura/interface.json", "{\"layout\": " + json.ToJsonString() + "}");
        Commit("formato e estrutura");
    }

    private void Source(string path, string content = "export {}\n") => _project.Write("frontend/src/" + path, content);

    private async Task<IReadOnlyList<ReviewFinding>> Review(params string[] rules)
    {
        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);
        return [.. review.Findings.Where(finding => rules.Contains(finding.RuleId))];
    }

    private static string[] Paths(IEnumerable<ReviewFinding> findings) => [.. findings.Select(finding => finding.Path).Order(StringComparer.Ordinal)];

    [Fact]
    public async Task Teste_solto_na_raiz_de_src_e_teste_sem_a_unidade_ao_lado_sao_apontados()
    {
        Source("shell.test.tsx");
        Source("App.test.tsx");
        Source("App.tsx");
        Source("features/clientes/telas.test.tsx");
        Source("features/clientes/index.tsx");

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);
        var findings = review.Findings.Where(finding => finding.RuleId == ReviewRules.TestMisplaced).ToList();

        Assert.Equal(["frontend/src/App.test.tsx", "frontend/src/App.tsx", "frontend/src/features/clientes/telas.test.tsx", "frontend/src/shell.test.tsx"], Paths(findings));
        Assert.Contains("solto na raiz de frontend/src/", findings.Single(item => item.Path.EndsWith("shell.test.tsx", StringComparison.Ordinal)).Description);
        Assert.Contains("frontend/src/app/", findings.Single(item => item.Path == "frontend/src/App.tsx").Description);
        Assert.Contains("Não há telas.ts nem telas.tsx ao lado", findings.Single(item => item.Path.EndsWith("telas.test.tsx", StringComparison.Ordinal)).Description);
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, Assert.Single(review.Judges, item => item.Id == JudgeIds.Interface).Verdict);
        Assert.Contains(ReviewRules.TestMisplaced, review.RulesApplied);
    }

    [Theory]
    [InlineData("refacao.test.tsx", "refacao")]
    [InlineData("redesenho.test.tsx", "redesenho")]
    [InlineData("test/ajustes-ui.test.tsx", "ajustes")]
    [InlineData("test/correção-das-telas.test.ts", "correcao")]
    [InlineData("features/clientes/app-12-login.test.tsx", "app-12")]
    [InlineData("features/clientes/redesignLista.test.tsx", "redesign")]
    [InlineData("shared/utils/hotfix-datas.ts", "hotfix")]
    public async Task Arquivo_nomeado_por_rodada_ou_tarefa_e_apontado(string path, string word)
    {
        Source(path);

        var finding = Assert.Single(await Review(ReviewRules.FileNamedAfterWork));

        Assert.Equal("frontend/src/" + path, finding.Path);
        Assert.Contains($"\"{word}\"", finding.Description);
    }

    [Fact]
    public async Task Teste_ao_lado_da_unidade_transversal_em_src_test_e_assunto_do_produto_nao_sao_apontados()
    {
        Source("app/App.tsx");
        Source("app/App.test.tsx");
        Source("env.d.ts", "/// <reference types=\"vite/client\" />\n");
        Source("test/architecture.test.ts");
        Source("test/security.test.tsx");
        Source("test/setup.ts");
        Source("shared/layout/app-layout.tsx");
        Source("shared/layout/app-layout.a11y.test.tsx");
        Source("features/estoque/ajustes/index.tsx");
        Source("features/estoque/ajustes/index.test.tsx");
        Source("features/estoque/service/ajustes-api.ts");
        Source("features/estoque/service/ajustes-api.test.ts");
        Source("features/estoque/ajuste-de-estoque.tsx");
        Source("features/estoque/ajuste-de-estoque.test.tsx");
        Source("shared/utils/sha-256.ts");
        Source("shared/utils/sha-256.test.ts");

        Assert.Empty(await Review(ReviewRules.TestMisplaced, ReviewRules.FileNamedAfterWork, ReviewRules.OversizedNewFile));
    }

    [Fact]
    public async Task Arquivo_novo_grande_demais_pede_para_dividir_as_responsabilidades()
    {
        Source("features/home/index.test.tsx", string.Concat(Enumerable.Repeat("// caso\n", SourceLayoutRules.MaxLinesPerNewFile + 1)));
        Source("features/home/use-home.ts", string.Concat(Enumerable.Repeat("// passo\n", SourceLayoutRules.MaxLinesPerNewFile)));

        var finding = Assert.Single(await Review(ReviewRules.OversizedNewFile));

        Assert.Equal("frontend/src/features/home/index.test.tsx", finding.Path);
        Assert.Contains("Divida os casos pelas unidades", finding.Description);
    }

    [Fact]
    public async Task O_que_o_projeto_ja_tinha_nao_e_cobrado_e_um_backend_com_src_tambem_nao()
    {
        Source("App.test.tsx");
        Commit("o que já existia");
        Source("App.test.tsx", "// mais um caso\n");
        _project.Write("backend/src/server.test.ts", "export {}\n");

        Assert.Empty(await Review(ReviewRules.TestMisplaced, ReviewRules.FileNamedAfterWork));
    }

    [Fact]
    public async Task No_estilo_por_tipo_o_lugar_dos_testes_continua_valendo()
    {
        Decide(new DeclaredLayout(null, null, "O projeto existente já se organiza por tipo.", [], CodeStyles.ByType));
        Source("shell.test.tsx");

        Assert.Single(await Review(ReviewRules.TestMisplaced));
    }

    [Fact]
    public void As_regras_pedem_conferencia_e_o_Harness_o_briefing_e_o_juiz_dizem_o_mesmo()
    {
        var ids = new[] { ReviewRules.TestMisplaced, ReviewRules.FileNamedAfterWork, ReviewRules.OversizedNewFile };
        Assert.Equal(["QR-UI-021", "QR-UI-022", "QR-UI-023"], ids);
        Assert.All(ids, id => Assert.Equal((JudgeIds.Interface, FindingConfidences.Heuristic), (ReviewRules.Find(id).Judge, ReviewRules.Find(id).Confidence)));

        var layout = InterfaceLayoutAnalyzer.Analyze(new InterfaceSignals([new ResourceSignal("Clientes", Create: true, Update: true, Delete: true, Fields: 3, Filters: 2, Paginated: true)], [], 1, true, false, false, true, true, false, 3));
        var resolved = new ResolvedLayout(layout, true);
        var note = InterfaceLayoutGuidance.StructureNote(resolved);
        var brief = string.Join('\n', InterfaceLayoutGuidance.TaskConstraints(resolved, "Criar a tela de clientes"));

        Assert.Contains("A test sits beside the unit it tests", note);
        Assert.Contains("`src/test/`", note);
        Assert.Contains("work round", note);
        Assert.Contains("One responsibility per component, hook and service", note);
        Assert.Contains("QR-UI-021 to QR-UI-023", note);
        Assert.Contains("REF-R27", note);
        Assert.Contains(SourceLayoutRules.PortugueseLine, brief);
        Assert.Contains("QR-UI-021 a QR-UI-023", brief);
    }

    [Fact]
    public void Um_desenho_que_registrou_o_lugar_antigo_do_teste_de_arquitetura_aponta_o_atual()
    {
        var json = InterfaceLayoutAnalyzer.Analyze(InterfaceSignals.Empty).Structure!.ToJson();
        json["architectureTest"] = "src/architecture.test.ts";

        Assert.Equal("src/test/architecture.test.ts", CodeStructure.From(json)!.ArchitectureTest);
    }

    // O nome do recurso vem do contrato (inglês) e a área vem do backlog (português): juntos davam features/catalogo/catalog.
    [Fact]
    public void Recursos_lidos_do_contrato_dao_pastas_num_idioma_so()
    {
        var layout = InterfaceLayoutAnalyzer.Analyze(new InterfaceSignals(
            [new ResourceSignal("Catalog", Area: "Catálogo", Source: SignalSources.Contract), new ResourceSignal("Orders", Source: SignalSources.Contract)],
            ["Catálogo"], 1, true, false, false, true, true, false, 6));

        var structure = layout.Structure!;

        Assert.Equal(["src/features/catalog", "src/features/orders"], structure.Features.Select(feature => feature.Path));
    }
}
