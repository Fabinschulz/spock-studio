using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Mcp;
using static Mariliz.Application.Tests.Support.AttentionSamples;

namespace Mariliz.Application.Tests;

// A regressão da versão 3 da spock_impact. As fixtures em contracts/fixtures/mcp foram gravadas com o código da versão 3 (o contrato e a resposta inteira, texto e JSON, de
// cada pedido abaixo) e este teste não as regrava: quem não pede 'entryPoints' nem 'capabilities' tem de receber, da versão 4, a mesma resposta byte a byte.
public sealed class McpImpactVersionThreeTests : IDisposable
{
    private const string Tabela = "src/Frete/Tabela.cs";
    private const string Fechamento = "src/Pedidos/Fechamento.cs";
    private const string Cotacao = "src/Pedidos/Cotacao.cs";
    private const string Relatorio = "src/Relatorios/Relatorio.cs";
    private const string Teste = "tests/TabelaTests.cs";
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _audit = new();

    public void Dispose() => _project.Dispose();

    // Todo pedido que a versão 3 aceitava e que muda o caminho da resposta: o padrão, o arquivo como alvo, a travessia, os testes, o piso, a atenção e o alvo que não existe.
    public static TheoryData<string, string> Requests => new()
    {
        { "um-salto", """{ "target": "Tabela" }""" },
        { "arquivo-como-alvo", """{ "target": "src/Frete/Tabela.cs" }""" },
        { "limite-menor-que-a-lista", """{ "target": "Tabela", "limit": 1 }""" },
        { "dois-saltos-com-testes", """{ "target": "Tabela", "depth": 2, "include": ["tests"] }""" },
        { "so-relacoes-explicitas", """{ "target": "Tabela", "depth": 3, "minConfidence": "extracted" }""" },
        { "com-atencao", """{ "target": "Tabela", "include": ["attention"] }""" },
        { "testes-e-atencao", """{ "target": "Tabela", "depth": 2, "include": ["tests", "attention"] }""" },
        { "alvo-que-nao-existe", """{ "target": "NaoExiste" }""" }
    };

    private static string FixturePath(string name) => ContractFiles.Path_("fixtures", "mcp", name);

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private McpServer Server(IKnowledgeSearchRuntime search) => new("1.2.3", new ProjectContextTools(
        Workspace, new TestFilesFactory(), new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(_project.DataDir),
        new FileDecisionStore(_project.DataDir), _project.Root, McpScope.For(_project.Root), search, _project.DataDir, _audit).Tools());

    // Tabela <- Fechamento <- Relatorio, Tabela <- Cotacao (relação inferida) e TabelaTests; a atenção responde sobre três deles.
    private FakeAttentionEngine Engine()
    {
        _project.Write(Tabela, "namespace Loja.Frete;\n\npublic class Tabela\n{\n}\n");
        foreach (var (path, name, uses) in new[] { (Fechamento, "Fechamento", "Tabela"), (Cotacao, "Cotacao", "Tabela"), (Relatorio, "Relatorio", "Fechamento"), (Teste, "TabelaTests", "Tabela") })
            _project.Write(path, $"// 1\n// 2\n// 3\n// 4\n// 5\nnamespace Loja;\npublic class {name} {{ var x = new {uses}(); }}\n// 8\n");
        Workspace().Authorize(_project.Root);
        var map = new FakeMap
        {
            Definitions = { ["tabela"] = [(Tabela, 3, "Tabela")] },
            Dependents =
            {
                [Tabela] = ([(Teste, "tests"), (Fechamento, "uses"), (Cotacao, "uses")], false),
                [Fechamento] = ([(Relatorio, "imports")], false)
            },
            Confidence = { [(Tabela, Cotacao)] = MapConfidence.Inferred }
        };
        var engine = new FakeAttentionEngine(map);
        engine.Entries.AddRange(
        [
            Entry(Tabela, "src/Frete", "alta atenção", ("centrality", "12 dependentes diretos"), ("churn", "6 commits em 90 dias")),
            Entry(Fechamento, "src/Pedidos", "baixa", ("size", "700 linhas")),
            Entry(Cotacao, "src/Pedidos", "baixa")
        ]);
        return engine;
    }

