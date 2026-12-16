using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// Resposta aos poucos (fatia 3b): o fio SSE dos três formatos é montado à mão a partir da documentação de cada provedor. Nenhuma
// chamada a provedor real; o que estes testes provam é a leitura do fio, não que o provedor mande exatamente isto hoje.
public class ModelStreamingTests
{
    private const string OpenAiKey = "sk-test-openai-stream-4c1e";
    private const string AnthropicKey = "sk-ant-test-stream-8d2f_x";
    private const string GoogleKey = "AIzaSyTestStream-2b7c_x9de4f11aa";

    private static ChatRequest Question(bool json = false) => new([new ChatMessage(ChatRoles.User, "Oi")], 256, json);

    private static string Sse(params string[] events) => string.Concat(events.Select(data => $"data: {data}\n\n"));

    [Fact]
    public async Task OpenAI_manda_o_texto_aos_poucos_e_o_resultado_e_o_da_resposta_inteira()
    {
        var handler = new SseHandler(Sse(
            """{"model":"gpt-x-1","choices":[{"index":0,"delta":{"role":"assistant","content":""}}]}""",
            """{"model":"gpt-x-1","choices":[{"index":0,"delta":{"content":"Olá"}}]}""",
            """{"model":"gpt-x-1","choices":[{"index":0,"delta":{"content":", mundo"}}]}""",
            """{"model":"gpt-x-1","choices":[],"usage":{"prompt_tokens":12,"completion_tokens":4,"total_tokens":16}}""",
            "[DONE]"));
        using var transport = new HttpsModelTransport(handler);
        var pieces = new List<string>();

        var result = await transport.StreamChatAsync(ModelProviders.OpenAi.Endpoint, OpenAiKey, "gpt-x", Question(), pieces.Add, CancellationToken.None);

        Assert.Equal(["Olá", ", mundo"], pieces);
        Assert.Equal(("Olá, mundo", "gpt-x-1", 12, 4), (result.Text, result.ModelVersion, result.InputTokens, result.OutputTokens));
        Assert.True(handler.Body["stream"]!.GetValue<bool>());
        Assert.True(handler.Body["stream_options"]!["include_usage"]!.GetValue<bool>());
    }

    [Fact]
    public async Task OpenAI_junta_a_chamada_de_ferramenta_que_chega_em_pedacos()
    {
        var handler = new SseHandler(Sse(
            """{"model":"gpt-x","choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call_7","type":"function","function":{"name":"list_open_tasks","arguments":""}}]}}]}""",
            """{"model":"gpt-x","choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"{\"mi"}}]}}]}""",
            """{"model":"gpt-x","choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"ne\":true}"}}]}}]}""",
            "[DONE]"));
        using var transport = new HttpsModelTransport(handler);
        var pieces = new List<string>();

        var result = await transport.StreamChatAsync(ModelProviders.OpenAi.Endpoint, OpenAiKey, "gpt-x", Question(), pieces.Add, CancellationToken.None);

        Assert.Empty(pieces);
        var call = Assert.Single(result.ToolCalls!);
        Assert.Equal(("call_7", "list_open_tasks", "{\"mine\":true}"), (call.Id, call.Name, call.Arguments.ToJsonString()));
    }

