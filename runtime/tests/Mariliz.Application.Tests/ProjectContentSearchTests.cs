using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Management;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// De ponta a ponta, com o Python de verdade: o índice guarda o conteúdo dos arquivos e a busca por conteúdo da tela (engineering.knowledge.search)
// devolve os trechos que casam, conferidos contra as regras de agora. A fixture é o que o motor devolve, lida pelo Zod da interface.
public class ProjectContentSearchTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public LoopbackAiRuntime Runtime { get; } = new();
        public string ProjectId { get; }
        public FileDecisionStore Decisions { get; }
        public KnowledgeRefreshService Refresh { get; }
        public EngineSession Session { get; }

        public Setup()
        {
            Project.Write("src/Loja/Frete/Tabela.cs", "namespace Loja.Frete;\n\npublic class Tabela\n{\n    public int Padrao => 1;\n}\n");
            Project.Write("src/Loja/Pedidos/Fechamento.cs",
                "namespace Loja.Pedidos;\n\npublic class Fechamento\n{\n    // Consolida o romaneio de despacho antes de fechar o pedido.\n    public int ConsolidaRomaneio() => 7;\n}\n");
            var engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            ProjectId = engine.Workspace.Authorize(Project.Root).Project!.ProjectId;
            var store = new FileKnowledgeRefreshStore(Project.DataDir);
            var decisions = new FileDecisionStore(Project.DataDir);
            Decisions = decisions;
            Refresh = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files, memory: new DecisionMemory(engine.Workspace, decisions)), Runtime, Runtime, store, Project.DataDir, new FakeClock { UtcNow = Now }, store);
            var search = new ProjectIndexSearch(engine.Files, new FileDecisionStore(Project.DataDir), Runtime, Project.DataDir);
            var profiles = new TechnologyProfileService(engine.Configure, null!, engine.Workspace, null!, new FakeClock());
            Session = new EngineSession("test", profiles: profiles, knowledgeSearch: new ProjectContentSearchService(engine.Workspace, Runtime, search));
        }

        public Task Index() => Refresh.RefreshAsync(ProjectId, CancellationToken.None);

        // Arquivos que falam muito do assunto: sozinhos, ocupam o topo do índice inteiro.
        public void AddDominantFiles(int count)
        {
            for (var n = 0; n < count; n++)
                Project.Write($"src/Loja/Despacho/Romaneio{n:00}.cs",
                    $"namespace Loja.Despacho;\n\npublic class Romaneio{n:00}\n{{\n    // Romaneio de despacho {n}: o romaneio de despacho consolida o despacho.\n    public int Consolida() => {n};\n}}\n");
        }

        // Uma decisão que fala do assunto uma vez só, no meio de muito outro texto: não chega ao topo do índice inteiro.
        public void AddWeakDecision() => Decisions.Save(new ManagementDecision("dec-00000000b001", ProjectId, Now, "Prazo de entrega",
            string.Concat(Enumerable.Repeat("O prazo de entrega depende da praça e do tipo de carga transportada. ", 12)) + "O romaneio de despacho segue o mesmo prazo.",
            null, [], [], [], DecisionOrigins.Manual));

        public JsonObject Search(string query) => SearchResponse(query)["result"]!.AsObject();

        public JsonObject SearchResponse(string query, params string[] areas)
        {
            var parameters = new JsonObject { ["projectId"] = ProjectId, ["query"] = query };
            if (areas.Length > 0) parameters["areas"] = new JsonArray(areas.Select(area => (JsonNode)JsonValue.Create(area)!).ToArray());
            return Session.Handle(new JsonObject
            {
                ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.EngineeringKnowledgeSearch, ["params"] = parameters
            }.ToJsonString()).Response;
        }

        public void Dispose()
        {
            Runtime.ShutdownAsync().GetAwaiter().GetResult();
            Project.Dispose();
        }
    }

    [Fact]
    public async Task O_texto_de_dentro_de_um_arquivo_leva_ao_arquivo_e_a_fixture_da_interface_sai_dele()
    {
        using var s = new Setup();
        await s.Runtime.EnsureReadyAsync(CancellationToken.None);
        await s.Index();

        var result = s.Search("romaneio de despacho");

        Assert.Equal("read", result["state"]!.GetValue<string>());
        var hit = result["hits"]!.AsArray().Select(item => item!.AsObject()).First();
        Assert.Equal("src/Loja/Pedidos/Fechamento.cs", hit["path"]!.GetValue<string>());
        Assert.False(hit["stale"]!.GetValue<bool>());
        // O corpo do trecho não sai do motor: a tela só marca o arquivo.
        Assert.Null(hit["body"]);
        Assert.Equal(result["hits"]!.AsArray().Count, result["found"]!.GetValue<int>());
        Golden("knowledge-search.json", result, s.ProjectId);
    }

    [Fact]
    public async Task Sem_pedir_areas_so_voltam_arquivos_e_pedindo_a_decisao_ela_chega_com_a_area_no_kind()
    {
        using var s = new Setup();
        s.Decisions.Save(new ManagementDecision("dec-00000000a001", s.ProjectId, Now, "Fechar o romaneio de despacho", "Consolidar o romaneio de despacho antes de fechar o pedido.",
            null, [], [], [], DecisionOrigins.Manual));
        await s.Runtime.EnsureReadyAsync(CancellationToken.None);
        await s.Index();

        var files = s.Search("romaneio de despacho");
        var both = s.SearchResponse("romaneio de despacho", "file", "decision")["result"]!.AsObject();

        Assert.All(files["hits"]!.AsArray(), item => Assert.Equal("file", item!["kind"]!.GetValue<string>()));
        Assert.DoesNotContain(files["hits"]!.AsArray(), item => item!["path"]!.GetValue<string>().StartsWith("@decision/"));
        var kinds = both["hits"]!.AsArray().Select(item => item!["kind"]!.GetValue<string>()).ToList();
        Assert.Contains("decision", kinds);
        Assert.Contains("file", kinds);
        Assert.Contains(both["hits"]!.AsArray(), item => item!["path"]!.GetValue<string>() == "@decision/dec-00000000a001.md");
        // O corpo do trecho não sai do motor, nem o de uma decisão.
        Assert.All(both["hits"]!.AsArray(), item => Assert.Null(item!["body"]));
    }

    [Fact]
    public async Task O_filtro_por_area_vale_antes_do_corte_e_a_area_dominada_recebe_os_melhores_dela_com_a_contagem_do_indice()
    {
        using var s = new Setup();
        s.AddDominantFiles(14);
        s.AddWeakDecision();
        await s.Runtime.EnsureReadyAsync(CancellationToken.None);
        await s.Index();

        var everything = s.SearchResponse("romaneio de despacho", Every)["result"]!.AsObject();
        var onlyDecisions = s.SearchResponse("romaneio de despacho", "decision")["result"]!.AsObject();

        // Sem restringir, o topo é todo de arquivo: a decisão não cabe nos dez melhores do índice inteiro.
        var topKinds = everything["hits"]!.AsArray().Select(item => item!["kind"]!.GetValue<string>()).ToList();
        Assert.Equal(ProjectContentSearchService.Limit, topKinds.Count);
        Assert.All(topKinds, kind => Assert.Equal("file", kind));
        // Pedindo só a decisão, ela vem: o filtro agiu antes do corte, e não sobre os dez do topo.
        Assert.Equal(["@decision/dec-00000000b001.md"], onlyDecisions["hits"]!.AsArray().Select(item => item!["path"]!.GetValue<string>()).ToList());
        Assert.Equal(1, onlyDecisions["found"]!.GetValue<int>());
        // A contagem do índice não depende da área escolhida: a decisão aparece contada mesmo na visão de todas as áreas.
        Assert.Equal(CountsOf(everything), CountsOf(onlyDecisions));
        Assert.Equal((1, false), CountsOf(everything)["decision"]);
        Assert.True(CountsOf(everything)["file"].Count >= 14);
        Assert.Equal((0, false), CountsOf(everything)["reference"]);
        Golden("knowledge-search-areas.json", onlyDecisions, s.ProjectId);
    }

    [Fact]
    public async Task A_contagem_diz_a_janela_do_indice_e_cobre_todas_as_areas_na_ordem_do_motor()
    {
        using var s = new Setup();
        await s.Runtime.EnsureReadyAsync(CancellationToken.None);
        await s.Index();

        var counts = s.SearchResponse("romaneio de despacho", Every)["result"]!["counts"]!.AsObject();

        Assert.True(counts["window"]!.GetValue<int>() > 0);
        Assert.Equal(ProjectContentSearchService.Areas, counts["areas"]!.AsArray().Select(item => item!["area"]!.GetValue<string>()).ToList());
        Assert.All(counts["areas"]!.AsArray(), item =>
        {
            var count = item!["count"]!.GetValue<int>();
            Assert.InRange(count, 0, counts["window"]!.GetValue<int>());
            Assert.Equal(count == counts["window"]!.GetValue<int>(), item["atLeast"]!.GetValue<bool>());
        });
    }

    [Fact]
    public async Task Pedir_todas_as_areas_e_nao_filtrar_e_pedir_so_arquivo_exclui_o_resto_antes_do_corte()
    {
        using var s = new Setup();
        s.AddWeakDecision();
        await s.Runtime.EnsureReadyAsync(CancellationToken.None);
        await s.Index();

        var everything = s.SearchResponse("romaneio de despacho", Every)["result"]!.AsObject();
        var files = s.SearchResponse("romaneio de despacho", "file")["result"]!.AsObject();

        Assert.Contains(everything["hits"]!.AsArray(), item => item!["kind"]!.GetValue<string>() == "decision");
        Assert.All(files["hits"]!.AsArray(), item => Assert.Equal("file", item!["kind"]!.GetValue<string>()));
        Assert.NotEmpty(files["hits"]!.AsArray());
    }

    [Fact]
    public async Task Sem_pedir_areas_a_resposta_e_a_de_antes_e_nao_leva_contagem()
    {
        using var s = new Setup();
        s.AddDominantFiles(14);
        s.AddWeakDecision();
        await s.Runtime.EnsureReadyAsync(CancellationToken.None);
        await s.Index();

        var result = s.Search("romaneio de despacho");

        Assert.False(result.ContainsKey("counts"));
        // O corte de sempre: os dez melhores do índice inteiro, e o filtro de arquivo só escolhe entre eles.
        Assert.Equal(ProjectContentSearchService.Limit, result["hits"]!.AsArray().Count);
        Assert.All(result["hits"]!.AsArray(), item => Assert.Equal("file", item!["kind"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Sem_indice_a_busca_com_areas_diz_notIndexed_sem_contagem()
    {
        using var s = new Setup();
        await s.Runtime.EnsureReadyAsync(CancellationToken.None);

        var result = s.SearchResponse("romaneio", Every)["result"]!.AsObject();

        Assert.Equal("notIndexed", result["state"]!.GetValue<string>());
        Assert.False(result.ContainsKey("counts"));
    }

    [Fact]
    public void Area_que_nao_existe_e_recusada_em_vez_de_ignorada()
    {
        using var s = new Setup();

        Assert.Equal("INVALID_ARGUMENT", s.SearchResponse("romaneio", "arquivos", "inventada")["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Arquivo_que_mudou_depois_de_indexado_chega_marcado_e_o_que_sumiu_do_disco_fica_de_fora()
    {
        using var s = new Setup();
        await s.Runtime.EnsureReadyAsync(CancellationToken.None);
        await s.Index();

        s.Project.Write("src/Loja/Pedidos/Fechamento.cs", "namespace Loja.Pedidos;\n\npublic class Fechamento\n{\n    // Consolida o romaneio de despacho antes de fechar o pedido. Mudou.\n}\n");
        var stale = s.Search("romaneio de despacho");
        Assert.Contains(stale["hits"]!.AsArray(), item => item!["stale"]!.GetValue<bool>());

        File.Delete(Path.Combine(s.Project.Root, "src", "Loja", "Pedidos", "Fechamento.cs"));
        var gone = s.Search("romaneio de despacho");
        Assert.DoesNotContain(gone["hits"]!.AsArray(), item => item!["path"]!.GetValue<string>() == "src/Loja/Pedidos/Fechamento.cs");
        Assert.True(gone["withheld"]!.GetValue<int>() >= 1);
    }

    [Fact]
    public async Task Sem_indice_diz_notIndexed_e_com_a_inteligencia_local_parada_diz_unavailable_sem_liga_la()
    {
        using var s = new Setup();
        // Parada: a busca não sobe o Python só para responder.
        Assert.Equal("unavailable", s.Search("romaneio")["state"]!.GetValue<string>());
        Assert.Null(s.Runtime.ProcessId);

        await s.Runtime.EnsureReadyAsync(CancellationToken.None);
        var result = s.Search("romaneio");
        Assert.Equal("notIndexed", result["state"]!.GetValue<string>());
        Assert.Empty(result["hits"]!.AsArray());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Busca_vazia_e_recusada_como_pedido_invalido(string query)
    {
        using var s = new Setup();

        Assert.Equal(ProtocolErrorCodes.InvalidParams, s.SearchResponse(query)["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void Busca_grande_demais_e_recusada()
    {
        using var s = new Setup();

        Assert.Equal("INVALID_ARGUMENT", s.SearchResponse(new string('a', ProjectContentSearchService.MaxQueryLength + 1))["error"]!["code"]!.GetValue<string>());
    }

    private static readonly string[] Every = [.. ProjectContentSearchService.Areas];

    private static Dictionary<string, (int Count, bool AtLeast)> CountsOf(JsonObject result) =>
        result["counts"]!["areas"]!.AsArray().ToDictionary(item => item!["area"]!.GetValue<string>(), item => (item!["count"]!.GetValue<int>(), item["atLeast"]!.GetValue<bool>()));

    private static void Golden(string name, JsonObject result, string projectId)
    {
        var text = result.ToJsonString().Replace(projectId, "p-000000000001");
        var pretty = JsonNode.Parse(text)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })
            .ReplaceLineEndings("\n");
        var path = ContractFiles.Path_("fixtures", "engineering", name);
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, pretty + "\n");
        }
        Assert.Equal(File.ReadAllText(path).ReplaceLineEndings("\n"), pretty + "\n");
    }
}
