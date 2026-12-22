using System.Text.Json;
using Mariliz.Application.Context;
using Mariliz.Application.Integrations;
using Mariliz.Application.Planning;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Execution;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Planning;

namespace Mariliz.Application.Tests;

// O plano lendo o impacto do mapa como o spock_impact o responde: dois saltos, testes à parte dos dependentes, pontos cegos em toda leitura, e o
// comportamento de antes (com aviso) quando o mapa não existe ou não responde.
public sealed class PlanningImpactTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly string _projectId;

    public PlanningImpactTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _project.Git("init", "-b", "main");
        _project.Write("src/frete.js", "export const calcular = (v) => v * 2;\n");
        _project.Write("src/pedido.js", "import { calcular } from './frete';\nexport const total = (v) => calcular(v);\n");
        _project.Write("src/relatorio.js", "import { total } from './pedido';\nexport const r = total(1);\n");
        _project.Write("tests/frete.test.js", "import { calcular } from '../src/frete';\n");
    }

    public void Dispose() => _project.Dispose();

    private PlanningService Service(FakeMap? map, bool withImpact = true)
    {
        var files = new TestFilesFactory();
        var search = map is null ? null : new ProjectIndexSearch(files, new FileDecisionStore(_project.DataDir), map, _project.DataDir);
        var impact = map is null || !withImpact ? null : new ProjectImpact(files, map, _project.DataDir);
        return new PlanningService(_workspace, new ProjectPlanningSignals(_workspace, files, new SystemProcessRunner(), search, impact), new FilePlanStore(_project.DataDir), new FakeClock());
    }

    private static PlanInput Input(params PlanItemInput[] items) => new([.. items.OrderBy(item => item.Key, StringComparer.Ordinal)], new PlanOptions(2, []));

    private static PlanItemInput Item(string key, string path) => PlanningAnalyzerTests.Item(key, PlanningAnalyzerTests.Criteria + $"\nMexe em {path}.");

    private static FakeMap FullMap()
    {
        var map = new FakeMap();
        map.Dependents["src/frete.js"] = ([("src/pedido.js", "imports"), ("tests/frete.test.js", "tests")], false);
        map.Dependents["src/pedido.js"] = ([("src/relatorio.js", "uses")], false);
        map.Confidence[("src/pedido.js", "src/relatorio.js")] = MapConfidence.Inferred;
        return map;
    }

    private async Task<PlanItem> PlanOne(FakeMap? map, bool withImpact = true)
    {
        var outcome = await Service(map, withImpact).AnalyzeAsync(_projectId, Input(Item("ABC-1", "src/frete.js")), null, null, CancellationToken.None);
        return Assert.Single(outcome.Plan.Content.Items);
    }

    [Fact]
    public async Task Testes_e_dependentes_saem_separados_com_distancia_e_forca_e_os_pontos_cegos_vem_junto()
    {
        var map = FullMap();

        var files = (await PlanOne(map)).Files;

        Assert.Equal(2, Assert.Single(map.Reaches)["depth"]!.GetValue<int>());
        Assert.Equal(["src/pedido.js", "src/relatorio.js"], files.Impacted);
        Assert.DoesNotContain("tests/frete.test.js", files.Impacted);
        var test = Assert.Single(files.Tests!);
        Assert.Equal(("tests/frete.test.js", 1, ImpactStrength.Strong), (test.Path, test.Distance, test.Strength));
        Assert.Equal([("src/pedido.js", 1, ImpactStrength.Strong), ("src/relatorio.js", 2, ImpactStrength.Probable)],
            files.Reach!.Dependents.Select(file => (file.Path, file.Distance, file.Strength)));
        Assert.Equal(2, files.Reach.Depth);
        Assert.True(files.Reach.StaleChecked);
        Assert.Contains(files.BlindSpots!, spot => spot.Kind == BlindSpotKinds.Approximation);
    }

    [Fact]
    public async Task O_arquivo_citado_nunca_aparece_como_impactado_e_o_corte_do_indice_vira_ponto_cego()
    {
        var map = FullMap();
        map.Dependents["src/frete.js"] = ([("src/pedido.js", "imports"), ("src/frete.js", "uses")], true);

        var files = (await PlanOne(map)).Files;

        Assert.DoesNotContain("src/frete.js", files.Impacted);
        Assert.Contains(files.BlindSpots!, spot => spot is { Kind: BlindSpotKinds.DependentsCut, Where: "src/frete.js" });
    }

    [Fact]
    public async Task Mapa_que_nao_responde_deixa_o_ponto_cego_e_a_lista_de_testes_vazia_e_nunca_silencio()
    {
        var map = new FakeMap { ReachMissing = true };

        var item = await PlanOne(map);

        Assert.Empty(item.Files.Tests!);
        Assert.Contains(item.Files.BlindSpots!, spot => spot.Kind == BlindSpotKinds.NotIndexed);
        Assert.False(item.Files.Reach!.StaleChecked);
    }

    [Fact]
    public async Task Sem_indice_o_plano_e_o_de_antes_sem_campo_novo_e_com_o_aviso_visivel()
    {
        var outcome = await Service(null).AnalyzeAsync(_projectId, Input(Item("ABC-1", "src/frete.js")), null, null, CancellationToken.None);

        var files = Assert.Single(outcome.Plan.Content.Items).Files;
        Assert.Null(files.Tests);
        Assert.Null(files.BlindSpots);
        Assert.Null(files.Reach);
        var json = JsonSerializer.Serialize(files, IntegrationJson.Options);
        Assert.DoesNotContain("blindSpots", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"tests\"", json, StringComparison.Ordinal);
        Assert.Contains(outcome.Plan.Content.Code.Limitations, text => text.Contains("não está disponível", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Indice_sem_o_mapa_ligado_ao_plano_deixa_a_leitura_de_impacto_de_fora_com_o_aviso_de_sempre()
    {
        var item = await PlanOne(FullMap(), withImpact: false);

        Assert.Null(item.Files.Reach);
        Assert.Empty(item.Files.Impacted);
    }

    [Fact]
    public async Task O_plano_com_impacto_avisa_nos_limites_que_o_mapa_e_aproximacao()
    {
        var outcome = await Service(FullMap()).AnalyzeAsync(_projectId, Input(Item("ABC-1", "src/frete.js")), null, null, CancellationToken.None);

        Assert.Contains(outcome.Plan.Content.Limitations, text => text.Contains("aproximação, não análise de chamadas", StringComparison.Ordinal));
    }

    [Fact]
    public void O_plano_gravado_antes_do_impacto_le_e_grava_do_mesmo_jeito_e_o_hash_nao_muda()
    {
        const string old = """{"cited":["src/a.cs"],"citedMissing":[],"probable":[],"impacted":["src/b.cs"]}""";

        var read = JsonSerializer.Deserialize<PlanFiles>(old, IntegrationJson.Options)!;

        Assert.Null(read.Tests);
        Assert.Equal(old, JsonSerializer.Serialize(read, IntegrationJson.Options));
    }

    [Fact]
    public void O_achado_de_impacto_entre_duas_tarefas_diz_a_distancia_de_cada_uma()
    {
        PlanCodeSignals Signals(params (string Key, ItemCodeSignals Code)[] byItem) =>
            new(true, new PlanIsolation(true, "git"), byItem.ToDictionary(item => item.Key, item => item.Code, StringComparer.Ordinal), []);
        ItemCodeSignals Reached(string cited, int distance) => new([cited], [], [], ["src/comum.cs"],
            new ItemImpact(new PlanReach(2, 1, 0, true, 0, [new PlanImpactFile("src/comum.cs", distance, ImpactStrength.Strong)]), [],
                [new PlanBlindSpot(BlindSpotKinds.Approximation, "aproximação", null)]));

        var content = PlanningAnalyzerTests.Analyze(
            [PlanningAnalyzerTests.Item("ABC-1", PlanningAnalyzerTests.Criteria), PlanningAnalyzerTests.Item("ABC-2", PlanningAnalyzerTests.Criteria)],
            Signals(("ABC-1", Reached("src/a.cs", 1)), ("ABC-2", Reached("src/b.cs", 2))));

        var edge = Assert.Single(content.Edges, edge => edge.Evidence.Any(entry => entry.Kind == EvidenceKinds.ImpactedFile));
        var detail = edge.Evidence.Single(entry => entry.Kind == EvidenceKinds.ImpactedFile).Detail;
        Assert.Contains("src/comum.cs (a 1 salto em ABC-1, a 2 saltos em ABC-2)", detail, StringComparison.Ordinal);
        Assert.Equal(EvidenceBasis.Inferred, edge.Evidence.Single(entry => entry.Kind == EvidenceKinds.ImpactedFile).Basis);
    }
}
