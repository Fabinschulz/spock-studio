using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public class ModelGatewayTests
{
    private const string Key = "sk-test-chave-fase-j-9f3a";

    [Fact]
    public async Task Chave_fica_no_diretorio_de_dados_e_nao_volta_no_protocolo()
    {
        using var project = TempProject.Dotnet();
        var before = project.Fingerprint();
        var transport = new FakeTransport();
        var chat = new FakeChat { Reply = "eco " + Key };
        var gateway = new ModelGateway(new FileModelSettings(project.DataDir), transport, TimeSpan.FromMilliseconds(50), chat);
        var session = new EngineSession("test", models: gateway);

        var missing = session.Handle(Line("model.test", new JsonObject())).Response;
        Assert.Equal("MODEL_NOT_CONFIGURED", missing["error"]!["code"]!.GetValue<string>());
        Assert.Equal(0, transport.Calls);

        var denied = session.Handle(Line("model.save", new JsonObject { ["provider"] = "outro", ["key"] = Key })).Response;
        Assert.Equal("MODEL_PROVIDER_DENIED", denied["error"]!["code"]!.GetValue<string>());
        Assert.DoesNotContain(Key, denied.ToJsonString());

        var saved = session.Handle(Line("model.save", new JsonObject { ["provider"] = "openai", ["key"] = Key })).Response;
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("protocol", "methods", "model.status.result.schema.json"), saved["result"]));
        Assert.Equal("openai", saved["result"]!["provider"]!.GetValue<string>());
        Assert.DoesNotContain(Key, saved.ToJsonString());
        Assert.True(File.Exists(Path.Combine(project.DataDir, "model.json")));
        Assert.False(File.Exists(Path.Combine(project.Root, "model.json")));
        Assert.Contains(Key, File.ReadAllText(Path.Combine(project.DataDir, "model.json")));

        Assert.Equal(Key, transport.SeenKey);
        Assert.Equal(ModelGateway.ProbePrompt, transport.SeenPrompt);
        Assert.Equal(ModelProviders.OpenAi.Endpoint, transport.SeenEndpoint);

        var tested = session.Handle(Line("model.test", new JsonObject())).Response;
        Assert.True(tested["result"]!["configured"]!.GetValue<bool>());
        Assert.DoesNotContain(Key, tested.ToJsonString());

        var reply = await gateway.ChatAsync(new ChatRequest([new ChatMessage("user", "usar " + Key + " no texto")], 64, false), CancellationToken.None);
        Assert.DoesNotContain(Key, chat.SeenContent);
        Assert.Equal(Key, chat.SeenKey);
        Assert.Contains("[omitido]", reply.Text);
        Assert.DoesNotContain(Key, reply.Text);

        var cleared = session.Handle(Line("model.remove", new JsonObject { ["provider"] = "openai" })).Response;
        Assert.False(cleared["result"]!["configured"]!.GetValue<bool>());
        Assert.False(File.Exists(Path.Combine(project.DataDir, "model.json")));
        Assert.Equal(before, project.Fingerprint());
    }

    [Fact]
    public void Prazo_estourado_nao_revela_a_chave()
    {
        using var project = TempProject.Dotnet();
        var transport = new FakeTransport { Delay = TimeSpan.FromSeconds(5) };
        var settings = new FileModelSettings(project.DataDir);
        var gateway = new ModelGateway(settings, transport, TimeSpan.FromMilliseconds(30));
        settings.Save("openai", Key);
        var session = new EngineSession("test", models: gateway);

        var response = session.Handle(Line("model.save", new JsonObject { ["provider"] = "openai", ["key"] = Key })).Response;
        Assert.Equal("MODEL_TIMEOUT", response["error"]!["code"]!.GetValue<string>());
        Assert.DoesNotContain(Key, response.ToJsonString());
    }

    [Fact]
    public async Task Arquivo_corrompido_conta_como_modelo_ausente()
    {
        using var project = TempProject.Dotnet();
        File.WriteAllText(Path.Combine(project.DataDir, "model.json"), "{");
        var gateway = new ModelGateway(new FileModelSettings(project.DataDir), new FakeTransport());
        var status = gateway.Status();
        Assert.False(status.Configured);
        Assert.Equal("", status.Provider);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Transporte_recusa_outro_destino_e_poe_a_chave_so_no_cabecalho()
    {
        var blocked = new RecordingHandler();
        using var transport = new HttpsModelTransport(blocked);
        var denied = await Assert.ThrowsAsync<EngineException>(() =>
            transport.SendAsync(new Uri("https://evil.example/v1/chat/completions"), Key, "oi", 32, CancellationToken.None));
        Assert.Equal("MODEL_ENDPOINT_DENIED", denied.Code);
        Assert.DoesNotContain(Key, denied.Message);
        Assert.False(blocked.Called);

        var allowed = new RecordingHandler();
        using var live = new HttpsModelTransport(allowed);
        var result = await live.SendAsync(ModelProviders.OpenAi.Endpoint, Key, "oi", 32, CancellationToken.None);
        Assert.Equal("resposta", result.Text);
        Assert.Equal("Bearer " + Key, allowed.Authorization);
        Assert.DoesNotContain(Key, allowed.Body);
    }

    [Fact]
    public void Transporte_nao_impoe_prazo_proprio_o_da_conversa_e_do_ModelGateway()
    {
        // Um prazo de 15 s aqui cortava a conversa (30 s no gateway) antes da hora, e respostas longas viravam MODEL_TIMEOUT.
        using var transport = new HttpsModelTransport(new RecordingHandler());

        Assert.Equal(Timeout.InfiniteTimeSpan, transport.RequestTimeout);
    }

    [Fact]
    public async Task Prazo_da_conversa_e_configuravel()
    {
        var request = new ChatRequest([new ChatMessage("user", "oi")], 64, false);

        // Um transporte que nunca responde sozinho: só o prazo o interrompe. Com um atraso finito, a máquina carregada podia deixar o
        // atraso e o prazo vencerem juntos, e a resposta chegava antes do corte.
        var stuck = new SlowChat(Timeout.InfiniteTimeSpan);
        var tight = new ModelGateway(new EnvModelSettings("openai", Key), new FakeTransport(), chat: stuck, chatTimeout: TimeSpan.FromMilliseconds(30));
        var error = await Assert.ThrowsAsync<EngineException>(() => tight.ChatAsync(request, CancellationToken.None));
        Assert.Equal("MODEL_TIMEOUT", error.Code);

        var roomy = new ModelGateway(new EnvModelSettings("openai", Key), new FakeTransport(), chat: new SlowChat(TimeSpan.FromMilliseconds(50)), chatTimeout: TimeSpan.FromMinutes(1));
        Assert.Equal("ok", (await roomy.ChatAsync(request, CancellationToken.None)).Text);
    }

    private sealed class SlowChat(TimeSpan delay) : IModelChatTransport
    {
        public async Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest request, CancellationToken ct)
        {
            await Task.Delay(delay, ct);
            return new ChatTransportResult("ok", model, 1, 1);
        }
    }

    private static string Line(string method, JsonObject parameters) =>
        new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString();

    private sealed class FakeTransport : IModelTransport
    {
        public int Calls { get; private set; }
        public string SeenPrompt { get; private set; } = "";
        public string SeenKey { get; private set; } = "";
        public Uri? SeenEndpoint { get; private set; }
        public TimeSpan Delay { get; init; }

        public async Task<ModelTransportResult> SendAsync(Uri endpoint, string key, string prompt, int maxTokens, CancellationToken ct)
        {
            Calls++;
            SeenEndpoint = endpoint;
            SeenKey = key;
            SeenPrompt = prompt;
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct);
            return new ModelTransportResult("ok", 3);
        }
    }

    private sealed class FakeChat : IModelChatTransport
    {
        public string SeenKey { get; private set; } = "";
        public string SeenContent { get; private set; } = "";
        public string Reply { get; init; } = "ok";

        public Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest request, CancellationToken ct)
        {
            SeenKey = key;
            SeenContent = string.Join("\n", request.Messages.Select(message => message.Content));
            return Task.FromResult(new ChatTransportResult(Reply, model, 5, 3));
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public bool Called { get; private set; }
        public string Authorization { get; private set; } = "";
        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Called = true;
            Authorization = request.Headers.Authorization?.ToString() ?? "";
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            var json = """{"choices":[{"message":{"content":"resposta"}}],"usage":{"total_tokens":4}}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }
    }
}
