using Mariliz.Application.Analysis;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// De ponta a ponta, com o Python de verdade: o índice é montado pelo motor, a análise de arquitetura lê o grafo dele, grava o relatório e o lê de volta.
public sealed class ArchitectureFromIndexEndToEndTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private readonly TempProject _project = new();
    private readonly LoopbackAiRuntime _runtime = new();
    private readonly LocalEngine _engine;
    private readonly string _projectId;

    public ArchitectureFromIndexEndToEndTests()
    {
        _engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        Csproj("Svc.Domain/Svc.Domain.csproj");
        Csproj("Svc.Application/Svc.Application.csproj", "<ProjectReference Include=\"..\\Svc.Domain\\Svc.Domain.csproj\" />");
        Csproj("Svc.Infrastructure/Svc.Infrastructure.csproj", "<ProjectReference Include=\"..\\Svc.Application\\Svc.Application.csproj\" />");
        _project.Write("Svc.Domain/Pedido.cs", "using Svc.Application;\n\nnamespace Svc.Domain;\n\npublic class Pedido\n{\n    public PedidoServico Servico { get; set; } = new();\n}\n");
        _project.Write("Svc.Application/PedidoServico.cs", "using Svc.Domain;\n\nnamespace Svc.Application;\n\npublic class PedidoServico\n{\n    public Pedido? Atual { get; set; }\n}\n");
        _project.Write("Svc.Infrastructure/PedidoRepo.cs", "using Svc.Application;\n\nnamespace Svc.Infrastructure;\n\npublic class PedidoRepo\n{\n    public PedidoServico? Servico { get; set; }\n}\n");

        _project.Write("web/package.json", """{ "name": "web", "dependencies": { "react": "19.0.0" } }""");
        _project.Write("web/src/features/vagas/index.ts", "import { cartao } from '../candidaturas/detail/card';\nexport const vagas = cartao;\n");
        _project.Write("web/src/features/candidaturas/index.ts", "import { vagas } from '../vagas';\nexport const candidaturas = vagas;\n");
        _project.Write("web/src/features/candidaturas/detail/card.ts", "export const cartao = 1;\n");
        _project.Write("web/src/shared/ui.ts", "import { vagas } from '../features/vagas';\nexport const ui = vagas;\n");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        _projectId = _engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
    }

    public void Dispose()
    {
        _runtime.ShutdownAsync().GetAwaiter().GetResult();
        _project.Dispose();
    }

    private void Csproj(string path, string items = "") => _project.Write(path, $"<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>{items}</ItemGroup></Project>");

    private Task Index() => new KnowledgeRefreshService(_engine.Workspace, new KnowledgeFeed(_engine.Files), _runtime, _runtime, new FileKnowledgeRefreshStore(_project.DataDir),
        _project.DataDir, new FakeClock { UtcNow = Now }).RefreshAsync(_projectId, CancellationToken.None);

    private Task<ArchitectureReportResult> Get() =>
        new ArchitectureReportService(new ProjectStructureMap(_runtime, _project.DataDir), new FileArchitectureReportStore(_project.DataDir), new FakeClock { UtcNow = Now })
            .GetAsync(_projectId, new TestFilesFactory().Open(_project.Root), CancellationToken.None);

    [ToolFact("git")]
    public async Task Sem_indice_o_relatorio_sai_pelo_caminho_sem_mapa_e_nada_e_gravado()
    {
        var result = await Get();

        Assert.Equal((ArchitectureSources.Fallback, ArchitectureReportOrigins.Fallback), (result.Report.Provenance.Source, result.Origin));
        Assert.Equal(ArchitectureFallbackReasons.NoMap, result.Report.Provenance.FallbackReason);
        Assert.False(Directory.Exists(Path.Combine(_project.DataDir, "projects", _projectId, "architecture")));
    }

    [ToolFact("git")]
    public async Task Com_o_indice_real_o_relatorio_traz_classe_linhas_e_ciclos_e_e_lido_do_disco_na_segunda_vez()
    {
        await Index();

        var first = await Get();
        var second = await Get();

        var report = first.Report;
        Assert.Equal((ArchitectureSources.Index, ArchitectureReportOrigins.Computed), (report.Provenance.Source, first.Origin));
        Assert.NotNull(report.Provenance.GraphRevision);
        Assert.NotEmpty(report.Provenance.BlindSpots);
        Assert.NotEmpty(report.Provenance.Limitations);

        // Domínio depende de aplicação só pelo código: a violação vem do mapa, com a classe da aresta e a linha onde ela aparece.
        var direction = Assert.Single(report.Findings, finding => finding.Code == ArchitectureFindingCodes.DependencyDirection && finding.Title.StartsWith("Svc.Domain ", StringComparison.Ordinal));
        Assert.Contains(direction.Confidence, new[] { MapConfidence.Extracted, MapConfidence.Inferred });
        Assert.Contains("linha", direction.Evidence[0].Detail);

        // Aplicação e domínio se referenciam pelo código: o ciclo é do motor.
        Assert.Contains(report.Provenance.Cycles, cycle => cycle.Scope == ArchitectureCycleScopes.DotnetProjects && cycle.Nodes.Contains("Svc.Domain") && cycle.Nodes.Contains("Svc.Application"));

        // O frontend: vagas usa o interior de candidaturas, candidaturas usa a entrada de vagas (ciclo) e shared usa a feature vagas.
        Assert.Contains(report.Findings, finding => finding.Code == ArchitectureFindingCodes.FeatureCrossImport && finding.Title.Contains("vagas importa o interior da feature candidaturas", StringComparison.Ordinal));
        Assert.Contains(report.Findings, finding => finding.Code == ArchitectureFindingCodes.SharedImportsFeature);
        Assert.Contains(report.Provenance.Cycles, cycle => cycle.Scope == ArchitectureCycleScopes.Features);

        Assert.Equal(ArchitectureReportOrigins.Persisted, second.Origin);
        Assert.Equal(report.Findings.Count, second.Report.Findings.Count);
        Assert.Equal(report.Provenance.GraphRevision, second.Report.Provenance.GraphRevision);
    }

    [ToolFact("git")]
    public async Task Indexar_de_novo_muda_a_revisao_e_o_relatorio_e_recalculado()
    {
        await Index();
        var first = await Get();

        _project.Write("Svc.Domain/Pedido.cs", "namespace Svc.Domain;\n\npublic class Pedido\n{\n}\n");
        await Index();
        var after = await Get();

        Assert.Equal(ArchitectureReportOrigins.Computed, after.Origin);
        Assert.NotEqual(first.Report.Provenance.GraphRevision, after.Report.Provenance.GraphRevision);
        Assert.DoesNotContain(after.Report.Findings, finding => finding.Code == ArchitectureFindingCodes.DependencyDirection && finding.Title.StartsWith("Svc.Domain ", StringComparison.Ordinal));
    }
}
