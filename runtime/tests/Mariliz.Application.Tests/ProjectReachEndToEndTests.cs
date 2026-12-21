using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Quality;
using Mariliz.Application.Workflows;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// De ponta a ponta, com o Python de verdade: o cliente pergunta ao motor que montou o índice e lê o que ele devolve, sem fixture entre os dois.
public class ProjectReachEndToEndTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private const string Frete = "export function calcular(valor) {\n  return valor * 2;\n}\n";
    private const string Pedido = "import { calcular } from './frete';\n\nexport const total = (valor) => calcular(valor) + 1;\n";
    private const string Fatura = "import { total } from './pedido';\n\nexport const fatura = (valor) => total(valor);\n";

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public LoopbackAiRuntime Runtime { get; } = new();
        public string ProjectId { get; }
        private readonly LocalEngine _engine;

        public Setup()
        {
            _engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            Project.Write("src/frete.js", Frete);
            Project.Write("src/pedido.js", Pedido);
            Project.Write("src/fatura.js", Fatura);
            Project.Write("tests/frete.test.js", "import { calcular } from '../src/frete';\ntest('dobra', () => calcular(2));\n");
            Project.Git("init", "-b", "main");
            Project.Git("add", "-A");
            Project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
            ProjectId = _engine.Workspace.Authorize(Project.Root).Project!.ProjectId;
        }

        public Task Index() => new KnowledgeRefreshService(_engine.Workspace, new KnowledgeFeed(_engine.Files), Runtime, Runtime, new FileKnowledgeRefreshStore(Project.DataDir),
            Project.DataDir, new FakeClock { UtcNow = Now }).RefreshAsync(ProjectId, CancellationToken.None);

        public Task<ReachResult?> Reach(ReachQuery? query = null, string? root = null, params string[] seeds) =>
            new ProjectStructureMap(Runtime, Project.DataDir).ReachAsync(ProjectId, seeds.Length > 0 ? seeds : ["src/frete.js"], CancellationToken.None, query, root);

        public void Dispose()
        {
            Runtime.ShutdownAsync().GetAwaiter().GetResult();
            Project.Dispose();
        }
    }

    [ToolFact("git")]
    public async Task O_motor_real_responde_ao_cliente_com_a_travessia_a_forca_e_os_pontos_cegos()
    {
        using var s = new Setup();
        await s.Index();

        var result = await s.Reach(new ReachQuery(Depth: 3), root: s.Project.Root);

        Assert.NotNull(result);
        Assert.Equal(3, result.Depth);
        Assert.Equal([new ReachSeed("src/frete.js", ReachSeedStates.Read)], result.Seeds);
        var byFile = result.Affected.ToDictionary(item => item.File);
        Assert.Equal(["src/fatura.js", "src/pedido.js", "tests/frete.test.js"], byFile.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(1, byFile["src/pedido.js"].Distance);
        Assert.Equal(2, byFile["src/fatura.js"].Distance);
        Assert.Equal(["src/frete.js", "src/pedido.js", "src/fatura.js"], byFile["src/fatura.js"].Path);
        Assert.All(result.Affected, item => Assert.Contains(item.Strength, ImpactStrength.All));
        Assert.All(result.Affected.Where(item => item.Distance == 1), item => Assert.NotEmpty(item.Evidence));
        Assert.Equal(MapKinds.Tests, byFile["tests/frete.test.js"].Kind);
        Assert.Equal(0, result.Cut.Omitted);
        Assert.NotEmpty(result.BlindSpots);
        Assert.Contains(result.BlindSpots, spot => spot.Kind == BlindSpotKinds.Approximation);
        Assert.NotEmpty(result.Limitations);
        Assert.True(result.Stale.Checked);
        Assert.Empty(result.Stale.Files);
    }

    [ToolFact("git")]
    public async Task A_profundidade_um_e_os_dependentes_diretos_de_hoje()
    {
        using var s = new Setup();
        await s.Index();
        var direct = await new ProjectStructureMap(s.Runtime, s.Project.DataDir).DependentsAsync(s.ProjectId, ["src/frete.js"], CancellationToken.None);

        var result = await s.Reach(new ReachQuery(Depth: 1));

        Assert.NotNull(result);
        Assert.Equal(direct!["src/frete.js"].Items.Select(item => item.Path).Order(StringComparer.Ordinal), result.Affected.Select(item => item.File).Order(StringComparer.Ordinal));
        Assert.False(result.Stale.Checked);
    }

    [ToolFact("git")]
    public async Task Arquivo_que_mudou_depois_da_indexacao_aparece_em_stale_e_sem_indice_o_resultado_e_nulo()
    {
        using var s = new Setup();
        Assert.Null(await s.Reach());

        await s.Index();
        s.Project.Write("src/frete.js", Frete.Replace("valor * 2", "valor * 3"));
        var result = await s.Reach(root: s.Project.Root);

        Assert.NotNull(result);
        Assert.True(result.Stale.Checked);
        Assert.NotEmpty(result.BlindSpots);
    }
}
