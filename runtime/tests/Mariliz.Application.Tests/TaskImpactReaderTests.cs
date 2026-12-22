using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// O impacto do recorte da tarefa sem o Python: dois saltos, testes à parte, o melhor caminho de quem dois arquivos alcançam, o corte e o silêncio do mapa.
public sealed class TaskImpactReaderTests : IDisposable
{
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly TestFilesFactory _files = new();

    public void Dispose() => _project.Dispose();

    private static TaskEvidence Evidence(string path) => new(path, 1, null, "trecho", false);

    private async Task<(TaskImpact Impact, List<string> Limitations)> ReadAsync(IKnowledgeSearchRuntime map, params string[] evidence)
    {
        foreach (var path in new[] { "src/frete.js", "src/pedido.js", "src/relatorio.js", "src/painel.js", "tests/frete.test.js", "tests/pedido.test.js" })
            _project.Write(path, "import './frete';\nexport const x = 1;\n");
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        var projectId = workspace.Authorize(_project.Root).Project!.ProjectId;
        var limitations = new List<string>();
        var reader = new TaskImpactReader(workspace, new ProjectImpact(_files, map, _project.DataDir));
        return (await reader.ReadAsync(projectId, [.. evidence.Select(Evidence)], limitations, CancellationToken.None), limitations);
    }

    private static FakeMap Chain()
    {
        var map = new FakeMap();
        map.Dependents["src/frete.js"] = ([("src/pedido.js", "imports"), ("tests/frete.test.js", "tests")], false);
        map.Dependents["src/pedido.js"] = ([("src/relatorio.js", "uses"), ("tests/pedido.test.js", "tests")], false);
        map.Confidence[("src/pedido.js", "src/relatorio.js")] = MapConfidence.Inferred;
        return map;
    }

    [Fact]
    public async Task Segue_dois_saltos_com_distancia_e_forca_e_separa_os_testes_dos_arquivos_e_os_dos_dependentes_dos_dependentes()
    {
        var (impact, limitations) = await ReadAsync(Chain(), "src/frete.js");

        Assert.True(impact.Checked);
        Assert.Equal(TaskImpactReader.Depth, impact.Depth);
        Assert.Equal([("src/pedido.js", 1, ImpactStrength.Strong), ("src/relatorio.js", 2, ImpactStrength.Probable)],
            impact.Dependents.Select(item => (item.Path, item.Distance, item.Strength)));
        Assert.Equal([("tests/frete.test.js", 1), ("tests/pedido.test.js", 2)], impact.Tests.Select(item => (item.Path, item.Distance)));
        Assert.All([.. impact.Dependents, .. impact.Tests], item => Assert.Equal("src/frete.js", item.Of));
        Assert.DoesNotContain(impact.Dependents, item => item.Kind == MapKinds.Tests);
        Assert.Empty(limitations);
    }

    [Fact]
    public async Task Pede_ao_motor_dois_saltos_e_os_testes_e_a_resposta_sempre_traz_pontos_cegos()
    {
        var map = Chain();

        var (impact, _) = await ReadAsync(map, "src/frete.js");

        Assert.Equal(TaskImpactReader.Depth, Assert.Single(map.Reaches)["depth"]!.GetValue<int>());
        Assert.NotEmpty(impact.BlindSpots);
        Assert.Contains(impact.BlindSpots, spot => spot.Kind == BlindSpotKinds.Approximation);
        Assert.Equal(new TaskImpactCut(0, 0, 0), impact.Cut);
        Assert.True(impact.Stale.Checked);
        Assert.Empty(impact.Stale.Files);
    }

    [Fact]
    public async Task O_arquivo_que_dois_alvos_alcancam_fica_com_o_caminho_mais_curto_e_os_pontos_cegos_iguais_saem_uma_vez()
    {
        var map = new FakeMap();
        map.Dependents["src/frete.js"] = ([("src/pedido.js", "imports")], false);
        map.Dependents["src/pedido.js"] = ([("src/relatorio.js", "uses")], false);

        var (impact, _) = await ReadAsync(map, "src/frete.js", "src/pedido.js");

        var report = Assert.Single(impact.Dependents, item => item.Path == "src/relatorio.js");
        Assert.Equal((1, "src/pedido.js"), (report.Distance, report.Of));
        Assert.Equal(impact.BlindSpots.Count, impact.BlindSpots.Select(spot => (spot.Kind, spot.Detail, spot.Where)).Distinct().Count());
    }