    [Fact]
    public async Task Anthropic_le_texto_ferramenta_e_uso_dos_eventos()
    {
        var handler = new SseHandler(string.Concat(
            "event: message_start\n",
            Sse("""{"type":"message_start","message":{"model":"claude-x-1","usage":{"input_tokens":20,"cache_read_input_tokens":5,"output_tokens":1}}}"""),
            Sse("""{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}"""),
            Sse("""{"type":"ping"}"""),
            Sse("""{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Vou ler "}}"""),
            Sse("""{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"as tarefas."}}"""),
            Sse("""{"type":"content_block_stop","index":0}"""),
            Sse("""{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"toolu_1","name":"list_open_tasks","input":{}}}"""),
            Sse("""{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"mine\":"}}"""),
            Sse("""{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":" true}"}}"""),
            Sse("""{"type":"content_block_stop","index":1}"""),
            Sse("""{"type":"message_delta","delta":{"stop_reason":"tool_use"},"usage":{"output_tokens":30}}"""),
            Sse("""{"type":"message_stop"}""")));
        using var transport = new HttpsModelTransport(handler);
        var pieces = new List<string>();

        var result = await transport.StreamChatAsync(ModelProviders.Anthropic.Endpoint, AnthropicKey, "claude-x", Question(), pieces.Add,
            CancellationToken.None);

        Assert.Equal(["Vou ler ", "as tarefas."], pieces);
        Assert.Equal(("Vou ler as tarefas.", "claude-x-1", 25, 30), (result.Text, result.ModelVersion, result.InputTokens, result.OutputTokens));
        var call = Assert.Single(result.ToolCalls!);
        Assert.Equal(("toolu_1", "{\"mine\":true}"), (call.Id, call.Arguments.ToJsonString()));
        Assert.True(handler.Body["stream"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Anthropic_sobrecarregado_no_meio_da_resposta_e_do_provedor()
    {
        var handler = new SseHandler(Sse(
            """{"type":"message_start","message":{"model":"claude-x","usage":{"input_tokens":3}}}""",
            """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}"""));
        using var transport = new HttpsModelTransport(handler);

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            transport.StreamChatAsync(ModelProviders.Anthropic.Endpoint, AnthropicKey, "claude-x", Question(), _ => { }, CancellationToken.None));

        Assert.Equal("MODEL_OVERLOADED", error.Code);
    }

    [Fact]
    public async Task Gemini_usa_o_endereco_de_stream_e_junta_texto_e_chamada()
    {
        var model = ModelProviders.Google.DefaultModel;
        var handler = new SseHandler(Sse(
            """{"candidates":[{"content":{"role":"model","parts":[{"text":"São "}]}}],"modelVersion":"gemini-x-001"}""",
            """{"candidates":[{"content":{"role":"model","parts":[{"text":"duas."},{"functionCall":{"name":"list_open_tasks","args":{"mine":true}}}]}}],"usageMetadata":{"promptTokenCount":9,"candidatesTokenCount":6,"totalTokenCount":15},"modelVersion":"gemini-x-001"}"""));
        using var transport = new HttpsModelTransport(handler);
        var pieces = new List<string>();

        var result = await transport.StreamChatAsync(ModelProviders.Google.Endpoint, GoogleKey, model, Question(), pieces.Add, CancellationToken.None);

        Assert.EndsWith($"/{model}:streamGenerateContent?alt=sse", handler.Uri!.AbsoluteUri);
        Assert.Equal(["São ", "duas."], pieces);
        Assert.Equal(("São duas.", 9, 6), (result.Text, result.InputTokens, result.OutputTokens));
        Assert.Equal("list_open_tasks", Assert.Single(result.ToolCalls!).Name);
    }

    [Fact]
    public async Task Pedido_em_JSON_vai_de_uma_vez_e_nao_manda_texto_parcial()
    {
        var handler = new SseHandler("""{"model":"gpt-x","choices":[{"message":{"content":"{\"ok\":true}"}}]}""", "application/json");
        using var transport = new HttpsModelTransport(handler);
        var pieces = new List<string>();

        var result = await transport.StreamChatAsync(ModelProviders.OpenAi.Endpoint, OpenAiKey, "gpt-x", Question(json: true), pieces.Add,
            CancellationToken.None);

        Assert.Null(handler.Body["stream"]);
        Assert.Empty(pieces);
        Assert.Equal("{\"ok\":true}", result.Text);
    }

    [Fact]
    public async Task Chave_recusada_antes_do_stream_e_a_mesma_recusa_da_chamada_inteira()
    {
        var handler = new SseHandler("""{"error":{"message":"bad key"}}""", "application/json", HttpStatusCode.Unauthorized);
        using var transport = new HttpsModelTransport(handler);

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            transport.StreamChatAsync(ModelProviders.OpenAi.Endpoint, OpenAiKey, "gpt-x", Question(), _ => { }, CancellationToken.None));

        Assert.Equal("MODEL_AUTH_FAILED", error.Code);
    }

    [Fact]
    public async Task Evento_que_nao_e_JSON_torna_a_resposta_invalida()
    {
        var handler = new SseHandler(Sse("""{"choices":[{"index":0,"delta":{"content":"Oi"}}]}""", "não é json"));
        using var transport = new HttpsModelTransport(handler);

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            transport.StreamChatAsync(ModelProviders.OpenAi.Endpoint, OpenAiKey, "gpt-x", Question(), _ => { }, CancellationToken.None));

        Assert.Equal("MODEL_INVALID_RESPONSE", error.Code);
    }

