using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O juiz de dependências entre componentes lendo o impacto do motor: roda quando o mapa do índice responde e há arquivo alterado, e quando não roda diz a causa observada.
public class DependencyJudgeTests
{
    // O mapa falso responde ao reach com as mesmas regras do motor, sobre as relações de Dependents.
    private static FakeMap Map(params (string Path, (string Path, string Kind)[] Dependents, bool Cut)[] entries)
    {
        var map = new FakeMap();
        foreach (var (path, dependents, cut) in entries) map.Dependents[path] = ([.. dependents], cut);
        return map;
    }

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public string ProjectId { get; }
        private readonly LocalEngine _engine;

        public Setup()
        {
            _engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            Project.Write("src/frete.js", "export const calcular = (v) => v * 2;\n");
            Project.Write("src/pedido.js", "import { calcular } from './frete';\nexport const total = (v) => calcular(v) + 1;\n");
            Project.Git("init", "-b", "main");
            Project.Git("add", "-A");
            Project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
            ProjectId = _engine.Workspace.Authorize(Project.Root).Project!.ProjectId;
        }

        public CodeReviewService Review(IKnowledgeSearchRuntime? index)
        {
            var files = new TestFilesFactory();
            return new CodeReviewService(_engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), new FileReviewStore(Project.DataDir),
                new FakeClock(), files, new MemoryAudit(), structure: index is null ? null : new ProjectStructureMap(index, Project.DataDir));
        }

        public void ChangeFrete() => Project.Write("src/frete.js", "export const calcular = (v) => v * 3;\n");

        public void Dispose() => Project.Dispose();
    }

    private static JudgeResult Dependency(ReviewRecord review) => review.Judges.Single(judge => judge.Id == JudgeIds.Dependency);

    [ToolFact("git")]
    public async Task Com_dependente_fora_da_alteracao_o_juiz_roda_e_pede_conferencia_sem_reprovar()
    {
        using var s = new Setup();
        s.ChangeFrete();
        var index = Map(("src/frete.js", [("src/pedido.js", "imports")], false));

        var review = await s.Review(index).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);

        var judge = Dependency(review);
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, judge.Verdict);
        Assert.Contains("src/pedido.js", judge.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("Q5", judge.Reason, StringComparison.Ordinal);
        Assert.NotEqual(ReviewVerdicts.Rejected, review.Verdict);
    }

    [ToolFact("git")]
    public async Task Sem_dependente_fora_da_alteracao_o_juiz_aprova_e_teste_dependente_nao_conta()
    {
        using var s = new Setup();
        s.ChangeFrete();
        var index = Map(("src/frete.js", [("tests/frete.test.js", "tests")], false));

        var review = await s.Review(index).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);

        Assert.Equal(ReviewVerdicts.Approved, Dependency(review).Verdict);
        Assert.Contains(review.Limitations, text => text.Contains("juiz de dependências lê o mapa", StringComparison.Ordinal));
    }

    [ToolFact("git")]
    public async Task Dependente_que_a_propria_alteracao_tambem_mexe_nao_pede_conferencia()
    {
        using var s = new Setup();
        s.ChangeFrete();
        s.Project.Write("src/pedido.js", "import { calcular } from './frete';\nexport const total = (v) => calcular(v) + 2;\n");
        var index = Map(("src/frete.js", [("src/pedido.js", "imports")], false), ("src/pedido.js", [], false));

        var review = await s.Review(index).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);

        Assert.Equal(ReviewVerdicts.Approved, Dependency(review).Verdict);
    }

    [ToolFact("git")]
    public async Task Sem_mapa_na_sessao_o_motivo_e_o_de_nao_haver_mapa()
    {
        using var s = new Setup();
        s.ChangeFrete();

        var review = await s.Review(null).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);

        Assert.Equal((ReviewVerdicts.NotRun, DependencyImpact.NotRunReasons.NoMapInSession), (Dependency(review).Verdict, Dependency(review).Reason));
    }

    [ToolFact("git")]
    public async Task Indice_ausente_ou_runtime_fora_do_ar_diz_que_o_mapa_nao_respondeu()
    {
        using var s = new Setup();
        s.ChangeFrete();

        var notIndexed = await s.Review(new FakeReachEngine { Indexed = false }).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);
        var down = await s.Review(new FakeReachEngine { Fails = new EngineException("RUNTIME_DOWN", "fora do ar") }).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);
        var outOfContract = await s.Review(new FakeReachEngine { RawGraph = new JsonObject { ["reach"] = new JsonObject { ["depth"] = 2 } } }).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);

        foreach (var review in new[] { notIndexed, down, outOfContract })
        {
            Assert.Equal((ReviewVerdicts.NotRun, DependencyImpact.NotRunReasons.MapUnavailable), (Dependency(review).Verdict, Dependency(review).Reason));
            Assert.Contains(review.Limitations, text => text.Contains("juiz de dependências não rodou", StringComparison.Ordinal));
        }
    }

    [ToolFact("git")]
    public async Task Sem_arquivo_alterado_o_motivo_e_nao_haver_o_que_procurar_e_o_mapa_nem_e_consultado()
    {
        using var s = new Setup();
        var index = new FakeReachEngine();

        var review = await s.Review(index).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);

        Assert.Equal((ReviewVerdicts.NotRun, DependencyImpact.NotRunReasons.NothingToLook), (Dependency(review).Verdict, Dependency(review).Reason));
        Assert.Empty(index.Requests);
    }

    [ToolFact("git")]
    public async Task Na_revisao_de_commit_o_juiz_roda_com_os_arquivos_do_commit_e_diz_que_o_indice_e_da_pasta_de_hoje()
    {
        using var s = new Setup();
        s.ChangeFrete();
        s.Project.Git("add", "-A");
        s.Project.Git("-c", "commit.gpgsign=false", "commit", "-m", "muda frete");
        var index = Map(("src/frete.js", [("src/pedido.js", "imports")], false));

        var review = await s.Review(index).ReviewCommitAsync(s.ProjectId, "HEAD", ReviewOptions.Default, CancellationToken.None);

        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, Dependency(review).Verdict);
        Assert.Contains("src/pedido.js", Dependency(review).Reason, StringComparison.Ordinal);
        Assert.Contains(DependencyImpact.CommitNote, review.Limitations);
        Assert.Equal(ReviewImpactStates.Read, review.Impact!.State);
        Assert.Single(index.Reaches);
    }

    [ToolFact("git")]
    public async Task A_revisao_grava_o_resumo_do_impacto_com_o_teste_direto_de_cada_dependente()
    {
        using var s = new Setup();
        s.Project.Write("src/relatorio.js", "import { calcular } from './frete';\nexport const r = calcular(1);\n");
        s.Project.Write("src/pedido.test.js", "import { total } from './pedido';\ntotal(1);\n");
        s.Project.Git("add", "-A");
        s.Project.Git("-c", "commit.gpgsign=false", "commit", "-m", "relatorio e teste");
        s.ChangeFrete();
        var index = Map(("src/frete.js", [("src/pedido.js", "imports"), ("src/relatorio.js", "uses")], false), ("src/pedido.js", [("src/pedido.test.js", "tests")], false));

        var review = await s.Review(index).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);

        var impact = review.Impact!;
        Assert.Equal(ReviewImpactStates.Read, impact.State);
        Assert.Equal(["src/pedido.js", "src/relatorio.js"], impact.Dependents.Select(item => item.Path));
        Assert.Equal([DependentTestStates.Direct, DependentTestStates.None], impact.Dependents.Select(item => item.Test));
        Assert.Equal(1, impact.WithoutTest);
        Assert.Equal(["src/relatorio.js"], impact.WithoutTestPaths);
        Assert.NotEmpty(impact.BlindSpots);
        Assert.Contains("Sem teste direto no mapa: src/relatorio.js", Dependency(review).Reason, StringComparison.Ordinal);
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, Dependency(review).Verdict);
    }

    [ToolFact("git")]
    public async Task Sem_mapa_o_resumo_diz_que_nao_foi_lido_e_o_ponto_cego_e_o_motivo()
    {
        using var s = new Setup();
        s.ChangeFrete();

        var review = await s.Review(null).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);

        var impact = review.Impact!;
        Assert.Equal((ReviewImpactStates.NotRun, DependencyImpact.NotRunReasons.NoMapInSession), (impact.State, impact.Reason));
        Assert.Equal(BlindSpotKinds.NotIndexed, Assert.Single(impact.BlindSpots).Kind);
        Assert.Empty(impact.Dependents);
    }

    [ToolFact("git")]
    public async Task O_juiz_pergunta_uma_vez_ao_motor_com_dois_saltos_e_diz_distancia_e_forca_de_quem_depende_de_forma_indireta()
    {
        using var s = new Setup();
        s.Project.Write("src/relatorio.js", "import { total } from './pedido';\nexport const r = total(1);\n");
        s.Project.Git("add", "-A");
        s.Project.Git("-c", "commit.gpgsign=false", "commit", "-m", "relatorio");
        s.ChangeFrete();
        var map = Map(("src/frete.js", [("src/pedido.js", "imports")], false), ("src/pedido.js", [("src/relatorio.js", "uses")], false));
        map.Confidence[("src/pedido.js", "src/relatorio.js")] = MapConfidence.Inferred;

        var review = await s.Review(map).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);

        var options = Assert.Single(map.Reaches);
        Assert.Equal(2, options["depth"]!.GetValue<int>());
        var judge = Dependency(review);
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, judge.Verdict);
        Assert.Contains("src/pedido.js, src/relatorio.js", judge.Reason, StringComparison.Ordinal);
        Assert.Contains("1 a 1 salto (1 strong); 1 a 2 saltos (1 probable)", judge.Reason, StringComparison.Ordinal);
        Assert.Contains(review.Limitations, text => text.StartsWith("Pontos cegos do mapa neste diff:", StringComparison.Ordinal));
    }

    [ToolFact("git")]
    public async Task O_corte_dos_tetos_do_motor_vira_ressalva_da_revisao_e_o_juiz_continua_sem_reprovar()
    {
        using var s = new Setup();
        var map = Map(("src/frete.js", [.. Enumerable.Range(0, 130).Select(n => ($"src/muitos/usa{n:000}.js", "uses"))], false));
        foreach (var n in Enumerable.Range(0, 130)) s.Project.Write($"src/muitos/usa{n:000}.js", "// usa\n");
        // Arquivo novo sem commit entraria na própria alteração e deixaria de ser dependente de fora.
        s.Project.Git("add", "-A");
        s.Project.Git("-c", "commit.gpgsign=false", "commit", "-m", "dependentes");
        s.ChangeFrete();

        var review = await s.Review(map).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);

        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, Dependency(review).Verdict);
        Assert.Contains("o mapa cortou a lista de algum deles", Dependency(review).Reason, StringComparison.Ordinal);
        Assert.Contains(review.Limitations, text => text.Contains("viu 30 arquivo(s) a mais", StringComparison.Ordinal));
        Assert.NotEqual(ReviewVerdicts.Rejected, review.Verdict);
    }
}
