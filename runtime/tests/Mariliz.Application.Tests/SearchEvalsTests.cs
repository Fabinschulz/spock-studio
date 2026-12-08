using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// A medição da busca contra o gabarito do projeto (docs/search-intelligence/METRICAS.md §2.5): as contas com resposta certa conhecida, o que o
// validador recusa e o que o protocolo grava e devolve. O índice aqui é um dublê, para cada pergunta ter a lista que a conta espera; o caminho com
// o Python de verdade está em SearchEvalsContractTests.
public sealed class SearchEvalsTests : IDisposable
{
    private const string Body = "CORPO-DO-TRECHO-QUE-NAO-PODE-IR-PARA-O-DISCO";
    private const string GoldPath = ".spock/search-evals.json";
    private readonly IntegrationHarness _harness = new();
    private readonly FileSearchEvalStore _store;
    private readonly FileSearchExecutionStore _executions;

    public SearchEvalsTests()
    {
        _store = new FileSearchEvalStore(_harness.DataDir);
        _executions = new FileSearchExecutionStore(_harness.DataDir);
        foreach (var name in new[] { "A", "B", "C", "D", "Q", "R", "X", "Y", "Z" })
            _harness.Project.Write($"src/{name}.cs", Content(name));
    }

    public void Dispose() => _harness.Dispose();

    private static string Content(string name) => $"public class {name}\n{{\n    public int Valor => 1;\n}}\n";

