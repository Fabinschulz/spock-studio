using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Tests.Support;
using static Mariliz.Application.Tests.Support.AttentionSamples;

namespace Mariliz.Application.Tests;

// O pedido e a resposta do attention: o que o cliente monta, entende, ignora e recusa. O motor falso devolve o JSON; nada aqui sobe o Python.
public class ProjectAttentionTests
{
    private const string Project = "p-aaaaaaaaaaaa";

    private static FakeAttentionEngine Engine() => new()
    {
        Entries =
        {
            Entry("src/Loja/Pedido.cs", "src/Loja", "alta atenção", ("centrality", "12 dependentes diretos"), ("cycle", "faz parte de um grupo de 2 arquivos"), ("untested", "nenhum teste aponta para ele")),
            Entry("src/Loja/Frete.cs", "src/Loja", "média", ("churn", "alterado 6 vezes em 90 dias")),
            Entry("src/Dados/Repo.cs", "src/Dados", "baixa", ("size", "820 linhas"))
        }
    };

    private static async Task<AttentionMap?> Ask(FakeAttentionEngine engine, AttentionQuery? query = null, string[]? paths = null) =>
        await new ProjectStructureMap(engine, "C:/dados").AttentionAsync(Project, CancellationToken.None, query, paths);

    private static JsonObject Graph(FakeAttentionEngine engine) => (JsonObject)engine.Requests.Single()["graph"]!;

    [Fact]
    public async Task O_pedido_padrao_pergunta_pelo_projeto_inteiro_com_o_teto_a_vista()
    {
        var engine = Engine();

        await Ask(engine);

        var graph = Graph(engine);
        Assert.Equal("attention", graph["op"]!.GetValue<string>());
        Assert.Null(graph["paths"]);
        var options = (JsonObject)graph["attention"]!;
        Assert.Equal(AttentionQuery.DefaultTop, options["top"]!.GetValue<int>());
        Assert.Null(options["module"]);
        Assert.Null(options["signal"]);
    }