    // O id e o nome do projeto vêm da pasta temporária de cada execução: trocados por um nome fixo, o resto da resposta é comparável.
    private JsonObject Answer(string arguments)
    {
        var result = McpWire.Exchange(Server(Engine()), McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = ImpactTool.Name, ["arguments"] = JsonNode.Parse(arguments) }))[^1]["result"]!.AsObject();
        Assert.False(result["isError"]!.GetValue<bool>(), result.ToJsonString());
        var structured = (JsonObject)result["structuredContent"]!.DeepClone();
        var (id, name) = (structured["projectId"]!.GetValue<string>(), structured["name"]!.GetValue<string>());
        structured["projectId"] = "p-000000000000";
        structured["name"] = "projeto";
        return new JsonObject
        {
            ["arguments"] = JsonNode.Parse(arguments),
            ["text"] = result["content"]![0]!["text"]!.GetValue<string>().Replace(id, "p-000000000000").Replace(name, "projeto"),
            ["structuredContent"] = structured
        };
    }

    [Theory]
    [MemberData(nameof(Requests))]
    public void Sem_os_campos_novos_a_resposta_e_a_que_a_versao_tres_dava_texto_e_json(string name, string arguments)
    {
        var recorded = File.ReadAllText(FixturePath($"spock_impact.v3--{name}.json")).ReplaceLineEndings("\n").TrimEnd();

        var answer = Answer(arguments);

        Assert.Equal(recorded, answer.ToJsonString(Pretty).ReplaceLineEndings("\n"));
        Assert.Null(answer["structuredContent"]!["entryPoints"]);
        Assert.DoesNotContain("## Pontos de entrada", answer["text"]!.GetValue<string>());
    }

    [Theory]
    [MemberData(nameof(Requests))]
    public void A_resposta_sem_os_campos_novos_vale_no_contrato_da_versao_tres_e_no_de_agora(string name, string arguments)
    {
        var structured = Answer(arguments)["structuredContent"];

        Assert.True(ContractFiles.IsValid(ContractFiles.SchemaFromPath(FixturePath("spock_impact.v3.output.schema.json")), structured), name);
        McpContracts.AssertValid(ImpactTool.Name, structured);
    }

    [Theory]
    [MemberData(nameof(Requests))]
    public void O_pedido_da_versao_tres_continua_aceito_pelo_contrato_de_entrada(string name, string arguments)
    {
        var request = JsonNode.Parse(arguments);

        Assert.True(ContractFiles.IsValid(ContractFiles.SchemaFromPath(FixturePath("spock_impact.v3.input.schema.json")), request), name);
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", McpContracts.FileName(ImpactTool.Name, McpContracts.Input)), request), name);
    }

    [Fact]
    public void A_saida_da_versao_quatro_e_a_da_tres_mais_um_campo_opcional()
    {
        var before = JsonNode.Parse(File.ReadAllText(FixturePath("spock_impact.v3.output.schema.json")))!.AsObject();
        var now = (JsonObject)ImpactTool.Schema().DeepClone();
        before.Remove("$schema");
        before.Remove("$id");

        Assert.True(now["properties"]!.AsObject().Remove("entryPoints"), "A versão 4 declara entryPoints.");

        Assert.True(JsonNode.DeepEquals(before, now), "Fora entryPoints, o schema de saída da versão 4 tem de ser o da versão 3.");
        Assert.DoesNotContain("entryPoints", ImpactTool.Schema()["required"]!.AsArray().Select(item => item!.GetValue<string>()));
    }

    [Fact]
    public void A_entrada_da_versao_quatro_so_muda_o_include_e_aceita_o_que_a_tres_aceitava()
    {
        var before = JsonNode.Parse(File.ReadAllText(FixturePath("spock_impact.v3.input.schema.json")))!.AsObject();
        var now = (JsonObject)ImpactTool.Info.InputSchema.DeepClone();
        before.Remove("$schema");
        before.Remove("$id");
        var includedBefore = Values(before["properties"]!["include"]!);
        var includedNow = Values(now["properties"]!["include"]!);
        before["properties"]!.AsObject().Remove("include");
        now["properties"]!.AsObject().Remove("include");

        Assert.True(JsonNode.DeepEquals(before, now), "Fora include, o schema de entrada da versão 4 tem de ser o da versão 3.");
        Assert.Equal(["tests", "attention"], includedBefore);
        Assert.Equal(["tests", "attention", "entryPoints", "capabilities"], includedNow);
        Assert.Equal(4, ImpactTool.Info.ContractVersion);
    }

    private static List<string> Values(JsonNode include) => [.. include["items"]!["enum"]!.AsArray().Select(item => item!.GetValue<string>())];
}
