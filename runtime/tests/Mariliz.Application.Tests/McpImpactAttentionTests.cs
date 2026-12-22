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

// spock_impact na versão 3: include "attention" acrescenta a faixa e os sinais do alvo e dos arquivos listados. Sem o pedido, a resposta é a da versão 2.
public sealed class McpImpactAttentionTests : IDisposable
{
    private const string Tabela = "src/Frete/Tabela.cs";
    private const string Fechamento = "src/Pedidos/Fechamento.cs";
    private const string Cotacao = "src/Pedidos/Cotacao.cs";
    private const string Teste = "tests/TabelaTests.cs";
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _audit = new();

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private McpServer Server(IKnowledgeSearchRuntime search) => new("1.2.3", new ProjectContextTools(
        Workspace, new TestFilesFactory(), new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(_project.DataDir),
        new FileDecisionStore(_project.DataDir), _project.Root, McpScope.For(_project.Root), search, _project.DataDir, _audit).Tools());

    private static JsonObject Impact(McpServer server, JsonObject arguments) =>
        McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = ImpactTool.Name, ["arguments"] = arguments }))[^1]["result"]!.AsObject();

    private static string TextOf(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    private static JsonObject Valid(JsonObject result)
    {
        Assert.False(result["isError"]!.GetValue<bool>(), TextOf(result));
        McpContracts.AssertValid(ImpactTool.Name, result["structuredContent"]);
        return result["structuredContent"]!.AsObject();
    }

    // Tabela <- Fechamento, Cotacao e TabelaTests; o motor de atenção responde sobre os arquivos pedidos e devolve o resto do projeto ao FakeMap.
    private (FakeAttentionEngine Engine, FakeMap Map) Chain()
    {
        _project.Write(".gitignore", "gerado/\n");
        _project.Write(Tabela, "namespace Loja.Frete;\n\npublic class Tabela\n{\n}\n");
        foreach (var (path, name) in new[] { (Fechamento, "Fechamento"), (Cotacao, "Cotacao"), (Teste, "TabelaTests") })
            _project.Write(path, $"// 1\n// 2\n// 3\n// 4\n// 5\nnamespace Loja;\npublic class {name} {{ var x = new Tabela(); }}\n// 8\n");
        Workspace().Authorize(_project.Root);
        var map = new FakeMap
        {
            Definitions = { ["tabela"] = [(Tabela, 3, "Tabela")] },
            Dependents = { [Tabela] = ([(Teste, "tests"), (Fechamento, "uses"), (Cotacao, "uses")], false) }
        };
        var engine = new FakeAttentionEngine(map);
        engine.Entries.AddRange(
        [
            Entry(Tabela, "src/Frete", "alta atenção", ("centrality", "12 dependentes diretos"), ("churn", "6 commits em 90 dias"), ("untested", "tem dependentes e nenhum teste direto")),
            Entry(Fechamento, "src/Pedidos", "baixa", ("size", "700 linhas")),
            Entry(Cotacao, "src/Pedidos", "baixa")
        ]);
        return (engine, map);
    }

    [Fact]
    public void Sem_o_pedido_a_resposta_e_a_da_versao_dois_e_o_motor_de_atencao_nem_e_perguntado()
    {
        var (engine, _) = Chain();

        var result = Impact(Server(engine), new JsonObject { ["target"] = "Tabela" });

        var structured = Valid(result);
        Assert.Null(structured["attention"]);
        Assert.Null(structured["attentionRules"]);
        Assert.DoesNotContain("## Atenção", TextOf(result));
        Assert.Empty(engine.Requests);
        Assert.Equal(3, ImpactTool.Info.ContractVersion);
    }

    [Fact]
    public void Com_o_pedido_o_alvo_e_os_listados_trazem_faixa_sinais_e_a_regra_de_cada_sinal_numa_pergunta_so()
    {
        var (engine, _) = Chain();

        var result = Impact(Server(engine), new JsonObject { ["target"] = "Tabela", ["include"] = new JsonArray("attention") });

        var structured = Valid(result);
        var attention = structured["attention"]!.AsArray().ToDictionary(item => item!["file"]!.GetValue<string>(), item => item!);
        Assert.Equal("alta atenção", attention[Tabela]["band"]!.GetValue<string>());
        Assert.Equal(["centrality", "churn", "untested"], attention[Tabela]["signals"]!.AsArray().Select(signal => signal!["name"]!.GetValue<string>()));
        Assert.Equal("baixa", attention[Cotacao]["band"]!.GetValue<string>());
        Assert.Empty(attention[Cotacao]["signals"]!.AsArray());
        var rules = structured["attentionRules"]!.AsArray().Select(rule => rule!["name"]!.GetValue<string>()).Order().ToList();
        Assert.Equal(["centrality", "churn", "size", "untested"], rules);
        Assert.Contains("## Atenção", TextOf(result));
        Assert.Contains($"{Tabela} [alta atenção]", TextOf(result));
        var asked = Assert.Single(engine.Requests)["graph"]!;
        Assert.Contains(Tabela, asked["paths"]!.AsArray().Select(item => item!.GetValue<string>()));
        Assert.Contains(Fechamento, asked["paths"]!.AsArray().Select(item => item!.GetValue<string>()));
    }

    [Fact]
    public void O_resto_da_resposta_e_o_mesmo_com_e_sem_o_pedido()
    {
        var (engine, _) = Chain();
        var server = Server(engine);

        var plain = Valid(Impact(server, new JsonObject { ["target"] = "Tabela" }));
        var with = Valid(Impact(server, new JsonObject { ["target"] = "Tabela", ["include"] = new JsonArray("attention") }));

        with.Remove("attention");
        with.Remove("attentionRules");
        // Os pontos cegos do motor de atenção entram a mais, sem repetir os que a travessia já disse; o resto é igual.
        Assert.Equal(plain["dependents"]!.ToJsonString(), with["dependents"]!.ToJsonString());
        Assert.Equal(plain["target"]!.ToJsonString(), with["target"]!.ToJsonString());
        Assert.Equal(plain["total"]!.ToJsonString(), with["total"]!.ToJsonString());
    }

    [Fact]
    public void O_arquivo_que_as_regras_do_projeto_barram_nao_aparece_na_atencao()
    {
        var (engine, _) = Chain();
        _project.Write("gerado/Saida.cs", "namespace Loja;\npublic class Saida { }\n");
        engine.Entries.Add(Entry("gerado/Saida.cs", "gerado", "média", ("cycle", "em ciclo")));
        engine.Entries[1]["signals"]![0]!["value"] = "700 linhas, perto de gerado/Saida.cs";

        var structured = Valid(Impact(Server(engine), new JsonObject { ["target"] = "Tabela", ["include"] = new JsonArray("attention") }));

        Assert.DoesNotContain(structured["attention"]!.AsArray(), item => item!["file"]!.GetValue<string>() == "gerado/Saida.cs");
        var fechamento = structured["attention"]!.AsArray().Single(item => item!["file"]!.GetValue<string>() == Fechamento);
        Assert.Equal(AttentionView.Redacted, fechamento["signals"]![0]!["value"]!.GetValue<string>());
    }

    [Fact]
    public void Se_o_motor_de_atencao_nao_responde_a_atencao_vem_vazia_e_dita_nas_limitacoes_sem_derrubar_o_impacto()
    {
        var (engine, _) = Chain();
        engine.Tamper = answer => answer.Remove("blindSpots");

        var result = Impact(Server(engine), new JsonObject { ["target"] = "Tabela", ["include"] = new JsonArray("attention") });

        var structured = Valid(result);
        Assert.Empty(structured["attention"]!.AsArray());
        Assert.Contains(structured["limitations"]!.AsArray(), item => item!.GetValue<string>().Contains("atenção dos arquivos não foi calculada"));
        Assert.NotEmpty(structured["dependents"]!.AsArray());
    }

    [Fact]
    public void Junto_de_tests_os_dois_pedidos_valem_e_um_nome_fora_do_vocabulario_continua_sendo_erro()
    {
        var (engine, _) = Chain();
        var server = Server(engine);

        var both = Valid(Impact(server, new JsonObject { ["target"] = "Tabela", ["include"] = new JsonArray("tests", "attention") }));
        var invalid = Impact(server, new JsonObject { ["target"] = "Tabela", ["include"] = new JsonArray("attention", "risco") });

        Assert.NotNull(both["attention"]);
        Assert.NotNull(both["tests"]);
        Assert.True(invalid["isError"]!.GetValue<bool>());
        Assert.Contains("'include'", TextOf(invalid));
    }

    [Fact]
    public void Nenhum_campo_da_atencao_do_impacto_e_nota_ou_probabilidade()
    {
        var (engine, _) = Chain();

        var structured = Valid(Impact(Server(engine), new JsonObject { ["target"] = "Tabela", ["include"] = new JsonArray("attention") }));

        McpBrainAttentionTests.AssertNoProbability(structured["attention"], "$.attention");
        McpBrainAttentionTests.AssertNoProbability(structured["attentionRules"], "$.attentionRules");
        Assert.NotEmpty(structured["blindSpots"]!.AsArray());
    }
}
