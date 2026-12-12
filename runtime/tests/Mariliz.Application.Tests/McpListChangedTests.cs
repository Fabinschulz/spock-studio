using System.IO.Pipelines;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// F3: a lista das leituras de nuvem acompanha o que o projeto libera no meio da sessão, sem reiniciar a IDE.
public sealed class McpListChangedTests
{
    private static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(30);

    private static McpTool Tool(string name, string reply = "ok") => new(
        new McpToolInfo(name, name, "Teste.", new JsonObject { ["type"] = "object", ["properties"] = new JsonObject(), ["additionalProperties"] = false }),
        _ => reply);

    private sealed class Live
    {
        public IReadOnlyList<McpTool> Tools { get; set; } = [];
        public bool Failing { get; set; }

        public IReadOnlyList<McpTool> Read() => Failing ? throw new IOException("registro em escrita") : Tools;
    }

    // Uma IDE de verdade: lê o que o servidor manda na hora que manda, incluindo as notificações, que não têm id.
    private sealed class Session : IAsyncDisposable
    {
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
        private readonly Pipe _toServer = new();
        private readonly Pipe _fromServer = new();
        private readonly CancellationTokenSource _stop = new(Wait * 3);
        private readonly Task _running;
        private readonly StreamReader _reader;
        private Task<string?>? _pending;
        private int _next = 1;

        public Session(McpServer server)
        {
            _running = server.RunAsync(_toServer.Reader.AsStream(), _fromServer.Writer.AsStream(), _stop.Token);
            _reader = new StreamReader(_fromServer.Reader.AsStream(), Encoding.UTF8);
        }

        public async Task<JsonObject> OpenAsync()
        {
            var hello = await RequestAsync(McpWire.Initialize(id: 0), 0);
            await SendAsync(McpWire.Initialized);
            return hello;
        }

        public async Task<JsonObject> RequestAsync(string line, int id)
        {
            await SendAsync(line);
            while (await NextAsync(Wait) is { } message)
                if (message["id"]?.GetValue<int>() == id) return message;
            throw new InvalidOperationException("O servidor não respondeu.");
        }

        public async Task<IReadOnlyList<string>> ToolNamesAsync()
        {
            var reply = await RequestAsync(McpWire.Request(_next, "tools/list"), _next++);
            return reply["result"]!["tools"]!.AsArray().Select(tool => tool!["name"]!.GetValue<string>()).ToList();
        }

        public async Task<JsonObject> CallAsync(string tool)
        {
            var reply = await RequestAsync(McpWire.Request(_next, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = new JsonObject() }), _next++);
            return reply;
        }

