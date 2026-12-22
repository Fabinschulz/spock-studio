using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Context;
using Mariliz.Application.Integrations;
using Mariliz.Application.Tests.Support;
using static Mariliz.Application.Tests.Support.BoundarySamples;

namespace Mariliz.Application.Tests;

// A análise de arquitetura sobre o mapa do índice: o motor é falso e responde o grafo de módulos e o de pastas; o disco do relatório é em memória.
public sealed class ArchitectureFromMapTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private const string ProjectId = "p-aaaaaaaaaaaa";
    private const string Domain = "Svc.Domain/Svc.Domain.csproj";
    private const string Application = "Svc.Application/Svc.Application.csproj";
    private const string Infrastructure = "Svc.Infrastructure/Svc.Infrastructure.csproj";
    private const string FeaturesFolder = "web/src/features";

    private readonly TempProject _project = new();
    private readonly FakeBoundariesEngine _engine = new();
    private readonly MemoryArchitectureReportStore _store = new();

    public void Dispose() => _project.Dispose();

    private ArchitectureReportService Service() => new(new ProjectStructureMap(_engine, "C:/dados"), _store, new FakeClock { UtcNow = Now });

    private async Task<ArchitectureReportResult> Get() => await Service().GetAsync(ProjectId, new TestFilesFactory().Open(_project.Root), CancellationToken.None);

    private static ArchitectureFinding Finding(ArchitectureReport report, string code) => Assert.Single(report.Findings, finding => finding.Code == code);

    private void Csproj(string path, string items = "") => _project.Write(path, $"<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>{items}</ItemGroup></Project>");

    private static string Reference(string include) => $"<ProjectReference Include=\"{include}\" />";

    private void Dotnet(bool applicationReferencesInfrastructure = false)
    {
        Csproj(Domain);
        Csproj(Application, Reference(@"..\Svc.Domain\Svc.Domain.csproj") + (applicationReferencesInfrastructure ? Reference(@"..\Svc.Infrastructure\Svc.Infrastructure.csproj") : ""));
        Csproj(Infrastructure, Reference(@"..\Svc.Application\Svc.Application.csproj"));
        _engine.Modules = Graph("modules",
            Items(Unit("Svc.Domain", Domain), Unit("Svc.Application", Application), Unit("Svc.Infrastructure", Infrastructure)));
    }

    private void Web()
    {
        _project.Write("web/package.json", """{ "name": "web", "dependencies": { "react": "19.0.0" } }""");
        foreach (var file in new[] { "vagas/index.ts", "vagas/list.ts", "candidaturas/index.ts", "candidaturas/detail/card.ts", "relatorios/index.ts", "shared-not-a-feature.txt" })
            _project.Write($"{FeaturesFolder}/{file}", "export const x = 1;\n");
        _project.Write("web/src/shared/ui.ts", "export const ui = 1;\n");
        _engine.Modules = Graph("modules", Items(Unit("web", "web/package.json")));
    }

    [Fact]
    public async Task Dependencia_do_dominio_na_aplicacao_so_pelo_codigo_traz_a_classe_e_as_linhas_da_aresta()
    {
        Dotnet();
        _engine.Modules["links"] = Items(
            Link("Svc.Domain", "Svc.Application", 0, Edge("Svc.Domain/Pedido.cs", "Svc.Application/Servico.cs", MapConfidence.Inferred, 12)),
            Link("Svc.Application", "Svc.Domain", 0, Edge("Svc.Application/Servico.cs", "Svc.Domain/Pedido.cs", MapConfidence.Inferred, 4)));

        var result = await Get();

        var finding = Finding(result.Report, ArchitectureFindingCodes.DependencyDirection);
        Assert.Equal("Svc.Domain (domínio) depende de Svc.Application (aplicação)", finding.Title);
        Assert.Equal(MapConfidence.Inferred, finding.Confidence);
        Assert.Equal(ArchitectureSeverities.Warning, finding.Severity);
        Assert.Equal("Svc.Domain/Pedido.cs", finding.Evidence[0].Path);
        Assert.Contains("linha 12", finding.Evidence[0].Detail);
        Assert.Equal((ArchitectureSources.Index, ArchitectureReportOrigins.Computed, 7), (result.Report.Provenance.Source, result.Origin, result.Report.Provenance.GraphRevision));
    }

    [Fact]
    public async Task Referencia_declarada_no_manifesto_continua_a_primeira_evidencia_e_a_classe_e_declared()
    {
        Dotnet(applicationReferencesInfrastructure: true);
        _engine.Modules["links"] = Items(Link("Svc.Application", "Svc.Infrastructure", 0, Edge("Svc.Application/Servico.cs", "Svc.Infrastructure/Repo.cs", MapConfidence.Extracted, 9)));

        var finding = Finding((await Get()).Report, ArchitectureFindingCodes.DependencyDirection);

        Assert.Equal("Svc.Application (aplicação) depende de Svc.Infrastructure (infraestrutura)", finding.Title);
        Assert.Equal(MapConfidence.Declared, finding.Confidence);
        Assert.Equal((Application, "ProjectReference=" + Infrastructure), (finding.Evidence[0].Path, finding.Evidence[0].Detail));
        Assert.Contains("linha 9", finding.Evidence[1].Detail);
    }

    [Fact]
    public async Task Relacao_ambigua_nunca_e_violacao_vira_ponto_de_atencao_com_os_candidatos()
    {
        Dotnet();
        _engine.Modules["links"] = Items(Link("Svc.Application", "Svc.Infrastructure", 0,
            Edge("Svc.Application/Servico.cs", "Svc.Infrastructure/A.cs", MapConfidence.Ambiguous, 3, "uses", "Svc.Infrastructure/A.cs", "Svc.Infrastructure/B.cs")));

        var report = (await Get()).Report;

        Assert.DoesNotContain(report.Findings, finding => finding.Code == ArchitectureFindingCodes.DependencyDirection);
        var point = Assert.Single(report.Provenance.Attention);
        Assert.Equal(ArchitectureAttentionCodes.AmbiguousDependency, point.Code);
        Assert.Equal(["Svc.Infrastructure/A.cs", "Svc.Infrastructure/B.cs"], point.Candidates);
        Assert.Contains("ambígua", point.Title);
    }

    [Fact]
    public async Task Ciclo_entre_projetos_vem_do_motor_e_vira_achado_informativo()
    {
        Dotnet();
        _engine.Modules["cycles"] = new JsonObject { ["total"] = 1, ["omitted"] = 0, ["components"] = Items(Cycle("Svc.Domain", "Svc.Application")) };

        var report = (await Get()).Report;

        var cycle = Assert.Single(report.Provenance.Cycles);
        Assert.Equal(ArchitectureCycleScopes.DotnetProjects, cycle.Scope);
        Assert.Equal(["Svc.Domain", "Svc.Application"], cycle.Nodes);
        var finding = Finding(report, ArchitectureFindingCodes.DependencyCycle);
        Assert.Equal(ArchitectureSeverities.Info, finding.Severity);
        Assert.Equal("Ciclo entre 2 projeto(s): Svc.Domain → Svc.Application → Svc.Domain", finding.Title);
    }

    [Fact]
    public async Task Frontend_com_features_le_as_arestas_do_mapa_e_so_o_interior_e_violacao()
    {
        Web();
        _engine.Folders[FeaturesFolder] = Graph("folders",
            Items(Unit("vagas"), Unit("candidaturas"), Unit("relatorios"), Unit("web/src/shared")),
            Items(
                Link("vagas", "candidaturas", 0,
                    Edge("web/src/features/vagas/list.ts", "web/src/features/candidaturas/detail/card.ts", MapConfidence.Extracted, 5),
                    Edge("web/src/features/vagas/list.ts", "web/src/features/candidaturas/index.ts", MapConfidence.Extracted, 2)),
                Link("web/src/shared", "vagas", 0, Edge("web/src/shared/ui.ts", "web/src/features/vagas/index.ts", MapConfidence.Inferred, 1)),
                Link("candidaturas", "vagas", 0,
                    Edge("web/src/features/candidaturas/index.ts", "web/src/features/vagas/list.ts", MapConfidence.Ambiguous, 4, "uses", "web/src/features/vagas/index.ts", "web/src/features/vagas/list.ts"))),
            Items(Cycle("candidaturas", "vagas")));

        var report = (await Get()).Report;

        var cross = Finding(report, ArchitectureFindingCodes.FeatureCrossImport);
        Assert.Equal("A feature vagas importa o interior da feature candidaturas (1 import)", cross.Title);
        Assert.Equal(MapConfidence.Extracted, cross.Confidence);
        Assert.Equal("web/src/features/vagas/list.ts", cross.Evidence[0].Path);
        Assert.Contains("linha 5", cross.Evidence[0].Detail);
        var shared = Finding(report, ArchitectureFindingCodes.SharedImportsFeature);
        Assert.Equal(("shared importa a feature vagas (1 import)", MapConfidence.Inferred), (shared.Title, shared.Confidence));

        var module = Assert.Single(report.Frontends);
        Assert.Equal(["vagas → candidaturas"], module.FeatureDependencies);

        var point = Assert.Single(report.Provenance.Attention);
        Assert.Contains("candidaturas", point.Title);
        Assert.Equal(["web/src/features/vagas/index.ts", "web/src/features/vagas/list.ts"], point.Candidates);

        var cycle = Assert.Single(report.Provenance.Cycles);
        Assert.Equal(ArchitectureCycleScopes.Features, cycle.Scope);
        Assert.Equal(["candidaturas", "vagas"], cycle.Nodes);
        Assert.Equal("Ciclo entre 2 feature(s): candidaturas → vagas → candidaturas", Finding(report, ArchitectureFindingCodes.DependencyCycle).Title);
    }

    [Fact]
    public async Task Par_de_features_com_arestas_de_fora_da_amostra_diz_ao_menos()
    {
        Web();
        _engine.Folders[FeaturesFolder] = Graph("folders", Items(Unit("vagas"), Unit("relatorios")),
            Items(Link("vagas", "relatorios", 4, Edge("web/src/features/vagas/list.ts", "web/src/features/relatorios/interno/x.ts", MapConfidence.Extracted, 2))));

        var cross = Finding((await Get()).Report, ArchitectureFindingCodes.FeatureCrossImport);

        Assert.Equal("A feature vagas importa o interior da feature relatorios (ao menos 1 import)", cross.Title);
    }

    [Fact]
    public async Task Ciclo_entre_pacotes_de_frontend_vem_do_grafo_de_modulos()
    {
        foreach (var package in new[] { "web", "admin" })
        {
            _project.Write($"{package}/package.json", """{ "dependencies": { "react": "19.0.0" } }""");
            _project.Write($"{package}/src/main.ts", "export const x = 1;\n");
        }
        _engine.Modules = Graph("modules", Items(Unit("web", "web/package.json"), Unit("admin", "admin/package.json")), cycles: Items(Cycle("web", "admin")));

        var report = (await Get()).Report;

        var cycle = Assert.Single(report.Provenance.Cycles);
        Assert.Equal(ArchitectureCycleScopes.FrontendPackages, cycle.Scope);
        Assert.Equal(["web", "admin"], cycle.Nodes);
        Assert.Equal("Ciclo entre 2 pacote(s) de frontend: web → admin → web", Finding(report, ArchitectureFindingCodes.DependencyCycle).Title);
    }

    [Fact]
    public async Task Sem_indice_o_relatorio_sai_pelo_caminho_sem_mapa_diz_por_que_e_nao_e_gravado()
    {
        Web();
        _project.Write("web/src/features/vagas/list.ts", "import { c } from '../candidaturas/detail/card';\nexport const l = c;\n");
        _engine.Indexed = false;

        var result = await Get();

        var cross = Finding(result.Report, ArchitectureFindingCodes.FeatureCrossImport);
        Assert.Equal(MapConfidence.Inferred, cross.Confidence);
        Assert.Equal((ArchitectureSources.Fallback, ArchitectureReportOrigins.Fallback, null), (result.Report.Provenance.Source, result.Origin, result.Report.Provenance.GraphRevision));
        Assert.Equal(ArchitectureFallbackReasons.NoMap, result.Report.Provenance.FallbackReason);
        Assert.Equal(ArchitectureBlindSpotKinds.NoMap, Assert.Single(result.Report.Provenance.BlindSpots).Kind);
        Assert.Contains(ArchitectureLimitations.NoMapEdges, result.Report.Provenance.Limitations);
        Assert.Empty(result.Report.Provenance.Cycles);
        Assert.Equal((0, 0), (_store.Writes, _store.Reads));
    }

    [Fact]
    public async Task Motor_fora_do_ar_tambem_cai_no_caminho_sem_mapa_sem_derrubar_a_consulta()
    {
        Dotnet();
        _engine.Fails = new InvalidOperationException("motor parado");

        var result = await Get();

        Assert.Equal(ArchitectureSources.Fallback, result.Report.Provenance.Source);
        Assert.Equal(ArchitectureFallbackReasons.NoMap, result.Report.Provenance.FallbackReason);
    }

    [Fact]
    public async Task Relatorio_gravado_e_lido_na_segunda_consulta_sem_refazer_as_perguntas_de_pasta()
    {
        Web();
        _engine.Folders[FeaturesFolder] = Graph("folders", Items(Unit("vagas")));

        var first = await Get();
        var asksAfterFirst = _engine.FolderAsks;
        var second = await Get();

        Assert.Equal((ArchitectureReportOrigins.Computed, ArchitectureReportOrigins.Persisted), (first.Origin, second.Origin));
        Assert.Equal((1, 1), (_store.Writes, asksAfterFirst));
        Assert.Equal(asksAfterFirst, _engine.FolderAsks);
        Assert.Equal(JsonSerializer.Serialize(first.Report, IntegrationJson.Options), JsonSerializer.Serialize(second.Report, IntegrationJson.Options));
    }

    [Fact]
    public async Task Revisao_nova_do_grafo_invalida_o_relatorio_gravado()
    {
        Dotnet();
        await Get();

        _engine.Revision = 8;
        var after = await Get();

        Assert.Equal((ArchitectureReportOrigins.Computed, 8, 2), (after.Origin, after.Report.Provenance.GraphRevision, _store.Writes));
        Assert.Equal([7, 8], _store.Saved.Keys.Order());
    }

    [Fact]
    public async Task Arquivo_de_codigo_novo_na_mesma_revisao_tambem_invalida()
    {
        Dotnet();
        await Get();

        _project.Write("Svc.Domain/Novo.cs", "namespace Svc.Domain;\n");
        var after = await Get();

        Assert.Equal((ArchitectureReportOrigins.Computed, 2), (after.Origin, _store.Writes));
    }

    [Fact]
    public async Task Falha_ao_gravar_devolve_o_relatorio_calculado_e_registra_o_motivo()
    {
        Dotnet();
        _store.FailWrite = new IOException("disco cheio");

        var result = await Get();

        Assert.Equal(ArchitectureReportOrigins.Computed, result.Origin);
        Assert.Contains("disco cheio", result.StoreProblem);
        Assert.NotEmpty(result.Report.DotnetProjects);
    }

    [Fact]
    public async Task Falha_ao_ler_o_relatorio_gravado_recalcula_e_registra_o_motivo()
    {
        Dotnet();
        _store.FailRead = new UnauthorizedAccessException("sem permissão");

        var result = await Get();

        Assert.Equal(ArchitectureReportOrigins.Computed, result.Origin);
        Assert.Contains("sem permissão", result.StoreProblem);
    }

    [Fact]
    public async Task Relatorio_de_outra_versao_do_formato_e_ignorado()
    {
        Dotnet();
        var first = await Get();
        _store.Saved[7] = _store.Saved[7] with { Version = ArchitectureReportFormat.Version - 1 };

        var second = await Get();

        Assert.Equal((ArchitectureReportOrigins.Computed, 2), (second.Origin, _store.Writes));
        Assert.Equal(first.Report.Findings.Count, second.Report.Findings.Count);
    }

    [Fact]
    public async Task Nenhum_campo_do_relatorio_e_probabilidade()
    {
        Web();
        Dotnet();
        _engine.Modules["cycles"] = new JsonObject { ["total"] = 1, ["omitted"] = 0, ["components"] = Items(Cycle("Svc.Domain", "Svc.Application")) };

        var json = JsonSerializer.SerializeToNode((await Get()).Report, IntegrationJson.Options)!;

        Assert.DoesNotContain(PropertyNames(json), name => name.Contains("probab", StringComparison.OrdinalIgnoreCase) || name.Contains("score", StringComparison.OrdinalIgnoreCase)
            || name.Contains("likelihood", StringComparison.OrdinalIgnoreCase) || name.Contains("chance", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Pontos_cegos_e_limites_estao_em_todo_relatorio_com_mapa()
    {
        Dotnet();

        var provenance = (await Get()).Report.Provenance;

        Assert.NotEmpty(provenance.BlindSpots);
        Assert.NotEmpty(provenance.Limitations);
        Assert.Null(provenance.FallbackReason);
    }

    private static IEnumerable<string> PropertyNames(JsonNode? node) => node switch
    {
        JsonObject obj => obj.SelectMany(pair => PropertyNames(pair.Value).Prepend(pair.Key)),
        JsonArray items => items.SelectMany(PropertyNames),
        _ => []
    };
}
