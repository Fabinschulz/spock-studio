using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Core.Text;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// O que vai para o disco quando uma busca por texto passa pelo motor. O índice aqui é um dublê porque o assunto é o que o motor guarda e o que
// ele deixa de fora; o caminho com o Python de verdade está em SearchExecutionsContractTests.
public sealed class SearchExecutionRecorderTests : IDisposable
{
    private const string Query = "calculo de frete";
    private const string Body = "CORPO-DO-TRECHO-QUE-NAO-PODE-IR-PARA-O-DISCO";
    private const string Frete = "public class Frete\n{\n    public int Valor => 1;\n}\n";
    private const string Prazo = "public class Prazo\n{\n    public int Dias => 3;\n}\n";
    private readonly IntegrationHarness _harness = new();
    private readonly FileSearchExecutionStore _store;

    public SearchExecutionRecorderTests()
    {
        _store = new FileSearchExecutionStore(_harness.DataDir);
        _harness.Project.Write("src/Frete.cs", Frete);
        _harness.Project.Write("src/Prazo.cs", Prazo);
    }

    public void Dispose() => _harness.Dispose();

    private sealed class FakeSearch(params JsonObject[] hits) : IKnowledgeSearchRuntime
    {
        public bool Indexed { get; init; } = true;
        public JsonObject? Trace { get; init; }
        public Exception? Fails { get; init; }
        public string Schema { get; init; } = "ai.knowledge.search.ack.v1";

        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (Fails is not null) throw Fails;
            var reply = new JsonObject { ["schema"] = Schema, ["indexed"] = Indexed, ["hits"] = new JsonArray(hits.Select(hit => (JsonNode)hit.DeepClone()).ToArray()) };
            if (Trace is not null) reply["trace"] = Trace.DeepClone();
            return Task.FromResult(reply);
        }
    }

    // A loja que não aceita gravação: a pasta de dados cheia, travada ou sem permissão.
    private sealed class BrokenStore(ISearchExecutionStore inner) : ISearchExecutionStore
    {
        public void Append(SearchExecutionRecord record) => throw new IOException("disco cheio");
        public IReadOnlyList<SearchExecutionRecord> List(string projectId, int? limit = null) => inner.List(projectId, limit);
        public SearchExecutionRecord? Find(string projectId, string executionId) => inner.Find(projectId, executionId);
        public IReadOnlyList<string> ListIds(string projectId) => inner.ListIds(projectId);
        public IReadOnlyList<string> Projects() => inner.Projects();
        public bool Delete(string projectId, string executionId) => inner.Delete(projectId, executionId);
        public SearchExecutionPreferences ReadPreferences(string projectId) => inner.ReadPreferences(projectId);
        public void WritePreferences(string projectId, SearchExecutionPreferences preferences) => inner.WritePreferences(projectId, preferences);
    }

    private static JsonObject Hit(string path, string content) =>
        new() { ["filePath"] = path, ["hash"] = Hashing.Sha256(content), ["body"] = Body, ["heading"] = "Cabeçalho", ["startLine"] = 3 };

    // O formato do rastro que o índice devolve (docs/search-intelligence/METRICAS.md), com uma seção a mais que o motor não conhece.
    private static JsonObject Trace(params (string Path, string? InjectedBy)[] results) => new()
    {
        ["strategy"] = new JsonObject { ["expansion"] = false },
        ["parameters"] = new JsonObject { ["limit"] = 5, ["rrfK"] = 60 },
        ["rounds"] = new JsonArray(new JsonObject
        {
            ["kind"] = "whole", ["terms"] = new JsonArray("calculo", "frete"), ["added"] = new JsonArray(), ["symbolNames"] = new JsonArray("Frete"),
            ["symbolStems"] = new JsonArray("frete"), ["returned"] = results.Length
        }),
        ["merge"] = null,
        ["results"] = new JsonArray(results.Select((result, at) => (JsonNode)new JsonObject
        {
            ["position"] = at + 1, ["chunkId"] = $"chunk-{at + 1}", ["filePath"] = result.Path, ["heading"] = "Cabeçalho", ["startLine"] = 3, ["score"] = 0.016,
            ["passes"] = new JsonArray(new JsonObject
            {
                ["round"] = "whole", ["matchedTerms"] = new JsonArray("frete"),
                ["relation"] = result.InjectedBy is null ? null : new JsonObject { ["injectedBy"] = result.InjectedBy }
            })
        }).ToArray()),
        ["candidateScores"] = new JsonArray(0.016, 0.015),
        ["timingsMs"] = new JsonObject { ["total"] = 1.2 },
        ["desconhecida"] = "o motor só guarda as seções que conhece"
    };

    private ProjectIndexSearch Search(FakeSearch index, ISearchExecutionStore? store = null) =>
        new(new LocalProjectFilesFactory(), new FileDecisionStore(_harness.DataDir), index, _harness.DataDir,
            executions: new SearchExecutionRecorder(store ?? _store, _harness.Clock));

    private Task<IndexSearchResult> Run(FakeSearch index, string query = Query, SearchOrigin? origin = null, string? touching = null, ISearchExecutionStore? store = null) =>
        Search(index, store).SearchAsync(_harness.Workspace, _harness.ProjectId, query, 5, ["dotnet"], CancellationToken.None, touching, origin);

    private SearchExecutionRecord Recorded() => Assert.Single(_store.List(_harness.ProjectId));

    private string OnDisk() => string.Concat(Directory.GetFiles(Path.Combine(_harness.DataDir, "projects", _harness.ProjectId, "search-executions")).Select(File.ReadAllText));

    [Fact]
    public async Task Busca_entregue_guarda_o_pedido_a_origem_o_que_chegou_e_o_rastro_sem_o_corpo_dos_trechos()
    {
        var index = new FakeSearch(Hit("src/Frete.cs", Frete), Hit("src/Sumiu.cs", "x"), Hit("src/Prazo.cs", Prazo + "// mudou depois"))
        {
            Trace = Trace(("src/Frete.cs", null), ("src/Sumiu.cs", "src/Frete.cs"), ("src/Prazo.cs", "src/Sumiu.cs"))
        };

        var found = await Run(index, origin: new SearchOrigin(SearchOrigins.IdeSearch, "claude-code"));

        var record = Recorded();
        Assert.Equal((3, 2, 1), (found.Found, found.Delivered.Count, found.Withheld));
        Assert.Equal((SearchOrigins.IdeSearch, "claude-code", Query, false), (record.Origin, record.Client, record.Query, record.QueryRedacted));
        Assert.Equal((Hashing.Sha256(Query)[..16], Query.Length, 2, 5), (record.QueryHash, record.QueryLength, record.TermCount, record.Limit));
        Assert.Equal(["dotnet"], record.Stacks);
        Assert.Equal((SearchOutcomes.Delivered, null, 3, 2, 1), (record.Outcome, record.Error, record.Retrieved, record.Delivered, record.Withheld));
        Assert.Equal(_harness.Clock.UtcNow, record.ExecutedAt);
        Assert.NotNull(record.Stages);
        Assert.True(record.DurationMs >= record.Stages.RuntimeMs);

        // Cada trecho na posição que o índice deu. O retido fica só com a posição e o tipo; o que mudou no disco chega marcado.
        Assert.Equal([1, 2, 3], record.Results.Select(result => result.Position));
        Assert.Equal(["src/Frete.cs", null, "src/Prazo.cs"], record.Results.Select(result => result.Path));
        Assert.Equal([true, false, true], record.Results.Select(result => result.Delivered));
        Assert.Equal([false, false, true], record.Results.Select(result => result.Stale));
        Assert.Equal((3, "Cabeçalho"), (record.Results[0].StartLine, record.Results[0].Heading));

        var results = record.Trace!["results"]!.AsArray();
        Assert.Equal("src/Frete.cs", results[0]!["filePath"]!.GetValue<string>());
        Assert.Null(results[0]!["withheld"]);
        foreach (var name in new[] { "chunkId", "filePath", "heading", "startLine" }) Assert.False(results[1]!.AsObject().ContainsKey(name));
        Assert.True(results[1]!["withheld"]!.GetValue<bool>());
        Assert.Equal(0.016, results[1]!["score"]!.GetValue<double>());
        // Quem puxou um trecho pelo mapa só fica dito se o arquivo que puxou foi entregue.
        Assert.Equal("src/Frete.cs", results[1]!["passes"]![0]!["relation"]!["injectedBy"]!.GetValue<string>());
        Assert.Null(results[2]!["passes"]![0]!["relation"]!["injectedBy"]);
        Assert.Equal(["calculo", "frete"], record.Trace["rounds"]![0]!["terms"]!.AsArray().Select(term => term!.GetValue<string>()));
        Assert.False(record.Trace.ContainsKey("desconhecida"));

        var disk = OnDisk();
        Assert.DoesNotContain(Body, disk);
        Assert.DoesNotContain("Sumiu", disk);
    }

    [Fact]
    public async Task Cada_desfecho_fica_com_o_nome_certo()
    {
        await Run(new FakeSearch { Trace = Trace() });
        var empty = Recorded();
        Assert.Equal((SearchOutcomes.Empty, 0, 0), (empty.Outcome, empty.Retrieved, empty.Delivered));
        Assert.NotNull(empty.Trace);
        _store.Delete(_harness.ProjectId, empty.Id);

        await Run(new FakeSearch { Indexed = false });
        var notIndexed = Recorded();
        Assert.Equal(SearchOutcomes.NotIndexed, notIndexed.Outcome);
        Assert.Null(notIndexed.Trace);
        Assert.Null(notIndexed.TermCount);
        _store.Delete(_harness.ProjectId, notIndexed.Id);

        await Run(new FakeSearch(Hit("src/Sumiu.cs", "x")) { Trace = Trace(("src/Sumiu.cs", null)) });
        var withheld = Recorded();
        Assert.Equal((SearchOutcomes.Withheld, 1, 0, 1), (withheld.Outcome, withheld.Retrieved, withheld.Delivered, withheld.Withheld));
        Assert.False(Assert.Single(withheld.Results).Delivered);
    }

    [Fact]
    public async Task Busca_que_falha_fica_no_registro_com_o_codigo_do_erro_e_a_falha_sobe_igual()
    {
        var thrown = await Assert.ThrowsAsync<EngineException>(() => Run(new FakeSearch { Fails = new EngineException("AI_RUNTIME_UNAVAILABLE", "fora do ar") }));
        Assert.Equal("AI_RUNTIME_UNAVAILABLE", thrown.Code);
        var failed = Recorded();
        Assert.Equal((SearchOutcomes.Failed, "AI_RUNTIME_UNAVAILABLE"), (failed.Outcome, failed.Error));
        Assert.Null(failed.Stages);
        Assert.Empty(failed.Results);
        _store.Delete(_harness.ProjectId, failed.Id);

        // A resposta fora do contrato também é falha, com o código que o motor dá a ela.
        var invalid = await Assert.ThrowsAsync<EngineException>(() => Run(new FakeSearch { Schema = "outro.v1" }));
        Assert.Equal(invalid.Code, Recorded().Error);
    }

    [Fact]
    public async Task O_que_nao_e_busca_por_texto_e_o_que_foi_cancelado_nao_entram()
    {
        // Os commits que tocaram um arquivo: não há canal, posição nem nota.
        await Run(new FakeSearch(), touching: "src/Frete.cs");
        Assert.Empty(_store.List(_harness.ProjectId));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Search(new FakeSearch()).SearchAsync(_harness.Workspace, _harness.ProjectId, Query, 5, [], cancelled.Token));
        Assert.Empty(_store.List(_harness.ProjectId));

        // Projeto que não foi autorizado: a recusa sobe e nenhuma pasta nasce para ele.
        await Assert.ThrowsAnyAsync<Exception>(() =>
            Search(new FakeSearch()).SearchAsync(_harness.Workspace, "p-ffffffffffff", Query, 5, [], CancellationToken.None));
        Assert.False(Directory.Exists(Path.Combine(_harness.DataDir, "projects", "p-ffffffffffff")));

        // Quem chamou sem dizer quem é fica marcado, para a falta aparecer.
        await Run(new FakeSearch());
        Assert.Equal((SearchOrigins.Unspecified, null), (Recorded().Origin, Recorded().Client));
    }

    [Fact]
    public async Task Consulta_com_cara_de_segredo_vai_sem_o_segredo_e_sem_os_termos()
    {
        const string secret = "abcd1234efgh5678ijkl";
        var query = $"onde usa api_key={secret} no frete";

        await Run(new FakeSearch(Hit("src/Frete.cs", Frete)) { Trace = Trace(("src/Frete.cs", null)) }, query);

        var record = Recorded();
        Assert.True(record.QueryRedacted);
        Assert.Contains(SearchExecutionRecorder.SecretMarker, record.Query);
        Assert.Equal((query.Length, 2), (record.QueryLength, record.TermCount));
        var round = record.Trace!["rounds"]![0]!.AsObject();
        foreach (var name in new[] { "terms", "added", "symbolNames", "symbolStems" }) Assert.False(round.ContainsKey(name));
        Assert.False(record.Trace["results"]![0]!["passes"]![0]!.AsObject().ContainsKey("matchedTerms"));
        Assert.Equal("src/Frete.cs", record.Results[0].Path);
        Assert.DoesNotContain(secret, OnDisk());
    }

    [Fact]
    public async Task Com_a_guarda_do_texto_desligada_ficam_o_hash_o_tamanho_e_as_contagens()
    {
        _store.WritePreferences(_harness.ProjectId, new SearchExecutionPreferences(false));

        await Run(new FakeSearch(Hit("src/Frete.cs", Frete)) { Trace = Trace(("src/Frete.cs", null)) });

        var record = Recorded();
        Assert.Null(record.Query);
        Assert.False(record.QueryRedacted);
        Assert.Equal((Hashing.Sha256(Query)[..16], Query.Length, 2), (record.QueryHash, record.QueryLength, record.TermCount));
        Assert.False(record.Trace!["rounds"]![0]!.AsObject().ContainsKey("terms"));
        Assert.False(record.Trace["results"]![0]!["passes"]![0]!.AsObject().ContainsKey("matchedTerms"));
        // O caminho do trecho entregue não é texto da consulta: continua no registro.
        Assert.Equal("src/Frete.cs", record.Results[0].Path);
        Assert.DoesNotContain("calculo", OnDisk());
    }

    [Fact]
    public async Task Consulta_e_nome_da_IDE_compridos_sao_cortados()
    {
        var query = string.Concat(Enumerable.Repeat("frete ", 80));

        await Run(new FakeSearch(), query, new SearchOrigin(SearchOrigins.IdeSearch, new string('c', 200)));

        var record = Recorded();
        Assert.Equal(SearchExecutionRecorder.MaxQuery, record.Query!.Length);
        Assert.Equal(query.Length, record.QueryLength);
        Assert.Equal(Hashing.Sha256(query)[..16], record.QueryHash);
        Assert.Equal(SearchExecutionRecorder.MaxClient, record.Client!.Length);
    }

    [Fact]
    public async Task Rastro_fora_do_formato_ou_grande_demais_nao_e_guardado_e_a_busca_fica()
    {
        await Run(new FakeSearch(Hit("src/Frete.cs", Frete)) { Trace = new JsonObject { ["qualquer"] = "coisa" } });
        var malformed = Recorded();
        Assert.Null(malformed.Trace);
        Assert.Null(malformed.TermCount);
        Assert.Equal(SearchOutcomes.Delivered, malformed.Outcome);
        _store.Delete(_harness.ProjectId, malformed.Id);

        var huge = Trace(("src/Frete.cs", null));
        huge["strategy"] = new JsonObject { ["enchimento"] = new string('x', SearchTraces.MaxChars) };
        await Run(new FakeSearch(Hit("src/Frete.cs", Frete)) { Trace = huge });
        Assert.Null(Recorded().Trace);
    }

    [Fact]
    public void A_lista_de_notas_dos_candidatos_tem_teto()
    {
        var trace = Trace();
        trace["candidateScores"] = new JsonArray(Enumerable.Range(0, SearchTraces.MaxScores + 50).Select(at => (JsonNode)JsonValue.Create(1.0 / (at + 1))).ToArray());

        var kept = SearchTraces.Sanitize(trace, keepTerms: true, new HashSet<int>(), new HashSet<string>())!;

        Assert.Equal(SearchTraces.MaxScores, kept["candidateScores"]!.AsArray().Count);
        Assert.Equal(1.0, kept["candidateScores"]![0]!.GetValue<double>());
    }

    [Fact]
    public async Task Pasta_de_dados_que_nao_aceita_o_registro_nao_derruba_a_busca()
    {
        var found = await Run(new FakeSearch(Hit("src/Frete.cs", Frete)), store: new BrokenStore(_store));

        Assert.Single(found.Delivered);
        Assert.Empty(_store.List(_harness.ProjectId));
    }
}
