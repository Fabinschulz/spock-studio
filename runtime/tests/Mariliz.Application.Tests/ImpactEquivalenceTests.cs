using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// O padrão da ferramenta (um salto, sem filtro) é o resultado de antes da travessia: a pergunta agora vai pelo reach, e este teste prova que ela devolve
// o que o caminho antigo (a lista de dependentes por arquivo, copiado em LegacyImpact) devolvia, dependente a dependente, linha a linha, na mesma ordem.
public sealed class ImpactEquivalenceTests : IDisposable
{
    private const string Tabela = "namespace Loja.Frete;\n\npublic class Tabela\n{\n    public int Padrao => 1;\n}\n";
    private const string Fechamento = "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class Fechamento\n{\n    public int Total() => new Tabela().Padrao;\n}\n";
    private const string Cotacao = "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class Cotacao\n{\n    private readonly Tabela _tabela = new();\n\n    public int Valor() => _tabela.Padrao;\n}\n";
    private const string TabelaTests = "using Loja.Frete;\n\nnamespace Loja.Tests;\n\npublic class TabelaTests\n{\n    public void Padrao() { new Tabela(); }\n}\n";
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly TestFilesFactory _files = new();

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private FakeMap Known()
    {
        _project.Write("src/Frete/Tabela.cs", Tabela);
        _project.Write("src/Pedidos/Fechamento.cs", Fechamento);
        _project.Write("src/Pedidos/Cotacao.cs", Cotacao);
        _project.Write("tests/TabelaTests.cs", TabelaTests);
        return new FakeMap
        {
            Definitions = { ["tabela"] = [("src/Frete/Tabela.cs", 3, "Tabela")] },
            Dependents = { ["src/Frete/Tabela.cs"] = ([("tests/TabelaTests.cs", "tests"), ("src/Pedidos/Fechamento.cs", "uses"), ("src/Pedidos/Cotacao.cs", "uses")], false) }
        };
    }

    // O mesmo pedido pelos dois caminhos; compara tudo o que a ferramenta já dizia (o que a versão 2 acrescenta é conferido nos outros testes).
    private async Task AssertSameAsLegacy(IKnowledgeSearchRuntime runtime, string target, int limit = ProjectImpact.DefaultLimit)
    {
        var workspace = Workspace();
        var projectId = workspace.Authorize(_project.Root).Project!.ProjectId;

        var before = await LegacyImpact.AnalyzeAsync(_files, runtime, _project.DataDir, null, workspace, projectId, target, limit, CancellationToken.None);
        var after = await new ProjectImpact(_files, runtime, _project.DataDir).AnalyzeAsync(workspace, projectId, target, limit, CancellationToken.None);

        Assert.Equal(before.Mode, after.Mode);
        Assert.Equal(before.Indexed, after.Indexed);
        Assert.Equal(Describe(before.Definitions), Describe(after.Definitions));
        Assert.Equal(Describe(before.Dependents), Describe(after.Dependents));
        Assert.Equal(before.Total, after.Total);
        Assert.Equal(before.Withheld, after.Withheld);
        Assert.Equal(before.Limitations, after.Limitations);
    }

    private static List<string> Describe(IEnumerable<ImpactDefinition> items) => [.. items.Select(item => $"{item.Path}:{item.Line}:{item.Heading}")];

    private static List<string> Describe(IEnumerable<ImpactDependent> items) =>
        [.. items.Select(item => $"{item.Path}|{item.Kind}|{string.Join(";", item.Lines.Select(line => $"{line.Line}={line.Text}"))}")];

    [Fact]
    public async Task Um_nome_de_codigo_devolve_os_mesmos_dependentes_linhas_ordem_e_limites()
    {
        await AssertSameAsLegacy(Known(), "Tabela");
    }

    [Fact]
    public async Task Um_arquivo_como_alvo_devolve_o_mesmo()
    {
        await AssertSameAsLegacy(Known(), "./src/Frete/Tabela.cs");
    }

    [Fact]
    public async Task A_forca_do_caminho_nao_muda_a_ordem_de_um_salto()
    {
        var map = Known();
        map.Confidence[("src/Frete/Tabela.cs", "src/Pedidos/Cotacao.cs")] = "inferred";
        map.Confidence[("src/Frete/Tabela.cs", "tests/TabelaTests.cs")] = "ambiguous";

        await AssertSameAsLegacy(map, "Tabela");
    }

    [Fact]
    public async Task O_limite_e_o_arquivo_sem_dependente_dizem_o_mesmo()
    {
        var map = Known();
        await AssertSameAsLegacy(map, "Tabela", limit: 1);

        map.Dependents["src/Frete/Tabela.cs"] = ([], false);
        await AssertSameAsLegacy(map, "Tabela");
    }