        public async Task SendAsync(string line)
        {
            var input = _toServer.Writer.AsStream();
            await input.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), _stop.Token);
            await input.FlushAsync(_stop.Token);
        }

        // Nulo quando nada chegou no prazo; a leitura pendente fica guardada para não perder a linha que vier depois.
        public async Task<JsonObject?> NextAsync(TimeSpan timeout)
        {
            _pending ??= _reader.ReadLineAsync(_stop.Token).AsTask();
            if (await Task.WhenAny(_pending, Task.Delay(timeout)) != _pending) return null;
            var line = await _pending;
            _pending = null;
            return line is null ? null : JsonNode.Parse(line)!.AsObject();
        }

        public async ValueTask DisposeAsync()
        {
            await _toServer.Writer.CompleteAsync();
            await _stop.CancelAsync();
            try { await _running; } catch (OperationCanceledException) { }
        }
    }

    private static McpServer Server(Live live, IReadOnlyList<McpTool>? fixedTools = null) =>
        new("1.2.3", fixedTools ?? [Tool("list_projects")], liveTools: live.Read, watchInterval: Fast);

    [Fact]
    public async Task Anuncia_listChanged_so_quando_ha_lista_viva()
    {
        await using var withLive = new Session(Server(new Live()));
        await using var without = new Session(new McpServer("1.2.3", [Tool("list_projects")]));

        var liveHello = await withLive.OpenAsync();
        var fixedHello = await without.OpenAsync();

        Assert.True(liveHello["result"]!["capabilities"]!["tools"]!["listChanged"]!.GetValue<bool>());
        Assert.True(fixedHello["result"]!["capabilities"]!["tools"]?["listChanged"] is null
                    || !fixedHello["result"]!["capabilities"]!["tools"]!["listChanged"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_lista_viva_e_recalculada_a_cada_tools_list()
    {
        var live = new Live();
        await using var session = new Session(Server(live));
        await session.OpenAsync();

        Assert.Equal(["list_projects"], await session.ToolNamesAsync());
        live.Tools = [Tool("aws_s3_buckets")];
        // O vigia não precisa ter rodado: quem pede a lista sempre recebe a de agora.
        Assert.Equal(["list_projects", "aws_s3_buckets"], await session.ToolNamesAsync());
    }

    [Fact]
    public async Task Avisa_a_IDE_quando_a_lista_muda_e_so_quando_muda()
    {
        var live = new Live { Tools = [Tool("aws_s3_buckets")] };
        await using var session = new Session(Server(live));
        await session.OpenAsync();
        await session.ToolNamesAsync();

        Assert.Null(await session.NextAsync(TimeSpan.FromMilliseconds(400)));

        live.Tools = [Tool("aws_s3_buckets"), Tool("aws_ec2_instances")];
        var notice = await session.NextAsync(TimeSpan.FromSeconds(8));

        Assert.Equal("notifications/tools/list_changed", notice?["method"]?.GetValue<string>());
        Assert.False(notice!.ContainsKey("id"));
        Assert.Equal(["list_projects", "aws_s3_buckets", "aws_ec2_instances"], await session.ToolNamesAsync());
        Assert.Null(await session.NextAsync(TimeSpan.FromMilliseconds(400)));

        live.Tools = [];
        Assert.Equal("notifications/tools/list_changed", (await session.NextAsync(TimeSpan.FromSeconds(8)))?["method"]?.GetValue<string>());
    }

    [Fact]
    public async Task Sem_a_IDE_ter_pedido_a_lista_nao_ha_o_que_avisar()
    {
        var live = new Live();
        await using var session = new Session(Server(live));
        await session.OpenAsync();

        live.Tools = [Tool("aws_s3_buckets")];

        Assert.Null(await session.NextAsync(TimeSpan.FromMilliseconds(500)));
    }

    [Fact]
    public async Task Ferramenta_liberada_agora_ja_pode_ser_chamada_sem_reler_a_lista()
    {
        var live = new Live();
        await using var session = new Session(Server(live));
        await session.OpenAsync();
        await session.ToolNamesAsync();

        live.Tools = [Tool("aws_s3_buckets", "dois buckets")];
        var reply = await session.CallAsync("aws_s3_buckets");

        Assert.Equal("dois buckets", reply["result"]!["content"]![0]!["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task Leitura_retirada_continua_chegando_a_ferramenta_que_a_recusa()
    {
        var live = new Live { Tools = [Tool("aws_s3_buckets", "ainda aqui")] };
        await using var session = new Session(Server(live));
        await session.OpenAsync();
        await session.ToolNamesAsync();

        live.Tools = [];
        var reply = await session.CallAsync("aws_s3_buckets");

        // Quem confere a liberação é a ferramenta (POLICY_DENIED e ide.denied); sumir da lista não vira "não existe".
        Assert.Equal("ainda aqui", reply["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.Equal(-32602, (await session.CallAsync("nunca_existiu"))["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task Registro_ilegivel_mantem_a_ultima_lista_boa_e_o_servidor_segue()
    {
        var live = new Live { Tools = [Tool("aws_s3_buckets")] };
        await using var session = new Session(Server(live));
        await session.OpenAsync();
        await session.ToolNamesAsync();

        live.Failing = true;

        Assert.Equal(["list_projects", "aws_s3_buckets"], await session.ToolNamesAsync());
        Assert.Null(await session.NextAsync(TimeSpan.FromMilliseconds(400)));
    }

    [Fact]
    public async Task Fechar_a_sessao_para_o_vigia()
    {
        var live = new Live { Tools = [Tool("aws_s3_buckets")] };
        var session = new Session(Server(live));
        await session.OpenAsync();
        await session.ToolNamesAsync();

        await session.DisposeAsync();
    }
}