    // O gateway é quem limpa: a chave dividida entre dois pedaços nunca aparece nem pela metade, e o texto só vai até o último espaço.
    [Fact]
    public async Task O_texto_parcial_do_gateway_nunca_mostra_a_chave_nem_pela_metade()
    {
        const string key = "sk-proj-Q7vX2mN9pL4kR8tW1yZ6aB3cD5eF0gH2jK7nM4pQ9sT1uV";
        var chat = new PiecesChat("A chave ", key[..12], key[12..] + " vazou", " no log.");
        var gateway = new ModelGateway(new EnvModelSettings("openai", key), new UnusedTransport(), chat: chat);
        var shown = new List<string>();

        var completion = await gateway.ChatAsync(Question(), CancellationToken.None, ModelPurposes.Conversation, shown.Add);

        Assert.NotEmpty(shown);
        Assert.DoesNotContain(shown, text => text.Contains(key[..12], StringComparison.Ordinal));
        Assert.All(shown, text => Assert.True(text.Length == 0 || char.IsWhiteSpace(text[^1]), text));
        Assert.DoesNotContain(key, completion.Text);
        Assert.StartsWith("A chave ", shown[0]);
    }

    [Fact]
    public async Task Sem_retorno_o_gateway_pede_a_resposta_de_uma_vez()
    {
        var chat = new PiecesChat("Uma ", "resposta.");
        var gateway = new ModelGateway(new EnvModelSettings("openai", OpenAiKey), new UnusedTransport(), chat: chat);

        var completion = await gateway.ChatAsync(Question(), CancellationToken.None);

        Assert.False(chat.Streamed);
        Assert.Equal("Uma resposta.", completion.Text);
    }

    private sealed class SseHandler(string body, string mediaType = "text/event-stream", HttpStatusCode status = HttpStatusCode.OK)
        : HttpMessageHandler
    {
        public Uri? Uri { get; private set; }
        public JsonObject Body { get; private set; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri = request.RequestUri;
            Body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
        }
    }

    private sealed class PiecesChat(params string[] pieces) : IModelChatTransport
    {
        public bool Streamed { get; private set; }

        public Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest request, CancellationToken ct) =>
            Task.FromResult(new ChatTransportResult(string.Concat(pieces), model, 3, 3));

        public Task<ChatTransportResult> StreamChatAsync(Uri endpoint, string key, string model, ChatRequest request, Action<string> onText,
            CancellationToken ct)
        {
            Streamed = true;
            foreach (var piece in pieces) onText(piece);
            return SendChatAsync(endpoint, key, model, request, ct);
        }
    }

    private sealed class UnusedTransport : IModelTransport
    {
        public Task<ModelTransportResult> SendAsync(Uri endpoint, string key, string prompt, int maxTokens, CancellationToken ct) =>
            throw new InvalidOperationException("Não deveria chamar.");
    }
}
