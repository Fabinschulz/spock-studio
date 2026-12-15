using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// A leitura do registro de buscas pelo protocolo: as contas do resumo, a preferência, o apagar e o que é recusado. Os registros são escritos à mão
// para a conta ter resposta certa conhecida; o registro que o motor grava de verdade está em SearchExecutionsContractTests.
public sealed class SearchExecutionsProtocolTests : IDisposable
{
    private readonly IntegrationHarness _harness = new();
    private readonly FileSearchExecutionStore _store;
    private readonly EngineSession _session;

    public SearchExecutionsProtocolTests()
    {
        _store = new FileSearchExecutionStore(_harness.DataDir);
        _session = new EngineSession("test", workspace: _harness.Workspace, integrations: _harness.Hub,
            searchExecutions: new SearchExecutionReader(_harness.Workspace, _store));
    }

    public void Dispose() => _harness.Dispose();

    private JsonObject Send(string method, JsonObject parameters) =>
        _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    // Relida do texto, como a interface a recebe.
    private JsonObject Call(string method, JsonObject? parameters = null)
    {
        parameters ??= [];
        parameters["projectId"] ??= _harness.ProjectId;
        var response = Send(method, parameters);
        return JsonNode.Parse((response["result"] ?? throw new InvalidOperationException(response.ToJsonString())).ToJsonString())!.AsObject();
    }

    private string? ErrorCode(string method, JsonObject parameters)
    {
        parameters["projectId"] ??= _harness.ProjectId;
        return Send(method, parameters)["error"]?["code"]?.GetValue<string>();
    }

