using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// De ponta a ponta, com o Python de verdade: a busca da tela passa pelo índice, o motor grava a execução com o rastro que o índice devolveu, e a
// área Busca da tela Conhecimento lê estas respostas no Zod. Os ids, a geração do índice e os tempos mudam a cada execução; a fixture os troca por
// valores estáveis, e o resto (canais, posições, notas, termos, o que foi retido) é o que saiu do índice.
public partial class SearchExecutionsContractTests
{
    private const string Body = "antes de fechar o pedido";

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public LoopbackAiRuntime Runtime { get; } = new();
        public FakeClock Clock { get; } = new() { UtcNow = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero) };
        public string ProjectId { get; }
        public FileSearchExecutionStore Store { get; }
        public KnowledgeRefreshService Refresh { get; }
        public EngineSession Session { get; }

        public Setup()
        {
            Project.Write("src/Loja/Frete/Tabela.cs", "namespace Loja.Frete;\n\npublic class Tabela\n{\n    public int Padrao => 1;\n}\n");
            Project.Write("src/Loja/Pedidos/Fechamento.cs",
                $"namespace Loja.Pedidos;\n\npublic class Fechamento\n{{\n    // Consolida o romaneio de despacho {Body}.\n    public int ConsolidaRomaneio() => 7;\n}}\n");
            var engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            ProjectId = engine.Workspace.Authorize(Project.Root).Project!.ProjectId;
            var refreshed = new FileKnowledgeRefreshStore(Project.DataDir);
            Refresh = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), Runtime, Runtime, refreshed, Project.DataDir, Clock, refreshed);
            Store = new FileSearchExecutionStore(Project.DataDir);
            var search = new ProjectIndexSearch(engine.Files, new FileDecisionStore(Project.DataDir), Runtime, Project.DataDir,
                executions: new SearchExecutionRecorder(Store, Clock, refreshed));
            var profiles = new TechnologyProfileService(engine.Configure, null!, engine.Workspace, null!, new FakeClock());
            // A medição do gabarito usa a mesma busca, com o registro ligado: é assim que o teste vê que ela não grava no histórico.
            var evals = new SearchEvalService(engine.Workspace, engine.Files, search, new FileSearchEvalStore(Project.DataDir), Clock, _ => [], refreshed);
            Session = new EngineSession("test", profiles: profiles, knowledgeSearch: new ProjectContentSearchService(engine.Workspace, Runtime, search),
                searchExecutions: new SearchExecutionReader(engine.Workspace, Store), searchEvals: evals);
        }

        public Task Index() => Refresh.RefreshAsync(ProjectId, CancellationToken.None);

        public JsonObject Call(string method, JsonObject? parameters = null)
        {
            parameters ??= [];
            parameters["projectId"] = ProjectId;
            var response = Session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;
            return response["result"]?.AsObject() ?? throw new InvalidOperationException(response.ToJsonString());
        }

        // Cada busca num minuto: o id leva o instante, e é por ele que a lista se ordena.
        public JsonObject Search(string query)
        {
            Clock.UtcNow = Clock.UtcNow.AddMinutes(1);
            return Call(ProtocolMethods.EngineeringKnowledgeSearch, new JsonObject { ["query"] = query });
        }

        public string OnDisk() =>
            string.Concat(Directory.GetFiles(Path.Combine(Project.DataDir, "projects", ProjectId, "search-executions")).Select(File.ReadAllText));

        public void Dispose()
        {
            Runtime.ShutdownAsync().GetAwaiter().GetResult();
            Project.Dispose();
        }
    }

    [Fact]
    public async Task A_busca_da_tela_fica_no_registro_com_o_rastro_do_indice_e_as_fixtures_da_interface_saem_dele()
    {
        using var s = new Setup();
        await s.Runtime.EnsureReadyAsync(CancellationToken.None);
        // Antes do índice existir: a busca responde que não há índice, e isso também fica dito.
        s.Search("romaneio de despacho");
        await s.Index();
        s.Search("romaneio de despacho");
        s.Search("xilofone zarabatana");
        File.Delete(Path.Combine(s.Project.Root, "src", "Loja", "Pedidos", "Fechamento.cs"));
        s.Search("romaneio de despacho");

        var records = s.Store.List(s.ProjectId);
        Assert.Equal([SearchOutcomes.Withheld, SearchOutcomes.Empty, SearchOutcomes.Delivered, SearchOutcomes.NotIndexed], records.Select(record => record.Outcome));
        Assert.All(records, record => Assert.Equal((SearchOrigins.AppSearch, null), (record.Origin, record.Client)));

        var delivered = records[2];
        Assert.Equal(("romaneio de despacho", false), (delivered.Query, delivered.QueryRedacted));
        Assert.StartsWith("idx-", delivered.IndexGeneration);
        Assert.True(delivered.TermCount > 0);
        Assert.True(delivered.Stages!.RuntimeMs > 0);
        Assert.Equal("src/Loja/Pedidos/Fechamento.cs", delivered.Results[0].Path);
        // O rastro é o do índice: a posição 1 do registro é a posição 1 dele, com o BM25 cru (negativo, menor é melhor) do canal de texto.
        var top = delivered.Trace!["results"]![0]!;
        Assert.Equal((1, "src/Loja/Pedidos/Fechamento.cs"), (top["position"]!.GetValue<int>(), top["filePath"]!.GetValue<string>()));
        Assert.True(top["passes"]![0]!["lexical"]!["bm25"]!.GetValue<double>() < 0);
        Assert.Equal(delivered.Retrieved, delivered.Trace["results"]!.AsArray().Count);

        var notIndexed = records[3];
        Assert.Null(notIndexed.Trace);
        Assert.Null(notIndexed.IndexGeneration);

        // O arquivo saiu do disco depois de indexado: o trecho casa, é retido, e o registro não diz de onde ele vinha.
        var withheld = records[0];
        Assert.Equal((0, withheld.Retrieved), (withheld.Delivered, withheld.Withheld));
        Assert.All(withheld.Results, result => Assert.Null(result.Path));
        Assert.All(withheld.Trace!["results"]!.AsArray(), result => Assert.False(result!.AsObject().ContainsKey("filePath")));

        // O corpo de nenhum trecho vai para o disco.
        var disk = s.OnDisk();
        Assert.DoesNotContain(Body, disk);
        Assert.DoesNotContain("=> 7", disk);

        var list = s.Call(ProtocolMethods.SearchExecutionsList);
        Assert.Equal(records.Select(record => record.Id), list["executions"]!.AsArray().Select(item => item!["id"]!.GetValue<string>()));
        Golden("search-executions-list.json", list, s.ProjectId);
        Golden("search-execution.json", s.Call(ProtocolMethods.SearchExecutionsGet, new JsonObject { ["executionId"] = delivered.Id }), s.ProjectId);
        Golden("search-execution-withheld.json", s.Call(ProtocolMethods.SearchExecutionsGet, new JsonObject { ["executionId"] = withheld.Id }), s.ProjectId);
        Golden("search-executions-summary.json", s.Call(ProtocolMethods.SearchExecutionsSummary, new JsonObject { ["utcOffsetMinutes"] = -180 }), s.ProjectId);
        Golden("search-preferences.json", s.Call(ProtocolMethods.SearchPreferencesGet), s.ProjectId);
    }

    [Fact]
    public async Task Com_a_guarda_do_texto_desligada_a_consulta_e_os_termos_do_indice_nao_vao_para_o_disco()
    {
        using var s = new Setup();
        await s.Runtime.EnsureReadyAsync(CancellationToken.None);
        await s.Index();
        s.Call(ProtocolMethods.SearchPreferencesSet, new JsonObject { ["keepQueryText"] = false });

        var result = s.Search("romaneio de despacho");

        // A busca responde igual: a preferência só muda o que fica guardado.
        Assert.Equal("src/Loja/Pedidos/Fechamento.cs", result["hits"]![0]!["path"]!.GetValue<string>());
        var record = Assert.Single(s.Store.List(s.ProjectId));
        Assert.Null(record.Query);
        Assert.True(record.TermCount > 0);
        Assert.False(record.Trace!["rounds"]![0]!.AsObject().ContainsKey("terms"));
        var disk = s.OnDisk();
        Assert.DoesNotContain("romaneio", disk);
        Assert.DoesNotContain("despacho", disk);
    }

    private readonly Dictionary<string, string> _stable = [];

    private void Golden(string name, JsonObject result, string projectId)
    {
        var node = JsonNode.Parse(Stabilize(result.ToJsonString(), projectId))!;
        Steady(node);
        var pretty = node.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).ReplaceLineEndings("\n");
        var path = ContractFiles.Path_("fixtures", "engineering", name);
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, pretty + "\n");
            return;
        }

        Assert.True(pretty == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            $"{name}: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }

    // Os ids seguem a ordem em que aparecem, então a fixture não muda de uma execução para outra. As datas vêm do relógio do teste.
    private string Stabilize(string text, string projectId)
    {
        text = text.Replace(projectId, "p-000000000001");
        text = IndexGeneration().Replace(text, "idx-000000000001");
        return ExecutionId().Replace(text, match =>
        {
            if (!_stable.TryGetValue(match.Value, out var id)) _stable[match.Value] = id = $"srch-20261207T120000000Z-{_stable.Count + 1:x8}";
            return id;
        });
    }

    // Os tempos são medidos de verdade e mudam a cada execução: na fixture ficam com um valor fixo, no mesmo formato. O BM25 sai do SQLite com
    // todas as casas, e a última pode mudar de uma plataforma para outra: a fixture fica com seis. O registro de verdade guarda o valor inteiro.
    private static void Steady(JsonNode? node)
    {
        if (node is JsonArray items)
        {
            foreach (var item in items) Steady(item);
            return;
        }
        if (node is not JsonObject fields) return;
        foreach (var (name, value) in fields.ToList())
        {
            if (name is "runtimeMs" or "verificationMs") fields[name] = 1.5;
            else if (name == "bm25" && value is JsonValue raw) fields[name] = Math.Round(raw.GetValue<double>(), 6);
            else if (name == "durationMs" && value is JsonValue) fields[name] = 3;
            else if (name == "durationMs" && value is JsonObject summary) (summary["median"], summary["p95"]) = (3, 3);
            else if (name == "timingsMs" && value is JsonObject laps) foreach (var lap in laps.Select(pair => pair.Key).ToList()) laps[lap] = 0.1;
            else Steady(value);
        }
    }

    [GeneratedRegex(@"srch-\d{8}T\d{9}Z-[0-9a-f]{8}")]
    private static partial Regex ExecutionId();

    [GeneratedRegex("idx-[0-9a-f]{12}")]
    private static partial Regex IndexGeneration();
}
