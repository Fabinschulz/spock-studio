using System.Diagnostics;
using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// Item 13 da auditoria de 2026-12-17: limite de taxa por ferramenta e prazo global por chamada, com recusa de código estável.
public sealed class McpLimitsTests
{
    private readonly MemoryAudit _audit = new();

    private static McpToolInfo Info(string name) =>
        new(name, name, "Ferramenta de teste.", new JsonObject { ["type"] = "object", ["additionalProperties"] = false }, ServerAudits: true);

    private static string[] Calls(string tool, int count) =>
        [.. Enumerable.Range(1, count).Select(id => McpWire.Request(id, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = new JsonObject() }))];

    private static IReadOnlyList<JsonObject> Session(McpServer server, params string[] lines) =>
        McpWire.Exchange(server, [McpWire.Initialize(client: "claude-code"), McpWire.Initialized, .. lines]).Skip(1).ToList();

    private static string Text(JsonObject reply) => reply["result"]!["content"]![0]!["text"]!.GetValue<string>();

    private static string? Code(JsonObject reply) => reply["result"]!["_meta"]?[McpDispatcher.ErrorCodeMeta]?.GetValue<string>();

    private sealed class ManualTime : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Interlocked.Read(ref _ticks);
        public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, (long)by.TotalMilliseconds);
    }

    [Fact]
    public void Passou_do_limite_da_janela_a_ferramenta_nem_e_chamada_e_a_recusa_tem_codigo_estavel()
    {
        var reached = 0;
        var tool = new McpTool(Info("lida"), (McpCall _) => { Interlocked.Increment(ref reached); return Task.FromResult("ok"); });
        var limits = new McpLimits(3, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(30));
        var server = new McpServer("1.2.3", [tool], _audit, limits: limits, time: new ManualTime());

        var replies = Session(server, Calls("lida", 5));

        Assert.All(replies.Take(3), reply => Assert.Null(Code(reply)));
        foreach (var refused in replies.Skip(3))
        {
            Assert.True(refused["result"]!["isError"]!.GetValue<bool>());
            Assert.Equal("RATE_LIMITED", Code(refused));
            Assert.StartsWith("[RATE_LIMITED] ", Text(refused));
            Assert.Contains("lida", Text(refused));
            Assert.Contains("60 s", Text(refused));
        }
        Assert.Equal(2, replies.Count(reply => Code(reply) == "RATE_LIMITED"));
        Assert.Equal(3, reached);
    }

    [Fact]
    public void O_limite_e_por_ferramenta_e_a_janela_libera_de_novo_com_o_tempo()
    {
        var time = new ManualTime();
        var server = new McpServer("1.2.3",
            [new McpTool(Info("a"), (McpCall _) => Task.FromResult("a")), new McpTool(Info("b"), (McpCall _) => Task.FromResult("b"))],
            _audit, limits: new McpLimits(1, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)), time: time);
        var call = (string name, int id) => McpWire.Request(id, "tools/call", new JsonObject { ["name"] = name, ["arguments"] = new JsonObject() });

        var first = Session(server, call("a", 1), call("a", 2), call("b", 3));
        time.Advance(TimeSpan.FromSeconds(11));
        var later = Session(server, call("a", 1));

        Assert.Null(Code(first[0]));
        Assert.Equal("RATE_LIMITED", Code(first[1]));
        Assert.Null(Code(first[2]));
        Assert.Null(Code(later[0]));
    }

    [Fact]
    public void A_recusa_por_taxa_deixa_rastro_sem_argumentos_nem_segredo()
    {
        var server = new McpServer("1.2.3", [new McpTool(Info("lida"), (McpCall _) => Task.FromResult("ok"))], _audit,
            limits: new McpLimits(1, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(30)), time: new ManualTime());
        var secret = new JsonObject { ["name"] = "lida", ["arguments"] = new JsonObject { ["query"] = "token-sigiloso-123" } };

        Session(server, McpWire.Request(1, "tools/call", (JsonObject)secret.DeepClone()), McpWire.Request(2, "tools/call", (JsonObject)secret.DeepClone()));

        var refused = _audit.Entries.Select(entry => JsonNode.Parse(entry.Detail)!).Single(json => json["errorCode"]?.GetValue<string>() == "RATE_LIMITED");
        Assert.Equal(("lida", "refused", "claude-code"),
            (refused["tool"]!.GetValue<string>(), refused["outcome"]!.GetValue<string>(), refused["client"]!.GetValue<string>()));
        Assert.True(refused["retryAfterSeconds"]!.GetValue<int>() >= 1);
        Assert.DoesNotContain(_audit.Entries, entry => entry.Detail.Contains("sigiloso", StringComparison.Ordinal));
    }

    [Fact]
    public void Ferramenta_que_ignora_o_cancelamento_volta_como_TIMEOUT_no_prazo_em_vez_de_pendurar()
    {
        var stuck = new McpTool(Info("presa"), async (McpCall _) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(40), CancellationToken.None);
            return "tarde demais";
        });
        var server = new McpServer("1.2.3", [stuck], _audit, limits: new McpLimits(60, TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(300)));
        var watch = Stopwatch.StartNew();

        var reply = Session(server, Calls("presa", 1))[0];

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"esperou {watch.Elapsed.TotalSeconds:F1}s");
        Assert.True(reply["result"]!["isError"]!.GetValue<bool>());
        Assert.StartsWith("[TIMEOUT] ", Text(reply));
        Assert.Equal("TIMEOUT", Code(reply));
        var logged = JsonNode.Parse(Assert.Single(_audit.Entries).Detail)!;
        Assert.Equal("TIMEOUT", logged["errorCode"]!.GetValue<string>());
    }

    [Fact]
    public void O_prazo_cancela_o_token_que_a_ferramenta_recebe()
    {
        var saw = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var tool = new McpTool(Info("coopera"), async (McpCall call) =>
        {
            try { await Task.Delay(TimeSpan.FromSeconds(40), call.Ct); }
            catch (OperationCanceledException) { saw.TrySetResult(true); throw; }
            return "x";
        });
        var server = new McpServer("1.2.3", [tool], _audit, limits: new McpLimits(60, TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(300)));

        var reply = Session(server, Calls("coopera", 1))[0];

        Assert.Equal("TIMEOUT", Code(reply));
        Assert.True(saw.Task.Wait(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Chamada_dentro_do_prazo_e_do_limite_segue_como_antes()
    {
        var server = new McpServer("1.2.3", [new McpTool(Info("rapida"), (McpCall _) => Task.FromResult("pronto"))], _audit);

        var reply = Session(server, Calls("rapida", 1))[0];

        Assert.Null(Code(reply));
        Assert.Equal("pronto", Text(reply));
    }

    [Fact]
    public void Variaveis_de_ambiente_ajustam_o_limite_e_valor_invalido_cai_no_padrao()
    {
        var set = McpLimits.FromEnvironment(name => name switch
        {
            McpLimits.CallsVariable => "10", McpLimits.WindowVariable => "5", McpLimits.TimeoutVariable => "20", _ => null
        });
        var bad = McpLimits.FromEnvironment(name => name switch
        {
            McpLimits.CallsVariable => "0", McpLimits.WindowVariable => "abc", McpLimits.TimeoutVariable => "-3", _ => null
        });

        Assert.Equal(new McpLimits(10, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(20)), set);
        Assert.Equal(McpLimits.Default, bad);
        Assert.Equal(McpLimits.Default, McpLimits.FromEnvironment(_ => null));
    }
}