    [Fact]
    public async Task O_que_passa_do_limite_das_listas_vira_corte_dito_e_nao_some_calado()
    {
        var map = new FakeMap();
        var many = Enumerable.Range(0, 12).Select(n => ($"src/d{n:00}.js", "uses")).ToList();
        var tests = Enumerable.Range(0, 11).Select(n => ($"tests/t{n:00}.test.js", "tests")).ToList();
        map.Dependents["src/frete.js"] = ([.. many, .. tests], false);
        foreach (var (path, _) in many) _project.Write(path, "x\n");
        foreach (var (path, _) in tests) _project.Write(path, "x\n");

        var (impact, _) = await ReadAsync(map, "src/frete.js");

        Assert.Equal(TaskImpactReader.MaxDependents, impact.Dependents.Count);
        Assert.Equal(TaskImpactReader.MaxTests, impact.Tests.Count);
        Assert.Equal(12 - TaskImpactReader.MaxDependents, impact.Cut.Dependents);
        Assert.Equal(11 - TaskImpactReader.MaxTests, impact.Cut.Tests);
    }

    [Fact]
    public async Task O_arquivo_que_mudou_depois_da_indexacao_aparece_no_stale()
    {
        var map = Chain();
        map.StaleFiles.Add("src/pedido.js");

        var (impact, _) = await ReadAsync(map, "src/frete.js");

        Assert.True(impact.Stale.Checked);
        Assert.Equal(["src/pedido.js"], impact.Stale.Files);
        Assert.Contains(impact.BlindSpots, spot => spot.Kind == BlindSpotKinds.StaleMap && spot.Where == "src/pedido.js");
    }

    [Fact]
    public async Task Sem_indice_o_estado_e_o_de_antes_sem_impacto_e_o_ponto_cego_diz_o_motivo_sem_erro()
    {
        var (impact, limitations) = await ReadAsync(new FakeMap { ReachMissing = true }, "src/frete.js");

        Assert.False(impact.Checked);
        Assert.Empty(impact.Dependents);
        Assert.Empty(impact.Tests);
        Assert.Equal(0, impact.Depth);
        Assert.Equal(BlindSpotKinds.NotIndexed, Assert.Single(impact.BlindSpots).Kind);
        Assert.False(impact.Stale.Checked);
        Assert.Contains(limitations, text => text.Contains("spock_impact"));
    }

    [Fact]
    public async Task Sem_evidencia_ou_sem_o_servico_de_impacto_nao_consulta_o_mapa_e_ainda_assim_diz_o_ponto_cego()
    {
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        var limitations = new List<string>();

        var none = await new TaskImpactReader(workspace, new ProjectImpact(_files, Chain(), _project.DataDir)).ReadAsync("p-0123456789ab", [], limitations, CancellationToken.None);
        var unavailable = await new TaskImpactReader(workspace, null).ReadAsync("p-0123456789ab", [Evidence("src/frete.js")], limitations, CancellationToken.None);

        Assert.All([none, unavailable], impact =>
        {
            Assert.False(impact.Checked);
            Assert.Equal(BlindSpotKinds.NotIndexed, Assert.Single(impact.BlindSpots).Kind);
        });
        Assert.Single(limitations);
    }

    [Fact]
    public async Task O_motor_fora_do_ar_deixa_o_mapa_mudo_e_o_recorte_diz_isso_em_vez_de_dizer_que_ninguem_usa()
    {
        var (impact, _) = await ReadAsync(new FailingMap(), "src/frete.js");

        Assert.False(impact.Checked);
        Assert.Empty(impact.Dependents);
        Assert.NotEmpty(impact.BlindSpots);
    }

    [Fact]
    public async Task Erro_do_motor_ao_perguntar_vira_limitacao_e_ponto_cego_e_nunca_derruba_o_recorte()
    {
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        var limitations = new List<string>();

        var impact = await new TaskImpactReader(workspace, new ProjectImpact(_files, Chain(), _project.DataDir))
            .ReadAsync("p-0123456789ab", [Evidence("src/frete.js")], limitations, CancellationToken.None);

        Assert.False(impact.Checked);
        Assert.Contains(limitations, text => text.Contains("Não foi possível ler o mapa"));
        Assert.Contains(impact.BlindSpots, spot => spot.Where == "src/frete.js");
    }

    private sealed class FailingMap : IKnowledgeSearchRuntime
    {
        public Task<System.Text.Json.Nodes.JsonObject> SearchKnowledgeAsync(System.Text.Json.Nodes.JsonObject request, CancellationToken ct) =>
            throw new EngineException("AI_UNAVAILABLE", "motor fora do ar");
    }
}
