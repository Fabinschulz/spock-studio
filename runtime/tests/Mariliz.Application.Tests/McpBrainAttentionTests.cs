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

// spock_brain_critical e spock_brain_debt: a ordem de atenção e a dívida por regra, do motor falso do attention, pelo servidor MCP inteiro (vínculo, regras de
// conhecimento, envelope e contrato). O cliente do motor está em ProjectAttentionTests.
public sealed class McpBrainAttentionTests : IDisposable
{
    private const string Fechamento = "src/Pedidos/Fechamento.cs";
    private const string Tabela = "src/Frete/Tabela.cs";
    private const string Gerado = "gerado/Saida.cs";
    private const string Sumiu = "src/Sumiu.cs";
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _audit = new();

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private McpServer Server(IKnowledgeSearchRuntime? search) => new("1.2.3", new ProjectContextTools(
        Workspace, new TestFilesFactory(), new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(_project.DataDir),
        new FileDecisionStore(_project.DataDir), _project.Root, McpScope.For(_project.Root), search, _project.DataDir, _audit).Tools());

    private static JsonObject Call(McpServer server, string tool, JsonObject arguments) =>
        McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments }))[^1]["result"]!.AsObject();

    private static string TextOf(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    private static JsonObject Valid(string tool, JsonObject result)
    {
        Assert.False(result["isError"]!.GetValue<bool>(), TextOf(result));
        McpContracts.AssertValid(tool, result["structuredContent"]);
        return result["structuredContent"]!.AsObject();
    }

    // Quatro arquivos com sinal: dois que existem e passam, um no .gitignore e um que saiu do disco.
    private FakeAttentionEngine Engine()
    {
        _project.Write(".gitignore", "gerado/\n");
        _project.Write(Fechamento, "namespace Loja;\npublic class Fechamento { }\n");
        _project.Write(Tabela, "namespace Loja;\npublic class Tabela { }\n");
        _project.Write(Gerado, "namespace Loja;\npublic class Saida { }\n");
        Workspace().Authorize(_project.Root);
        var engine = new FakeAttentionEngine();
        engine.Entries.AddRange(
        [
            Entry(Fechamento, "src/Pedidos", "alta atenção", ("cycle", "em ciclo com src/Frete/Tabela.cs"), ("violation", "pedidos usa frete, que a arquitetura proíbe"), ("untested", "7 dependentes e nenhum teste direto")),
            Entry(Gerado, "gerado", "média", ("cycle", "em ciclo com src/Pedidos/Fechamento.cs"), ("size", "900 linhas")),
            Entry(Tabela, "src/Frete", "média", ("churn", "6 commits em 90 dias"), ("size", "1200 linhas"), ("complexity", "complexidade 41")),
            Entry(Sumiu, "src", "baixa", ("untested", "2 dependentes e nenhum teste direto"))
        ]);
        return engine;
    }

    [Theory]
    [InlineData(BrainAttentionTools.CriticalName)]
    [InlineData(BrainAttentionTools.DebtName)]
    public void O_contrato_das_ferramentas_novas_esta_no_arquivo_versionado_na_versao_1(string tool)
    {
        var info = tool == BrainAttentionTools.CriticalName ? BrainAttentionTools.Critical : BrainAttentionTools.Debt;

        Assert.Equal(1, info.ContractVersion);
        McpContracts.AssertSchemaIsContract(tool, info.OutputSchema!, info.ContractVersion);
        McpContracts.AssertSchemaIsContract(tool, info.InputSchema, info.ContractVersion, McpContracts.Input);
    }

    [Fact]
    public void A_ordem_de_atencao_traz_faixa_sinais_regra_e_o_envelope_e_deixa_de_fora_o_que_as_regras_do_projeto_barram()
    {
        var engine = Engine();

        var result = Call(Server(engine), BrainAttentionTools.CriticalName, new JsonObject());

        var structured = Valid(BrainAttentionTools.CriticalName, result);
        var items = structured["result"]!["items"]!.AsArray();
        Assert.Equal([Fechamento, Tabela], items.Select(item => item!["file"]!.GetValue<string>()));
        Assert.Equal([1, 2], items.Select(item => item!["rank"]!.GetValue<int>()));
        Assert.Equal("alta atenção", items[0]!["band"]!.GetValue<string>());
        Assert.Equal(["cycle", "violation", "untested"], items[0]!["signals"]!.AsArray().Select(signal => signal!["name"]!.GetValue<string>()));
        Assert.Contains("alta atenção", items[0]!["ruleText"]!.GetValue<string>());
        // O arquivo do .gitignore e o que saiu do disco não são citados: só contados.
        Assert.Equal(2, structured["result"]!["withheld"]!.GetValue<int>());
        Assert.Equal(4, structured["result"]!["total"]!.GetValue<int>());
        var text = TextOf(result);
        Assert.DoesNotContain(Gerado, text);
        Assert.DoesNotContain(Sumiu, text);
        Assert.Contains("ficaram de fora", text);
        // As regras que valem aparecem uma vez, só as dos sinais que a lista traz.
        var rules = structured["result"]!["rules"]!;
        Assert.Equal(["churn", "complexity", "cycle", "size", "untested", "violation"], rules["signals"]!.AsArray().Select(rule => rule!["name"]!.GetValue<string>()).Order());
        Assert.Equal(["complexity", "size"], rules["informative"]!["signals"]!.AsArray().Select(name => name!.GetValue<string>()).Order());
        // O envelope.
        Assert.Equal(12, structured["graphRevision"]!.GetValue<int>());
        Assert.Equal("unknown", structured["indexState"]!.GetValue<string>());
        Assert.Equal("inferred", structured["confidence"]!.GetValue<string>());
        Assert.Equal([Fechamento, Tabela], structured["evidence"]!.AsArray().Select(item => item!["file"]!.GetValue<string>()));
        Assert.False(structured["stale"]!["checked"]!.GetValue<bool>());
        Assert.Equal(0, structured["cut"]!["omitted"]!.GetValue<int>());
        Assert.Single(engine.Requests);
        var asked = engine.Requests[0]["graph"]!["attention"]!;
        Assert.Equal(AttentionQuery.TopCeiling, asked["top"]!.GetValue<int>());
    }

    [Fact]
    public void O_top_e_o_escopo_recortam_e_o_corte_vem_dito_no_envelope_sem_pedir_outra_vez_ao_motor()
    {
        var engine = Engine();
        var server = Server(engine);

        var one = Valid(BrainAttentionTools.CriticalName, Call(server, BrainAttentionTools.CriticalName, new JsonObject { ["top"] = 1 }));
        var module = Valid(BrainAttentionTools.CriticalName, Call(server, BrainAttentionTools.CriticalName, new JsonObject { ["scope"] = "src/Frete" }));

        Assert.Equal([Fechamento], one["result"]!["items"]!.AsArray().Select(item => item!["file"]!.GetValue<string>()));
        Assert.Equal(3, one["cut"]!["byTotal"]!.GetValue<int>());
        Assert.Equal(3, one["cut"]!["omitted"]!.GetValue<int>());
        Assert.Equal([Tabela], module["result"]!["items"]!.AsArray().Select(item => item!["file"]!.GetValue<string>()));
        Assert.Equal("module", module["result"]!["scope"]!["kind"]!.GetValue<string>());
        Assert.Equal("src/Frete", module["result"]!["scope"]!["module"]!.GetValue<string>());
    }

    [Fact]
    public void A_divida_traz_as_cinco_regras_com_a_regra_e_o_motivo_de_cada_item_e_nenhuma_nota_unica()
    {
        var engine = Engine();

        var result = Call(Server(engine), BrainAttentionTools.DebtName, new JsonObject());

        var structured = Valid(BrainAttentionTools.DebtName, result);
        var groups = structured["result"]!["groups"]!.AsArray();
        Assert.Equal(["cycle", "violation", "untested", "size", "complexity"], groups.Select(group => group!["rule"]!.GetValue<string>()));
        var byRule = groups.ToDictionary(group => group!["rule"]!.GetValue<string>(), group => group!);
        var cycle = Assert.Single(byRule["cycle"]["items"]!.AsArray())!;
        Assert.Equal((Fechamento, "cycle", "em ciclo com src/Frete/Tabela.cs", "alta atenção"),
            (cycle["file"]!.GetValue<string>(), cycle["rule"]!.GetValue<string>(), cycle["reason"]!.GetValue<string>(), cycle["band"]!.GetValue<string>()));
        Assert.Equal(1, byRule["violation"]["total"]!.GetValue<int>());
        Assert.Equal([Tabela], byRule["size"]["items"]!.AsArray().Select(item => item!["file"]!.GetValue<string>()));
        Assert.True(byRule["size"]["informative"]!.GetValue<bool>());
        Assert.False(byRule["cycle"]["informative"]!.GetValue<bool>());
        Assert.All(groups, group => Assert.False(string.IsNullOrWhiteSpace(group!["ruleText"]!.GetValue<string>())));
        Assert.Equal(2, structured["result"]!["withheld"]!.GetValue<int>());
        var kinds = structured["blindSpots"]!.AsArray().Select(spot => spot!["kind"]!.GetValue<string>()).ToList();
        Assert.Contains(AttentionBlindSpotKinds.Dependencies, kinds);
        Assert.Contains("stale_unchecked", kinds);
        // Dependência desatualizada ou vulnerável não é regra de dívida: só ponto cego.
        Assert.DoesNotContain(groups, group => group!["rule"]!.GetValue<string>().Contains("depend"));
        Assert.Contains("Dependência desatualizada ou vulnerável", TextOf(result));
    }

    [Fact]
    public void Quando_o_motor_corta_a_ordem_a_divida_diz_que_olhou_so_os_primeiros()
    {
        var engine = Engine();
        engine.Tamper = answer =>
        {
            answer["cut"]!["total"] = 9;
            answer["cut"]!["omitted"] = 5;
        };

        var structured = Valid(BrainAttentionTools.DebtName, Call(Server(engine), BrainAttentionTools.DebtName, new JsonObject()));

        Assert.Equal(9, structured["result"]!["total"]!.GetValue<int>());
        Assert.Equal(4, structured["result"]!["examined"]!.GetValue<int>());
        Assert.Contains(structured["blindSpots"]!.AsArray(), spot => spot!["kind"]!.GetValue<string>() == AttentionBlindSpotKinds.DebtWindow);
    }

    [Fact]
    public void O_texto_de_um_sinal_que_cita_arquivo_barrado_e_trocado_pelo_aviso()
    {
        var engine = Engine();

        var structured = Valid(BrainAttentionTools.CriticalName, Call(Server(engine), BrainAttentionTools.CriticalName, new JsonObject()));

        // Fechamento cita src/Frete/Tabela.cs (existe, passa) e fica; um texto que cita gerado/Saida.cs não sairia.
        var fechamento = structured["result"]!["items"]![0]!["signals"]![0]!["value"]!.GetValue<string>();
        Assert.Contains("src/Frete/Tabela.cs", fechamento);

        engine.Entries[0]["signals"]![0]!["value"] = "em ciclo com gerado/Saida.cs";
        var again = Valid(BrainAttentionTools.CriticalName, Call(Server(engine), BrainAttentionTools.CriticalName, new JsonObject()));
        var value = again["result"]!["items"]![0]!["signals"]![0]!["value"]!.GetValue<string>();
        Assert.Equal(AttentionView.Redacted, value);
        Assert.DoesNotContain(Gerado, again.ToJsonString());
    }

    [Fact]
    public void Sem_indice_a_resposta_e_o_estado_e_nao_um_erro_e_o_ponto_cego_nunca_vem_vazio()
    {
        Engine();
        var engine = new FakeAttentionEngine { Indexed = false };

        foreach (var tool in new[] { BrainAttentionTools.CriticalName, BrainAttentionTools.DebtName })
        {
            var result = Call(Server(engine), tool, new JsonObject());

            var structured = Valid(tool, result);
            Assert.Equal("not_indexed", structured["indexState"]!.GetValue<string>());
            Assert.Null(structured["graphRevision"]);
            Assert.Null(structured["confidence"]);
            Assert.Contains(structured["blindSpots"]!.AsArray(), spot => spot!["kind"]!.GetValue<string>() == "not_indexed");
        }
    }

    [Fact]
    public void Resposta_fora_do_contrato_do_motor_vira_estado_e_nao_derruba_a_ferramenta()
    {
        var engine = Engine();
        engine.Tamper = answer => answer.Remove("blindSpots");

        var structured = Valid(BrainAttentionTools.CriticalName, Call(Server(engine), BrainAttentionTools.CriticalName, new JsonObject()));

        Assert.Empty(structured["result"]!["items"]!.AsArray());
        Assert.NotEmpty(structured["blindSpots"]!.AsArray());
    }

    [Theory]
    [InlineData("""{"top":0}""")]
    [InlineData("""{"top":51}""")]
    [InlineData("""{"scope":"../fora"}""")]
    [InlineData("""{"scope":"/abs"}""")]
    public void Pedido_fora_do_contrato_e_erro_de_quem_chama_e_o_motor_nem_e_perguntado(string arguments)
    {
        var engine = Engine();

        var result = Call(Server(engine), BrainAttentionTools.CriticalName, JsonNode.Parse(arguments)!.AsObject());

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Empty(engine.Requests);
    }

    [Fact]
    public void A_dívida_aceita_ate_vinte_itens_por_regra_e_a_ordem_de_atencao_ate_cinquenta()
    {
        var engine = Engine();
        var server = Server(engine);

        Assert.False(Call(server, BrainAttentionTools.DebtName, new JsonObject { ["top"] = 20 })["isError"]!.GetValue<bool>());
        Assert.True(Call(server, BrainAttentionTools.DebtName, new JsonObject { ["top"] = 21 })["isError"]!.GetValue<bool>());
        Assert.False(Call(server, BrainAttentionTools.CriticalName, new JsonObject { ["top"] = 50 })["isError"]!.GetValue<bool>());
    }

    [Fact]
    public void A_resposta_cabe_no_teto_de_texto_e_o_que_ficou_fora_vem_dito()
    {
        _project.Write(".gitignore", "gerado/\n");
        Workspace().Authorize(_project.Root);
        var engine = new FakeAttentionEngine();
        for (var i = 0; i < 60; i++)
        {
            var path = $"src/Modulo/Arquivo{i:D2}.cs";
            _project.Write(path, $"namespace Loja;\npublic class Arquivo{i:D2} {{ }}\n");
            engine.Entries.Add(Entry(path, "src/Modulo", "média", ("churn", new string('x', 120)), ("size", new string('y', 120))));
        }

        var result = Call(Server(engine), BrainAttentionTools.CriticalName, new JsonObject { ["top"] = 50 });

        var structured = Valid(BrainAttentionTools.CriticalName, result);
        var shown = structured["result"]!["items"]!.AsArray().Count;
        Assert.InRange(shown, 1, 49);
        Assert.True(TextOf(result).Length <= BrainAttentionTools.MaxChars, $"{TextOf(result).Length} caracteres");
        Assert.Equal(50 - shown, structured["cut"]!["byOutput"]!.GetValue<int>());
        Assert.Contains("Cortado", TextOf(result));
    }

    [Fact]
    public void Nenhum_campo_e_probabilidade_ou_nota_e_o_ponto_cego_esta_em_toda_resposta()
    {
        var engine = Engine();
        var server = Server(engine);
        var replies = new[]
        {
            Valid(BrainAttentionTools.CriticalName, Call(server, BrainAttentionTools.CriticalName, new JsonObject())),
            Valid(BrainAttentionTools.DebtName, Call(server, BrainAttentionTools.DebtName, new JsonObject())),
            Valid(BrainAttentionTools.CriticalName, Call(Server(new FakeAttentionEngine { Indexed = false }), BrainAttentionTools.CriticalName, new JsonObject()))
        };

        foreach (var structured in replies)
        {
            Assert.NotEmpty(structured["blindSpots"]!.AsArray());
            AssertNoProbability(structured, "$");
        }
    }

    // Nada de número fracionário nem de campo que se chame nota, risco ou probabilidade: a faixa é nome, a contagem é inteira.
    internal static void AssertNoProbability(JsonNode? node, string path)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, child) in obj)
                {
                    Assert.DoesNotMatch("(?i)prob|score|nota|risk|risco|likelihood|chance|percent", name);
                    AssertNoProbability(child, $"{path}.{name}");
                }
                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++) AssertNoProbability(array[i], $"{path}[{i}]");
                break;
            case JsonValue value when value.TryGetValue<double>(out var number) && value.GetValueKind() == System.Text.Json.JsonValueKind.Number:
                Assert.True(number == Math.Floor(number) && !value.ToJsonString().Contains('.'), $"{path}: número fracionário {value.ToJsonString()}");
                break;
        }
    }

    [Fact]
    public void As_duas_ferramentas_so_leem_e_a_trilha_guarda_os_arquivos_entregues_sem_o_conteudo()
    {
        var engine = Engine();

        Call(Server(engine), BrainAttentionTools.CriticalName, new JsonObject());

        var before = _project.Fingerprint();
        var (action, detail) = Assert.Single(_audit.Entries);
        Assert.Equal(ProjectContextTools.ReadAction, action);
        Assert.Contains(Fechamento, detail);
        Assert.Contains(Tabela, detail);
        Assert.DoesNotContain("public class", detail);
        Assert.DoesNotContain(Gerado, detail);
        Assert.True(BrainAttentionTools.Critical.ReadOnly && BrainAttentionTools.Debt.ReadOnly);
        Call(Server(engine), BrainAttentionTools.DebtName, new JsonObject());
        Assert.Equal(before, _project.Fingerprint());
    }
}