    [Fact]
    public async Task Modulo_sinal_e_top_vao_no_pedido_e_o_top_e_aparado_ao_teto()
    {
        var engine = Engine();

        await Ask(engine, new AttentionQuery("src/Loja", 5000, AttentionSignals.Cycle));

        var options = (JsonObject)Graph(engine)["attention"]!;
        Assert.Equal(("src/Loja", AttentionQuery.TopCeiling, "cycle"), (options["module"]!.GetValue<string>(), options["top"]!.GetValue<int>(), options["signal"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Os_arquivos_pedidos_viram_caminhos_e_aparecem_mesmo_sem_sinal()
    {
        var engine = Engine();

        var map = await Ask(engine, paths: ["src/Loja/Frete.cs", "src/Loja/Frete.cs"]);

        Assert.Equal(["src/Loja/Frete.cs"], ((JsonArray)Graph(engine)["paths"]!).Select(node => node!.GetValue<string>()));
        Assert.NotNull(map);
        Assert.Equal("files", map.Scope.Kind);
        Assert.Equal("src/Loja/Frete.cs", Assert.Single(map.Entries).File);
    }

    [Fact]
    public async Task Lista_de_arquivos_vazia_vale_como_sem_lista()
    {
        var engine = Engine();

        await Ask(engine, paths: []);

        Assert.Null(Graph(engine)["paths"]);
    }

    [Theory]
    [InlineData("sinal", "")]
    [InlineData("", "src/Loja/../x")]
    [InlineData("", "")]
    public async Task Pedido_fora_do_contrato_e_erro_de_quem_chama_e_nada_sai_para_o_motor(string signal, string path)
    {
        var engine = Engine();
        var query = new AttentionQuery(Signal: signal);

        if (signal.Length > 0) await Assert.ThrowsAsync<ArgumentException>(() => Ask(engine, query));
        else if (path.Length > 0) await Assert.ThrowsAsync<ArgumentException>(() => Ask(engine, paths: [path]));
        else await Assert.ThrowsAsync<ArgumentException>(() => Ask(engine, new AttentionQuery(new string('m', AttentionQuery.MaxModule + 1))));

        Assert.Empty(engine.Requests);
    }

    [Fact]
    public async Task Modulo_junto_de_arquivos_e_recusado()
    {
        var engine = Engine();

        await Assert.ThrowsAsync<ArgumentException>(() => Ask(engine, new AttentionQuery("src/Loja"), ["src/Loja/Frete.cs"]));

        Assert.Empty(engine.Requests);
    }

    [Fact]
    public async Task A_resposta_completa_vira_a_lista_tipada_com_faixa_sinais_regra_corte_e_pontos_cegos()
    {
        var engine = Engine();

        var map = await Ask(engine, new AttentionQuery(Top: 2));

        Assert.NotNull(map);
        Assert.Equal((12, "project"), (map.GraphRevision, map.Scope.Kind));
        Assert.Equal(["src/Loja/Pedido.cs", "src/Loja/Frete.cs"], map.Entries.Select(entry => entry.File));
        var first = map.Entries[0];
        Assert.Equal((AttentionBands.High, "src/Loja"), (first.Band, first.Module));
        Assert.Equal([AttentionSignals.Centrality, AttentionSignals.Cycle, AttentionSignals.Untested], first.Signals.Select(signal => signal.Name));
        Assert.All(first.Signals, signal => Assert.NotEmpty(signal.Rule));
        Assert.Contains("Neste arquivo: centrality, cycle, untested", first.RuleText);
        Assert.Equal(new AttentionCut(3, 1, 0), map.Cut);
        Assert.Equal(AttentionBands.All.Order(StringComparer.Ordinal), map.Rules.Bands.Select(band => band.Band).Order(StringComparer.Ordinal));
        Assert.Contains(map.BlindSpots, spot => spot.Kind == AttentionBlindSpotKinds.Dependencies);
        Assert.NotEmpty(map.Limitations);
        Assert.Null(map.Measured!.History);
    }

    [Fact]
    public async Task Indice_que_nao_existe_e_resposta_nula()
    {
        var engine = Engine();
        engine.Indexed = false;

        Assert.Null(await Ask(engine));
    }

    [Theory]
    [InlineData("sem_ponto_cego")]
    [InlineData("sem_limite")]
    [InlineData("faixa_fora_do_vocabulario")]
    [InlineData("sinal_fora_do_vocabulario")]
    [InlineData("escopo_desconhecido")]
    [InlineData("revisao_ausente")]
    [InlineData("regra_do_sinal_vazia")]
    [InlineData("hora_invalida")]
    public async Task Resposta_fora_do_contrato_e_recusada_inteira_em_vez_de_descartar_um_arquivo(string defect)
    {
        var engine = Engine();
        engine.Tamper = answer =>
        {
            switch (defect)
            {
                case "sem_ponto_cego": answer["blindSpots"] = new JsonArray(); break;
                case "sem_limite": answer["limitations"] = new JsonArray(); break;
                case "faixa_fora_do_vocabulario": answer["attention"]![0]!["band"] = "crítica"; break;
                case "sinal_fora_do_vocabulario": answer["attention"]![0]!["signals"]![0]!["name"] = "humor"; break;
                case "escopo_desconhecido": answer["scope"]!["kind"] = "tudo"; break;
                case "revisao_ausente": answer.Remove("graphRevision"); break;
                case "regra_do_sinal_vazia": answer["attention"]![0]!["signals"]![0]!["rule"] = " "; break;
                case "hora_invalida": answer["generatedAt"] = "ontem"; break;
            }
        };

        Assert.Null(await Ask(engine));
    }

    [Fact]
    public async Task Campo_novo_do_motor_nao_derruba_a_leitura()
    {
        var engine = Engine();
        engine.Tamper = answer =>
        {
            answer["campoNovo"] = "x";
            answer["attention"]![0]!["outro"] = 1;
        };

        Assert.NotNull(await Ask(engine));
    }

    // Os vocabulários do cliente são escritos à mão e ficam presos ao motor por estes testes.
    private static string Python(params string[] path) => File.ReadAllText(Path.Combine([ContractFiles.Root, "intelligence", .. path]));

    private static List<string> Values(Type type) =>
        [.. type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!)];

    [Fact]
    public void As_faixas_e_os_sinais_sao_os_do_motor_na_mesma_ordem()
    {
        var attention = Python("knowledge", "analysis", "attention.py");
        var bands = new[] { "LOW", "MEDIUM", "HIGH" }.Select(name => Regex.Match(attention, $"^{name} = \"([^\"]+)\"$", RegexOptions.Multiline).Groups[1].Value).ToList();
        var contract = Python("contracts", "messages.py");
        var signals = Regex.Match(contract, @"^ATTENTION_SIGNALS = \((.+)\)$", RegexOptions.Multiline).Groups[1].Value.Split(',').Select(item => item.Trim().Trim('"')).ToList();

        Assert.Equal(bands, AttentionBands.All);
        Assert.Equal(signals, AttentionSignals.All);
        var informative = Regex.Match(attention, @"^INFORMATIVE = frozenset\(\{(.+)\}\)$", RegexOptions.Multiline).Groups[1].Value.Split(',').Select(item => item.Trim()).ToList();
        Assert.Equal(informative.Select(name => name.ToLowerInvariant()).Order(StringComparer.Ordinal), AttentionSignals.Informative.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Os_limites_do_pedido_sao_os_do_contrato_do_motor()
    {
        var contract = Python("contracts", "messages.py");
        int Limit(string name) => int.Parse(Regex.Match(contract, $@"^{name} = (\d+)$", RegexOptions.Multiline).Groups[1].Value);

        Assert.Equal((AttentionQuery.DefaultTop, AttentionQuery.TopCeiling, AttentionQuery.MaxModule), (Limit("ATTENTION_DEFAULT_TOP"), Limit("ATTENTION_MAX_TOP"), Limit("ATTENTION_MAX_MODULE")));
    }

    [Fact]
    public void Os_pontos_cegos_de_atencao_do_cliente_existem_no_motor_exceto_o_da_janela_de_divida()
    {
        var engine = Python("knowledge", "analysis", "quality.py") + Python("knowledge", "analysis", "survey.py");
        var declared = Regex.Matches(engine, "^[A-Z_]+ = \"([a-z_]+)\"$", RegexOptions.Multiline).Select(match => match.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

        Assert.All(Values(typeof(AttentionBlindSpotKinds)).Where(kind => kind != AttentionBlindSpotKinds.DebtWindow), kind => Assert.Contains(kind, declared));
        Assert.DoesNotContain(AttentionBlindSpotKinds.DebtWindow, declared);
    }

    [Fact]
    public void A_confianca_de_cada_sinal_e_classe_e_so_churn_e_violacao_sao_fatos()
    {
        Assert.All(AttentionSignals.All, signal => Assert.Contains(AttentionSignals.Confidence(signal), new[] { MapConfidence.Extracted, MapConfidence.Inferred }));
        Assert.Equal(
            [AttentionSignals.Churn, AttentionSignals.Violation],
            AttentionSignals.All.Where(signal => AttentionSignals.Confidence(signal) == MapConfidence.Extracted).Order(StringComparer.Ordinal));
    }
}