    // Responde por pergunta: a lista de arquivos de cada uma é o que o teste quer medir.
    private sealed class FakeIndex(Dictionary<string, string[]> byQuery) : IKnowledgeSearchRuntime
    {
        public bool Indexed { get; set; } = true;
        public Exception? Fails { get; set; }
        public List<string> Asked { get; } = [];
        public List<int> Limits { get; } = [];

        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (Fails is not null) throw Fails;
            var query = request["query"]!.GetValue<string>();
            // O mapa estrutural pergunta pelo mesmo canal, com outro pedido: só as perguntas do gabarito têm resposta aqui.
            if (!byQuery.TryGetValue(query, out var paths) || request["around"] is not null) paths = [];
            else
            {
                Asked.Add(query);
                Limits.Add(request["limit"]!.GetValue<int>());
            }
            return Task.FromResult(new JsonObject
            {
                ["schema"] = "ai.knowledge.search.ack.v1",
                ["indexed"] = Indexed,
                ["hits"] = new JsonArray(paths.Select(path => (JsonNode)new JsonObject
                {
                    ["filePath"] = path, ["hash"] = Hashing.Sha256(Content(Path.GetFileNameWithoutExtension(path))), ["body"] = Body, ["heading"] = "Classe", ["startLine"] = 1
                }).ToArray())
            });
        }
    }

    private sealed class ChangingIndexState : IKnowledgeRefreshStore
    {
        private int _reads;

        public KnowledgeRefreshState? Read(string projectId) =>
            new($"digest-{_reads++}", new KnowledgeRefresh(projectId, "updated", DateTimeOffset.UnixEpoch, 9, 9, 0, 0, 9, 9, 0, true));

        public void Write(string projectId, KnowledgeRefreshState state)
        {
        }
    }

    private static readonly Dictionary<string, string[]> Answers = new()
    {
        ["onde fica a regra a e b"] = ["src/X.cs", "src/A.cs", "src/A.cs", "src/Y.cs", "src/B.cs", "src/Z.cs"],
        ["onde fica a regra c"] = ["src/C.cs"],
        ["onde fica a regra d"] = ["src/R.cs", "src/Q.cs"]
    };

    private const string Gold = """
        {
          "schema": "rag.ide-questions.external.v1",
          "description": "Gabarito de teste.",
          "project": { "name": "loja", "stacks": ["dotnet"] },
          "cases": [
            { "id": "regra-a-b", "type": "structure", "question": "onde fica a regra a e b", "expect": ["src/A.cs", "src/B.cs"] },
            { "id": "regra-c", "type": "convention", "question": "onde fica a regra c", "expect": ["src/C.cs"], "note": "anotação livre" },
            { "id": "regra-d", "type": "impact", "question": "onde fica a regra d", "expect": ["src/D.cs"], "reject": ["src/R.cs"], "focus": "src/D.cs" }
          ]
        }
        """;

    private (EngineSession Session, FakeIndex Index) Session(FakeIndex? index = null, IKnowledgeRefreshStore? state = null)
    {
        index ??= new FakeIndex(Answers);
        // O histórico de buscas está ligado nesta busca de propósito: a medição não pode gravar nele.
        var search = new ProjectIndexSearch(new LocalProjectFilesFactory(), new FileDecisionStore(_harness.DataDir), index, _harness.DataDir,
            executions: new SearchExecutionRecorder(_executions, _harness.Clock));
        var service = new SearchEvalService(_harness.Workspace, new LocalProjectFilesFactory(), search, _store, _harness.Clock, _ => ["dotnet"], state);
        return (new EngineSession("test", workspace: _harness.Workspace, integrations: _harness.Hub, searchEvals: service), index);
    }

    private static JsonObject Send(EngineSession session, string method, JsonObject parameters) =>
        session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    // Relida do texto, como a interface a recebe.
    private JsonObject Call(EngineSession session, string method, JsonObject? parameters = null)
    {
        parameters ??= [];
        parameters["projectId"] ??= _harness.ProjectId;
        var response = Send(session, method, parameters);
        return JsonNode.Parse((response["result"] ?? throw new InvalidOperationException(response.ToJsonString())).ToJsonString())!.AsObject();
    }

    private string? ErrorCode(EngineSession session, string method, JsonObject? parameters = null)
    {
        parameters ??= [];
        parameters["projectId"] ??= _harness.ProjectId;
        return Send(session, method, parameters)["error"]?["code"]?.GetValue<string>();
    }

    private static SearchEvalCase Case(string[] expect, params string[] reject) => new("caso", "structure", "pergunta", expect, reject);

    [Fact]
    public void As_contas_de_uma_pergunta_tem_resposta_certa_conhecida()
    {
        // Esperados nas posições 2 e 4 de uma lista de 5.
        var row = SearchEvalMetrics.Measure(Case(["a", "b"]), ["x", "a", "y", "b", "z"], retrieved: 6, withheld: 1);

        Assert.Equal([new SearchEvalRank("a", 2), new SearchEvalRank("b", 4)], row.Expect);
        Assert.Equal((2, 0.5, 6, 1), (row.FirstPosition, row.ReciprocalRank, row.Retrieved, row.Withheld));
        Assert.Equal(new SearchEvalAtK(1, 0, 0, false, 0, 0), row.At[0]);
        // DCG@3 = 1/log2(3); a lista ideal põe os 2 esperados no topo: 1 + 1/log2(3).
        Assert.Equal(new SearchEvalAtK(3, 1, 0.5, true, 0.3333, 0.3869), row.At[1]);
        Assert.Equal(new SearchEvalAtK(5, 2, 1, true, 0.4, 0.6509), row.At[2]);
    }

    [Fact]
    public void Precision_divide_por_K_mesmo_com_lista_curta_e_o_NDCG_ideal_para_no_que_o_gabarito_tem()
    {
        var row = SearchEvalMetrics.Measure(Case(["c"]), ["c"], retrieved: 1, withheld: 0);

        Assert.Equal(new SearchEvalAtK(1, 1, 1, true, 1, 1), row.At[0]);
        Assert.Equal(new SearchEvalAtK(3, 1, 1, true, 0.3333, 1), row.At[1]);
        Assert.Equal(new SearchEvalAtK(5, 1, 1, true, 0.2, 1), row.At[2]);
    }

    [Fact]
    public void Esperado_que_nao_aparece_zera_a_pergunta_e_o_recusado_no_topo_e_vazamento()
    {
        var row = SearchEvalMetrics.Measure(Case(["d"], "r", "fora"), ["r", "q"], retrieved: 2, withheld: 0);

        Assert.Equal((0, 0d), (row.FirstPosition, row.ReciprocalRank));
        Assert.All(row.At, at => Assert.Equal((0, 0d, false, 0d, 0d), (at.Found, at.Recall, at.Hit, at.Precision, at.Ndcg)));
        Assert.Equal(["r"], row.Leaks);
    }

    [Fact]
    public void O_recusado_depois_da_quinta_posicao_nao_e_vazamento()
    {
        var row = SearchEvalMetrics.Measure(Case(["a"], "r"), ["a", "b", "c", "d", "e", "r"], retrieved: 6, withheld: 0);

        Assert.Empty(row.Leaks);
    }

    [Fact]
    public void O_conjunto_e_a_media_das_perguntas_e_cada_numero_leva_o_que_entrou_na_conta()
    {
        var rows = new[]
        {
            SearchEvalMetrics.Measure(Case(["a", "b"]), ["x", "a", "y", "b", "z"], 5, 0),
            SearchEvalMetrics.Measure(Case(["c"]), ["c"], 1, 0),
            SearchEvalMetrics.Measure(Case(["d"], "r"), ["r", "q"], 2, 0)
        };

        var summary = SearchEvalMetrics.Summarize(rows);

        Assert.Equal((3, 4, 0.5, 1.5, 2, 1, 0), (summary.Questions, summary.Expected, summary.Mrr, summary.ReciprocalSum, summary.Answered, summary.Leaks, summary.Empty));
        Assert.Equal(new SearchEvalSummaryAtK(1, 0.3333, 1, 1, 0.3333, 1, 0.3333, 0.3333), summary.At[0]);
        Assert.Equal(new SearchEvalSummaryAtK(3, 0.5, 1.5, 2, 0.6667, 2, 0.2222, 0.4623), summary.At[1]);
        // A média das perguntas (2 ÷ 3) não é a soma dos arquivos (3 de 4): são duas contas, e as duas saem.
        Assert.Equal(new SearchEvalSummaryAtK(5, 0.6667, 2, 3, 0.6667, 2, 0.2, 0.5503), summary.At[2]);
    }

    [Fact]
    public void O_gabarito_fica_fora_do_indice_nos_dois_nomes()
    {
        _harness.Project.Write(GoldPath, Gold);
        _harness.Project.Write(".mariliz/search-evals.json", Gold);
        var files = new LocalProjectFilesFactory().Open(_harness.Project.Root);

        var evaluated = KnowledgeSources.EvaluatePaths(files, [HarnessNaming.Spock.SearchEvals, HarnessNaming.Legacy.SearchEvals, "src/A.cs"]);

        Assert.Equal([KnowledgeSources.Exclusion.Blocked, KnowledgeSources.Exclusion.Blocked, KnowledgeSources.Exclusion.None], evaluated.Select(item => item.Reason));
    }

    [Fact]
    public void Sem_o_arquivo_nao_ha_gabarito_nem_medicao()
    {
        var (session, index) = Session();

        var dataset = Call(session, "search.evals.dataset")["dataset"]!;

        Assert.Equal((GoldPath, "missing", 0), (dataset["path"]!.GetValue<string>(), dataset["state"]!.GetValue<string>(), dataset["questions"]!.GetValue<int>()));
        Assert.Null(dataset["hash"]);
        Assert.Equal("SEARCH_EVALS_DATASET_MISSING", ErrorCode(session, "search.evals.run"));
        Assert.Empty(index.Asked);
        Assert.Empty(_store.ListIds(_harness.ProjectId));
    }

    [Fact]
    public void O_gabarito_valido_volta_com_as_perguntas_e_o_hash_do_arquivo()
    {
        _harness.Project.Write(GoldPath, Gold);
        var (session, _) = Session();

        var dataset = Call(session, "search.evals.dataset")["dataset"]!;

        Assert.Equal(("valid", "loja", 3, 0), (dataset["state"]!.GetValue<string>(), dataset["projectName"]!.GetValue<string>(), dataset["questions"]!.GetValue<int>(),
            dataset["problemsTotal"]!.GetValue<int>()));
        Assert.Equal(Hashing.Sha256(File.ReadAllBytes(Path.Combine(_harness.Project.Root, ".spock", "search-evals.json"))), dataset["hash"]!.GetValue<string>());
        Assert.Equal("""{"id":"regra-d","type":"impact","question":"onde fica a regra d","expect":["src/D.cs"],"reject":["src/R.cs"]}""", dataset["cases"]![2]!.ToJsonString());
    }

    [Theory]
    [InlineData("\"rag.ide-questions.external.v1\"", "\"outro.formato.v9\"", "schema deve ser")]
    [InlineData("\"description\":", "\"comentario\":", "campo desconhecido no topo: comentario")]
    [InlineData("\"name\": \"loja\"", "\"name\": \" \"", "project.name vazio")]
    [InlineData("[\"dotnet\"]", "[\"DotNet\"]", "project.stacks precisa ser")]
    [InlineData("\"id\": \"regra-c\"", "\"id\": \"regra-a-b\"", "id repetido: regra-a-b")]
    [InlineData("\"id\": \"regra-c\"", "\"id\": \"Regra C\"", "id precisa ter 2 a 64 caracteres")]
    [InlineData("\"type\": \"convention\"", "\"type\": \"library\"", "depende de documentos que o motor monta")]
    [InlineData("\"type\": \"convention\"", "\"type\": \"opiniao\"", "tipo desconhecido")]
    [InlineData("\"question\": \"onde fica a regra c\"", "\"question\": \"  \"", "regra-c: pergunta vazia")]
    [InlineData("\"question\": \"onde fica a regra c\"", "\"question\": \"1234 ?\"", "a pergunta não tem texto")]
    [InlineData("\"question\": \"onde fica a regra c\"", "\"question\": \"Onde  fica a regra D\"", "regra-c: pergunta repetida")]
    [InlineData("\"expect\": [\"src/C.cs\"]", "\"expect\": []", "expect precisa ser uma lista com ao menos um arquivo")]
    [InlineData("\"expect\": [\"src/C.cs\"]", "\"expect\": [\"src/C.cs\", \"src/C.cs\"]", "expect repete um arquivo")]
    [InlineData("\"expect\": [\"src/C.cs\"]", "\"expect\": [\"src/Nao.cs\"]", "expect inexistente no projeto: src/Nao.cs")]
    [InlineData("\"expect\": [\"src/C.cs\"]", "\"expect\": [\"@decision/d-1.md\"]", "é um documento do motor")]
    [InlineData("\"expect\": [\"src/C.cs\"]", "\"expect\": [\"../fora.cs\"]", "precisa ser caminho relativo")]
    [InlineData("\"expect\": [\"src/C.cs\"]", "\"expect\": [\"src\\\\C.cs\"]", "precisa ser caminho relativo")]
    [InlineData("\"expect\": [\"src/C.cs\"]", "\"expect\": [7]", "expect tem um item que não é texto")]
    [InlineData("\"expect\": [\"src/C.cs\"]", "\"expect\": [\"logo.png\"]", "existe mas o índice não o lê (extensão, nome ou pasta bloqueada): logo.png")]
    [InlineData("\"expect\": [\"src/C.cs\"]", "\"expect\": [\"vazio.md\"]", "existe mas o índice não o lê (vazio ou binário): vazio.md")]
    [InlineData("\"reject\": [\"src/R.cs\"]", "\"reject\": \"src/R.cs\"", "reject precisa ser uma lista")]
    [InlineData("\"reject\": [\"src/R.cs\"]", "\"reject\": [\"src/D.cs\"]", "o mesmo arquivo é esperado e recusado")]
    [InlineData("\"focus\": \"src/D.cs\"", "\"focus\": \"src/Nao.cs\"", "focus inexistente no projeto: src/Nao.cs")]
    [InlineData("\"note\": \"anotação livre\"", "\"note\": 3", "note precisa ser texto")]
    [InlineData("\"note\": \"anotação livre\"", "\"peso\": 3", "campo desconhecido 'peso'")]
    public void Cada_problema_do_gabarito_e_dito_e_impede_a_medicao(string from, string to, string problem)
    {
        Assert.Contains(from, Gold);
        _harness.Project.Write("logo.png", "nao e imagem, mas a extensao decide");
        _harness.Project.Write("vazio.md", "   ");
        _harness.Project.Write(GoldPath, Gold.Replace(from, to));
        var (session, index) = Session();

        var dataset = Call(session, "search.evals.dataset")["dataset"]!;

        Assert.Equal("invalid", dataset["state"]!.GetValue<string>());
        Assert.Contains(dataset["problems"]!.AsArray(), item => item!.GetValue<string>().Contains(problem, StringComparison.Ordinal));
        Assert.Equal(dataset["problems"]!.AsArray().Count, dataset["problemsTotal"]!.GetValue<int>());
        Assert.Empty(dataset["cases"]!.AsArray());
        Assert.Equal("SEARCH_EVALS_DATASET_INVALID", ErrorCode(session, "search.evals.run"));
        Assert.Empty(index.Asked);
    }

    [Theory]
    [InlineData("isto não é json", "não é um JSON válido")]
    [InlineData("[1, 2]", "precisa ser um objeto JSON")]
    [InlineData("""{"schema":"rag.ide-questions.external.v1","project":{"name":"loja"},"cases":[]}""", "cases precisa ser uma lista com ao menos uma pergunta")]
    [InlineData("""{"schema":"rag.ide-questions.external.v1","project":{"name":"loja"},"cases":["texto"]}""", "pergunta #1: precisa ser um objeto")]
    [InlineData("""{"schema":"rag.ide-questions.external.v1","schema":"rag.ide-questions.external.v1","project":{"name":"loja"},"cases":[{}]}""", "repete um campo")]
    public void Arquivo_que_nao_tem_a_forma_do_gabarito_e_recusado_inteiro(string content, string problem)
    {
        _harness.Project.Write(GoldPath, content);
        var (session, _) = Session();

        var dataset = Call(session, "search.evals.dataset")["dataset"]!;

        Assert.Equal("invalid", dataset["state"]!.GetValue<string>());
        Assert.Contains(dataset["problems"]!.AsArray(), item => item!.GetValue<string>().Contains(problem, StringComparison.Ordinal));
        Assert.NotNull(dataset["hash"]);
    }

    [Fact]
    public void A_pergunta_maior_que_o_teto_da_busca_e_o_gabarito_grande_demais_sao_recusados()
    {
        var cases = Enumerable.Range(1, SearchEvalDatasetReader.MaxQuestions + 1)
            .Select(n => (JsonNode)new JsonObject { ["id"] = $"p-{n}", ["type"] = "structure", ["question"] = $"pergunta numero {n} sobre a regra", ["expect"] = new JsonArray("src/A.cs") })
            .ToArray();
        cases[0]!["question"] = "regra " + new string('a', SearchEvalDatasetReader.MaxQuestion);
        _harness.Project.Write(GoldPath, new JsonObject
        {
            ["schema"] = SearchEvalDatasetReader.Schema, ["project"] = new JsonObject { ["name"] = "loja" }, ["cases"] = new JsonArray(cases)
        }.ToJsonString());
        var (session, _) = Session();

        var problems = Call(session, "search.evals.dataset")["dataset"]!["problems"]!.AsArray().Select(item => item!.GetValue<string>()).ToList();

        Assert.Contains($"o gabarito tem 201 perguntas; a medição aceita até {SearchEvalDatasetReader.MaxQuestions}", problems);
        Assert.Contains($"p-1: a pergunta passa de {SearchEvalDatasetReader.MaxQuestion} caracteres, o teto da busca", problems);
    }

    [Fact]
    public void A_lista_de_problemas_tem_teto_e_o_total_diz_quantos_sao()
    {
        var cases = Enumerable.Range(1, 80).Select(n => (JsonNode)new JsonObject { ["id"] = $"p-{n}", ["type"] = "structure", ["question"] = $"pergunta {n} da regra" }).ToArray();
        _harness.Project.Write(GoldPath, new JsonObject
        {
            ["schema"] = SearchEvalDatasetReader.Schema, ["project"] = new JsonObject { ["name"] = "loja" }, ["cases"] = new JsonArray(cases)
        }.ToJsonString());
        var (session, _) = Session();

        var dataset = Call(session, "search.evals.dataset")["dataset"]!;

        Assert.Equal((SearchEvalDatasetReader.MaxProblems, 80), (dataset["problems"]!.AsArray().Count, dataset["problemsTotal"]!.GetValue<int>()));
    }

    [Fact]
    public void A_medicao_roda_cada_pergunta_pela_busca_grava_o_resultado_e_nao_entra_no_historico_de_buscas()
    {
        _harness.Project.Write(GoldPath, Gold);
        var (session, index) = Session(state: null);

        var run = Call(session, "search.evals.run")["run"]!;

        Assert.Equal(["onde fica a regra a e b", "onde fica a regra c", "onde fica a regra d"], index.Asked);
        Assert.All(index.Limits, limit => Assert.Equal(SearchEvalMetrics.Limit, limit));
        Assert.Empty(_executions.ListIds(_harness.ProjectId));

        var summary = run["summary"]!;
        Assert.Equal((3, 4, 0.5, 1.5, 2, 1, 0), (summary["questions"]!.GetValue<int>(), summary["expected"]!.GetValue<int>(), summary["mrr"]!.GetValue<double>(),
            summary["reciprocalSum"]!.GetValue<double>(), summary["answered"]!.GetValue<int>(), summary["leaks"]!.GetValue<int>(), summary["empty"]!.GetValue<int>()));
        Assert.Equal("""{"k":5,"recall":0.6667,"recallSum":2,"expectedFound":3,"hitRate":0.6667,"hits":2,"precision":0.2,"ndcg":0.5503}""", summary["at"]![2]!.ToJsonString());
        Assert.Equal("[1,3,5]", run["ks"]!.ToJsonString());
        Assert.Equal((10, 5, "[\"dotnet\"]", GoldPath, "loja"), (run["limit"]!.GetValue<int>(), run["leakDepth"]!.GetValue<int>(), run["stacks"]!.ToJsonString(),
            run["datasetPath"]!.GetValue<string>(), run["datasetName"]!.GetValue<string>()));

        // Dois trechos do mesmo arquivo ocupam uma posição só.
        var first = run["questions"]![0]!;
        Assert.Equal("""["src/X.cs","src/A.cs","src/Y.cs","src/B.cs","src/Z.cs"]""", first["documents"]!.ToJsonString());
        Assert.Equal("""[{"path":"src/A.cs","position":2},{"path":"src/B.cs","position":4}]""", first["expect"]!.ToJsonString());
        Assert.Equal((6, 0), (first["retrieved"]!.GetValue<int>(), first["withheld"]!.GetValue<int>()));
        Assert.Equal("""["src/R.cs"]""", run["questions"]![2]!["leaks"]!.ToJsonString());

        // No disco: nem o texto das perguntas, nem o corpo de trecho.
        var id = Assert.Single(_store.ListIds(_harness.ProjectId));
        Assert.Equal(id, run["id"]!.GetValue<string>());
        var disk = File.ReadAllText(Path.Combine(_harness.DataDir, "projects", _harness.ProjectId, "search-evals", id + ".json"));
        Assert.DoesNotContain("onde fica", disk);
        Assert.DoesNotContain(Body, disk);

        var list = Call(session, "search.evals.runs.list");
        var line = Assert.Single(list["runs"]!.AsArray())!;
        Assert.Equal((id, SearchEvalMetrics.Keep), (line["id"]!.GetValue<string>(), list["retention"]!.GetValue<int>()));
        Assert.False(line.AsObject().ContainsKey("questions"));
        Assert.Equal(summary.ToJsonString(), line["summary"]!.ToJsonString());
        Assert.Equal(run.ToJsonString(), Call(session, "search.evals.runs.get", new JsonObject { ["runId"] = id })["run"]!.ToJsonString());
    }

    [Fact]
    public void Trecho_retido_nao_entra_na_lista_e_fica_contado()
    {
        _harness.Project.Write(GoldPath, Gold);
        var (session, _) = Session(new FakeIndex(new Dictionary<string, string[]>(Answers) { ["onde fica a regra c"] = ["src/Sumiu.cs", "src/C.cs"] }));

        var row = Call(session, "search.evals.run")["run"]!["questions"]![1]!;

        Assert.Equal(("""["src/C.cs"]""", 2, 1), (row["documents"]!.ToJsonString(), row["retrieved"]!.GetValue<int>(), row["withheld"]!.GetValue<int>()));
        Assert.Equal(1, row["firstPosition"]!.GetValue<int>());
    }

    [Fact]
    public void Sem_indice_ou_com_busca_que_falha_nao_ha_numero_e_nada_e_gravado()
    {
        _harness.Project.Write(GoldPath, Gold);
        var (notIndexed, _) = Session(new FakeIndex(Answers) { Indexed = false });
        var (failing, _) = Session(new FakeIndex(Answers) { Fails = Execution.EngineErrors.AiRuntimeUnavailable("teste") });

        Assert.Equal("SEARCH_EVALS_NOT_INDEXED", ErrorCode(notIndexed, "search.evals.run"));
        Assert.Equal("AI_RUNTIME_UNAVAILABLE", ErrorCode(failing, "search.evals.run"));
        Assert.Empty(_store.ListIds(_harness.ProjectId));
    }

    [Fact]
    public void Indice_que_muda_durante_a_medicao_invalida_a_medicao()
    {
        _harness.Project.Write(GoldPath, Gold);
        var (session, _) = Session(state: new ChangingIndexState());

        Assert.Equal("SEARCH_EVALS_INDEX_CHANGED", ErrorCode(session, "search.evals.run"));
        Assert.Empty(_store.ListIds(_harness.ProjectId));
    }

    [Fact]
    public void Ficam_as_medicoes_mais_recentes_e_apagar_tira_todas()
    {
        _harness.Project.Write(GoldPath, Gold);
        var (session, _) = Session();
        var ids = new List<string>();
        for (var at = 0; at < SearchEvalMetrics.Keep + 2; at++)
        {
            _harness.Clock.UtcNow = _harness.Clock.UtcNow.AddMinutes(1);
            ids.Add(Call(session, "search.evals.run")["run"]!["id"]!.GetValue<string>());
        }

        var kept = Call(session, "search.evals.runs.list")["runs"]!.AsArray().Select(item => item!["id"]!.GetValue<string>()).ToList();

        Assert.Equal(ids.AsEnumerable().Reverse().Take(SearchEvalMetrics.Keep), kept);
        Assert.Equal(SearchEvalMetrics.Keep, Call(session, "search.evals.clear")["removed"]!.GetValue<int>());
        Assert.Empty(Call(session, "search.evals.runs.list")["runs"]!.AsArray());
        Assert.Equal(0, Call(session, "search.evals.clear")["removed"]!.GetValue<int>());
    }

    [Fact]
    public void Pedido_fora_do_formato_e_recusado()
    {
        var (session, _) = Session();

        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode(session, "search.evals.runs.get", new JsonObject { ["runId"] = "../sev-20261207T120000000Z-00000001" }));
        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode(session, "search.evals.runs.get"));
        Assert.Equal("SEARCH_EVAL_RUN_NOT_FOUND", ErrorCode(session, "search.evals.runs.get", new JsonObject { ["runId"] = SearchEvalRunIds.New(_harness.Clock.UtcNow) }));
    }

    [Theory]
    [InlineData("search.evals.dataset")]
    [InlineData("search.evals.run")]
    [InlineData("search.evals.runs.list")]
    [InlineData("search.evals.runs.get")]
    [InlineData("search.evals.clear")]
    public void Projeto_que_nao_foi_autorizado_nao_le_nem_mede_nada(string method)
    {
        _harness.Project.Write(GoldPath, Gold);
        var (session, index) = Session();

        var code = ErrorCode(session, method, new JsonObject { ["projectId"] = "p-ffffffffffff", ["runId"] = SearchEvalRunIds.New(_harness.Clock.UtcNow) });

        Assert.NotNull(code);
        Assert.NotEqual(ProtocolErrorCodes.InvalidParams, code);
        Assert.False(Directory.Exists(Path.Combine(_harness.DataDir, "projects", "p-ffffffffffff")));
        Assert.Empty(index.Asked);
    }
}