    private SearchExecutionRecord Add(string at, string outcome, double duration, string origin, int retrieved = 0, int delivered = 0, int withheld = 0)
    {
        var when = DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture);
        var record = new SearchExecutionRecord(SearchExecutionIds.New(when), when, _harness.ProjectId, origin, null, "frete", false, "0123456789abcdef", 5, 1, 5, [],
            "idx-0123456789ab", outcome, outcome == SearchOutcomes.Failed ? "AI_RUNTIME_UNAVAILABLE" : null, duration, null, retrieved, delivered, withheld, [], null);
        _store.Append(record);
        return record;
    }

    private void Seed()
    {
        Add("2026-12-06T23:30:00Z", SearchOutcomes.Delivered, 10, SearchOrigins.IdeSearch, retrieved: 3, delivered: 2, withheld: 1);
        Add("2026-12-07T01:00:00Z", SearchOutcomes.Empty, 20, SearchOrigins.IdeSearch);
        Add("2026-12-07T02:00:00Z", SearchOutcomes.Delivered, 30, SearchOrigins.AppSearch, retrieved: 2, delivered: 2);
        Add("2026-12-07T12:00:00Z", SearchOutcomes.Withheld, 40, SearchOrigins.IdeSearch, retrieved: 1, withheld: 1);
        Add("2026-12-07T13:00:00Z", SearchOutcomes.Failed, 999, SearchOrigins.IdePromptBrief);
        Add("2026-12-07T14:00:00Z", SearchOutcomes.NotIndexed, 5, SearchOrigins.IdeSearch);
    }

    private static (double Median, double P95, int Samples) Durations(JsonNode node) =>
        (node["median"]!.GetValue<double>(), node["p95"]!.GetValue<double>(), node["samples"]!.GetValue<int>());

    [Fact]
    public void O_resumo_conta_so_o_que_esta_guardado_e_diz_o_denominador_de_cada_numero()
    {
        Seed();

        var summary = Call("search.executions.summary", new JsonObject { ["utcOffsetMinutes"] = -180 })["summary"]!;

        Assert.Equal((6, SearchExecutionRetention.Keep), (summary["executions"]!.GetValue<int>(), summary["retention"]!.GetValue<int>()));
        Assert.Equal(("2026-12-06T23:30:00.000Z", "2026-12-07T14:00:00.000Z"), (summary["since"]!.GetValue<string>(), summary["until"]!.GetValue<string>()));
        Assert.Equal("""{"delivered":2,"empty":1,"withheld":1,"notIndexed":1,"failed":1}""", summary["outcomes"]!.ToJsonString());
        Assert.Equal("""[{"origin":"ide.search","executions":4},{"origin":"app.search","executions":1},{"origin":"ide.promptBrief","executions":1}]""",
            summary["origins"]!.ToJsonString());
        // Sem resultado: das 4 buscas feitas num índice, 2 não entregaram trecho. A falha e o projeto sem índice não entram.
        Assert.Equal("""{"executions":2,"searched":4}""", summary["noResult"]!.ToJsonString());
        // Tempos de 10, 20, 30 e 40 ms: a mediana é a média dos dois do meio, e o percentil 95 de quatro amostras é a maior. Os 999 ms da falha ficam fora.
        Assert.Equal((25, 40, 4), Durations(summary["durationMs"]!));
        Assert.Equal("""{"retrieved":6,"delivered":4,"withheld":2}""", summary["chunks"]!.ToJsonString());

        // O dia é o de quem lê: em UTC-3, as três primeiras buscas são do dia 6.
        var days = summary["days"]!.AsArray();
        Assert.Equal(["2026-12-06", "2026-12-07"], days.Select(day => day!["day"]!.GetValue<string>()));
        Assert.Equal((3, 1, 0), (days[0]!["executions"]!.GetValue<int>(), days[0]!["noResult"]!.GetValue<int>(), days[0]!["failed"]!.GetValue<int>()));
        Assert.Equal((20, 30, 3), Durations(days[0]!["durationMs"]!));
        Assert.Equal((3, 1, 1), (days[1]!["executions"]!.GetValue<int>(), days[1]!["noResult"]!.GetValue<int>(), days[1]!["failed"]!.GetValue<int>()));
        Assert.Equal((40, 40, 1), Durations(days[1]!["durationMs"]!));

        var utc = Call("search.executions.summary")["summary"]!["days"]!.AsArray();
        Assert.Equal([1, 5], utc.Select(day => day!["executions"]!.GetValue<int>()));
    }

    [Fact]
    public void Sem_busca_guardada_o_resumo_nao_inventa_numero()
    {
        var summary = Call("search.executions.summary")["summary"]!;

        Assert.Equal(0, summary["executions"]!.GetValue<int>());
        Assert.Null(summary["since"]);
        Assert.Null(summary["durationMs"]);
        Assert.Equal("""{"executions":0,"searched":0}""", summary["noResult"]!.ToJsonString());
        Assert.Empty(summary["days"]!.AsArray());
    }

    [Fact]
    public void Dia_so_com_falha_fica_sem_tempo_em_vez_de_zero()
    {
        Add("2026-12-07T13:00:00Z", SearchOutcomes.Failed, 999, SearchOrigins.IdeSearch);

        var summary = Call("search.executions.summary")["summary"]!;

        Assert.Null(summary["durationMs"]);
        Assert.Null(summary["days"]![0]!["durationMs"]);
        Assert.Equal(1, summary["days"]![0]!["failed"]!.GetValue<int>());
    }

    [Fact]
    public void A_lista_pode_trazer_tudo_o_que_a_retencao_guarda_da_mais_nova_para_a_mais_antiga()
    {
        // Mais que a retenção, como fica o registro entre uma poda e outra: o pedido máximo devolve só as mais novas.
        var total = SearchExecutionRetention.Keep + 5;
        var start = DateTimeOffset.Parse("2026-12-01T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        for (var minute = 0; minute < total; minute++)
            Add(start.AddMinutes(minute).ToString("O", System.Globalization.CultureInfo.InvariantCulture), SearchOutcomes.Empty, 1, SearchOrigins.IdeSearch);

        var list = Call("search.executions.list", new JsonObject { ["limit"] = SearchExecutionReader.MaxLimit })["executions"]!.AsArray();

        Assert.Equal(SearchExecutionRetention.Keep, SearchExecutionReader.MaxLimit);
        Assert.Equal(SearchExecutionRetention.Keep, list.Count);
        var times = list.Select(item => DateTimeOffset.Parse(item!["executedAt"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(start.AddMinutes(total - 1), times[0]);
        Assert.Equal(start.AddMinutes(total - SearchExecutionRetention.Keep), times[^1]);
        Assert.Equal(times.OrderByDescending(time => time), times);
        Assert.Equal(list.Count, list.Select(item => item!["id"]!.GetValue<string>()).Distinct().Count());
    }

    [Fact]
    public void A_lista_vem_da_mais_nova_para_a_mais_antiga_sem_o_rastro_e_o_detalhe_traz_o_resto()
    {
        Seed();

        var list = Call("search.executions.list", new JsonObject { ["limit"] = 2 })["executions"]!.AsArray();
        Assert.Equal([SearchOutcomes.NotIndexed, SearchOutcomes.Failed], list.Select(item => item!["outcome"]!.GetValue<string>()));
        Assert.False(list[0]!.AsObject().ContainsKey("trace"));
        Assert.False(list[0]!.AsObject().ContainsKey("results"));
        Assert.Equal(6, Call("search.executions.list")["executions"]!.AsArray().Count);

        var detail = Call("search.executions.get", new JsonObject { ["executionId"] = list[1]!["id"]!.GetValue<string>() })["execution"]!.AsObject();
        Assert.Equal("AI_RUNTIME_UNAVAILABLE", detail["error"]!.GetValue<string>());
        Assert.True(detail.ContainsKey("trace"));
        Assert.Empty(detail["results"]!.AsArray());
    }

    [Fact]
    public void A_preferencia_do_projeto_e_lida_e_trocada_pelo_protocolo()
    {
        Assert.True(Call("search.preferences.get")["keepQueryText"]!.GetValue<bool>());

        Assert.False(Call("search.preferences.set", new JsonObject { ["keepQueryText"] = false })["keepQueryText"]!.GetValue<bool>());
        Assert.False(Call("search.preferences.get")["keepQueryText"]!.GetValue<bool>());
        Assert.False(_store.ReadPreferences(_harness.ProjectId).KeepQueryText);
        // De outro projeto, nada mudou.
        Assert.True(_store.ReadPreferences(_harness.OtherProjectId).KeepQueryText);

        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode("search.preferences.set", []));
    }

    [Fact]
    public void Apagar_o_historico_tira_as_buscas_deste_projeto_e_deixa_a_preferencia()
    {
        Seed();
        _store.WritePreferences(_harness.ProjectId, new SearchExecutionPreferences(false));
        var other = new SearchExecutionRecord(SearchExecutionIds.New(_harness.Clock.UtcNow), _harness.Clock.UtcNow, _harness.OtherProjectId, SearchOrigins.IdeSearch, null,
            "frete", false, "0123456789abcdef", 5, 1, 5, [], null, SearchOutcomes.Empty, null, 1, null, 0, 0, 0, [], null);
        _store.Append(other);

        Assert.Equal(6, Call("search.executions.clear")["removed"]!.GetValue<int>());

        Assert.Empty(Call("search.executions.list")["executions"]!.AsArray());
        Assert.False(_store.ReadPreferences(_harness.ProjectId).KeepQueryText);
        Assert.NotNull(_store.Find(_harness.OtherProjectId, other.Id));
        Assert.Equal(0, Call("search.executions.clear")["removed"]!.GetValue<int>());
    }

    [Fact]
    public void Pedido_fora_do_formato_e_recusado()
    {
        var record = Add("2026-12-07T12:00:00Z", SearchOutcomes.Delivered, 10, SearchOrigins.IdeSearch);

        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode("search.executions.list", new JsonObject { ["limit"] = 0 }));
        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode("search.executions.list", new JsonObject { ["limit"] = SearchExecutionReader.MaxLimit + 1 }));
        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode("search.executions.summary", new JsonObject { ["utcOffsetMinutes"] = 900 }));
        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode("search.executions.summary", new JsonObject { ["utcOffsetMinutes"] = "tarde" }));
        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode("search.executions.get", new JsonObject { ["executionId"] = "../" + record.Id }));
        Assert.Equal("SEARCH_EXECUTION_NOT_FOUND",
            ErrorCode("search.executions.get", new JsonObject { ["executionId"] = SearchExecutionIds.New(_harness.Clock.UtcNow) }));
    }

    [Theory]
    [InlineData("search.executions.list")]
    [InlineData("search.executions.get")]
    [InlineData("search.executions.summary")]
    [InlineData("search.executions.clear")]
    [InlineData("search.preferences.get")]
    [InlineData("search.preferences.set")]
    public void Projeto_que_nao_foi_autorizado_nao_le_nem_muda_nada(string method)
    {
        var record = Add("2026-12-07T12:00:00Z", SearchOutcomes.Delivered, 10, SearchOrigins.IdeSearch);

        var code = ErrorCode(method, new JsonObject { ["projectId"] = "p-ffffffffffff", ["executionId"] = record.Id, ["keepQueryText"] = false });

        Assert.NotNull(code);
        Assert.NotEqual(ProtocolErrorCodes.InvalidParams, code);
        Assert.False(Directory.Exists(Path.Combine(_harness.DataDir, "projects", "p-ffffffffffff")));
        Assert.Single(_store.List(_harness.ProjectId));
    }
}