    [Fact]
    public async Task Dependente_fora_das_regras_ou_apagado_e_contado_como_retido_nos_dois()
    {
        var map = Known();
        _project.Write(".gitignore", "interno/\n");
        _project.Write("interno/Usa.cs", Fechamento);
        _project.Write("docs/chave.md", "Tabela com ghp_abcdefghijklmnopqrstuvwxyz0123456789\n");
        map.Dependents["src/Frete/Tabela.cs"] = ([("interno/Usa.cs", "uses"), ("docs/chave.md", "uses"), ("src/Apagado.cs", "uses"), ("src/Pedidos/Fechamento.cs", "uses")], false);

        await AssertSameAsLegacy(map, "Tabela");
    }

    [Fact]
    public async Task Lista_cortada_pelo_indice_e_o_proprio_arquivo_como_dependente_dizem_o_mesmo()
    {
        var map = Known();
        map.Dependents["src/Frete/Tabela.cs"] = ([("src/Frete/Tabela.cs", "uses"), ("src/Pedidos/Fechamento.cs", "uses")], true);

        await AssertSameAsLegacy(map, "Tabela");
    }

    [Fact]
    public async Task Nome_declarado_em_dois_arquivos_e_nome_generico_de_arquivo_dizem_o_mesmo()
    {
        var map = Known();
        _project.Write("src/Outro/Tabela.cs", Tabela.Replace("Loja.Frete", "Loja.Outro"));
        map.Definitions["tabela"] = [("src/Frete/Tabela.cs", 3, "Tabela"), ("src/Outro/Tabela.cs", 3, "Tabela")];
        map.Dependents["src/Outro/Tabela.cs"] = ([("src/Pedidos/Cotacao.cs", "imports")], false);
        await AssertSameAsLegacy(map, "Tabela");

        _project.Write("src/index.ts", "export const a = 1;\n");
        _project.Write("src/app.ts", "import { a } from './index';\nexport const b = a;\n");
        map.Dependents["src/index.ts"] = ([("src/app.ts", "imports")], false);
        await AssertSameAsLegacy(map, "src/index.ts");
    }

    [Fact]
    public async Task Alvo_que_nao_existe_ou_sem_indice_dizem_o_mesmo()
    {
        await AssertSameAsLegacy(Known(), "Inexistente");
        await AssertSameAsLegacy(Known(), "src/Nada/Mesmo.cs");
        await AssertSameAsLegacy(new FakeMap { Indexed = false }, "Tabela");
    }

    [Fact]
    public async Task O_motor_antigo_sem_reach_cai_no_mesmo_texto_de_mapa_sem_resposta()
    {
        Known();
        var absent = new FakeMap { ReachMissing = true, Definitions = { ["tabela"] = [("src/Frete/Tabela.cs", 3, "Tabela")] } };
        var workspace = Workspace();
        var projectId = workspace.Authorize(_project.Root).Project!.ProjectId;

        var report = await new ProjectImpact(_files, absent, _project.DataDir).AnalyzeAsync(workspace, projectId, "Tabela", ProjectImpact.DefaultLimit, CancellationToken.None);

        Assert.True(report.Indexed);
        Assert.Empty(report.Dependents);
        Assert.Equal("O mapa estrutural não respondeu: só há menções por texto.", report.Limitations[0]);
        Assert.NotEmpty(report.Reach.BlindSpots);
    }

    // Com o Python de verdade: o índice que o aplicativo monta e o reach que o motor responde dão o que a lista de dependentes dava.
    [Fact]
    public async Task Com_o_motor_de_verdade_o_padrao_devolve_o_que_a_lista_de_dependentes_devolvia()
    {
        _project.Write("src/Frete/Tabela.cs", Tabela);
        _project.Write("src/Pedidos/Fechamento.cs", Fechamento);
        _project.Write("src/Pedidos/Cotacao.cs", Cotacao);
        _project.Write("tests/TabelaTests.cs", TabelaTests);
        _project.Write("src/Relatorios/Resumo.cs", "namespace Loja.Relatorios;\n\npublic class Resumo\n{\n    public string Texto => \"sem relacao\";\n}\n");
        _project.Write("src/Web/index.ts", "export const a = 1;\n");
        _project.Write("src/Web/app.ts", "import { a } from './index';\nexport const b = a;\n");
        var runtime = new LoopbackAiRuntime();
        try
        {
            var projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;
            var sources = new JsonArray(KnowledgeSources.Select(_files.Open(_project.Root), new Dictionary<string, string>())
                .Select(source => (JsonNode)new JsonObject { ["path"] = source.Path, ["hash"] = source.Hash, ["text"] = source.Text }).ToArray());
            await runtime.PreviewContextAsync(new JsonObject
            {
                ["schema"] = "ai.context.preview.v1", ["projectId"] = projectId, ["goal"] = "frete",
                ["context"] = new JsonObject { ["stacks"] = new JsonArray(), ["knowledgeRoot"] = _project.DataDir, ["sources"] = sources }
            }, CancellationToken.None);

            foreach (var target in new[] { "Tabela", "src/Frete/Tabela.cs", "Fechamento", "tests/TabelaTests.cs", "src/Web/index.ts", "Resumo", "Inexistente" })
                await AssertSameAsLegacy(runtime, target);
        }
        finally
        {
            await runtime.ShutdownAsync();
        }
    }
}
