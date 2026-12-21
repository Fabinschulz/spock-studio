using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// A pergunta única da revisão ao mapa: sementes, profundidade, regras de conhecimento, linhas e o silêncio do motor.
public sealed class ReviewImpactReaderTests : IDisposable
{
    private const string ProjectId = "p-0123456789ab";
    private readonly TempProject _project = new();

    public void Dispose() => _project.Dispose();

    private ReviewImpactReader Reader(IKnowledgeSearchRuntime map) => new(new ProjectStructureMap(map, _project.DataDir), new TestFilesFactory());

    private void Write(string path, string text = "// 1\n// 2\n// 3\n// 4\n// 5\n// 6\nimport './frete';\n") => _project.Write(path, text);

    [Fact]
    public void As_sementes_pulam_o_que_o_contrato_do_motor_nao_aceita_e_nao_passam_do_teto_da_pergunta()
    {
        var paths = new[] { "src/a.js", "src/a.js", "../fora.js", "src\\b.js", "", new string('x', 501) }.Concat(Enumerable.Range(0, 150).Select(n => $"src/m{n:000}.js"));

        var seeds = ReviewImpactReader.Seeds(paths);

        Assert.Equal(ProjectStructureMap.MaxPaths, seeds.Count);
        Assert.Equal("src/a.js", seeds[0]);
        Assert.DoesNotContain(seeds, seed => seed.Contains("..") || seed.Contains('\\') || seed.Length > 500 || seed.Length == 0);
    }

    [Fact]
    public async Task Pergunta_uma_vez_com_as_sementes_e_dois_saltos_e_devolve_o_impacto_do_diff()
    {
        Write("src/pedido.js");
        Write("src/relatorio.js", "import './pedido';\nexport const r = 1;\n");
        var map = new FakeMap();
        map.Dependents["src/frete.js"] = ([("src/pedido.js", "imports")], false);
        map.Dependents["src/pedido.js"] = ([("src/relatorio.js", "uses")], false);
        map.Confidence[("src/pedido.js", "src/relatorio.js")] = MapConfidence.Inferred;

        var impact = await Reader(map).ReadAsync(ProjectId, _project.Root, ["src/frete.js"], CancellationToken.None);

        Assert.NotNull(impact);
        Assert.Equal(2, Assert.Single(map.Reaches)["depth"]!.GetValue<int>());
        Assert.Equal(["src/pedido.js", "src/relatorio.js"], impact.Dependents.Select(item => item.Path));
        Assert.Equal([(1, ImpactStrength.Strong), (2, ImpactStrength.Probable)], impact.Dependents.Select(item => (item.Way!.Distance, item.Way.Strength)));
        Assert.Equal(["src/frete.js"], impact.Definitions.Select(item => item.Path));
        Assert.NotEmpty(impact.Reach.BlindSpots);
        Assert.Equal(ReviewImpactReader.Depth, impact.Reach.Depth);
    }

    [Fact]
    public async Task As_linhas_do_dependente_direto_sao_as_que_citam_o_nome_da_semente_dele()
    {
        Write("src/pedido.js", "import { calcular } from './frete';\n\nexport const total = (v) => calcular(v);\nexport const outro = (v) => v;\n// frete de novo\n");
        Write("src/caixa.js", "import { abrir } from './caixa-base';\nexport const x = abrir();\n");
        var map = new FakeMap();
        map.Dependents["src/frete.js"] = ([("src/pedido.js", "imports")], false);
        map.Dependents["src/caixa-base.js"] = ([("src/caixa.js", "imports")], false);

        var impact = await Reader(map).ReadAsync(ProjectId, _project.Root, ["src/frete.js", "src/caixa-base.js"], CancellationToken.None);

        var lines = impact!.Dependents.ToDictionary(item => item.Path, item => item.Lines.Select(line => line.Text).ToList());
        Assert.Equal(["import { calcular } from './frete';", "// frete de novo"], lines["src/pedido.js"]);
        Assert.Equal(["import { abrir } from './caixa-base';"], lines["src/caixa.js"]);
    }

    [Fact]
    public async Task Arquivo_fora_das_regras_de_conhecimento_nunca_aparece_nem_no_caminho_nem_nos_pontos_cegos()
    {
        _project.Write(".gitignore", "interno/\n");
        Write("interno/meio.js");
        Write("src/pedido.js");
        Write("src/painel.js");
        var map = new FakeMap();
        map.Dependents["src/frete.js"] = ([("interno/meio.js", "uses"), ("src/pedido.js", "uses")], false);
        map.Dependents["interno/meio.js"] = ([("src/painel.js", "uses")], false);
        map.StaleFiles.Add("interno/meio.js");

        var impact = await Reader(map).ReadAsync(ProjectId, _project.Root, ["src/frete.js"], CancellationToken.None);

        Assert.Equal(["src/pedido.js"], impact!.Dependents.Select(item => item.Path));
        Assert.True(impact.Withheld >= 2);
        Assert.DoesNotContain("interno", System.Text.Json.JsonSerializer.Serialize(impact));
        Assert.DoesNotContain("interno", ReviewImpactSection.Render(impact, new HashSet<string> { "src/frete.js" }), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Motor_que_nao_responde_devolve_nulo_e_nunca_lanca()
    {
        var down = new FakeReachEngine { Fails = new EngineException("RUNTIME_DOWN", "fora do ar") };
        var notIndexed = new FakeReachEngine { Indexed = false };
        var outOfContract = new FakeReachEngine { RawGraph = new System.Text.Json.Nodes.JsonObject { ["reach"] = new System.Text.Json.Nodes.JsonObject() } };

        foreach (var engine in new[] { down, notIndexed, outOfContract })
            Assert.Null(await Reader(engine).ReadAsync(ProjectId, _project.Root, ["src/frete.js"], CancellationToken.None));
    }

    [Fact]
    public async Task O_corte_dos_tetos_e_a_pasta_do_projeto_chegam_ao_motor_e_voltam_no_impacto()
    {
        var map = new FakeMap();
        foreach (var n in Enumerable.Range(0, 130)) Write($"src/muitos/u{n:000}.js");
        map.Dependents["src/frete.js"] = ([.. Enumerable.Range(0, 130).Select(n => ($"src/muitos/u{n:000}.js", "uses"))], false);

        var impact = await Reader(map).ReadAsync(ProjectId, _project.Root, ["src/frete.js"], CancellationToken.None);

        Assert.Equal(30, impact!.Reach.Cut.Omitted);
        Assert.Equal(100, impact.Dependents.Count);
        Assert.True(impact.Reach.Stale.Checked);
        Assert.Equal("src/muitos/u099.js", impact.Dependents[^1].Path);
    }
}
