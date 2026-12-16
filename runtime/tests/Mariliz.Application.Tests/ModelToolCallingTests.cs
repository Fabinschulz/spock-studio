using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O contrato de ferramentas é o mesmo para os três formatos: oferecer, receber o pedido de chamada e devolver o resultado.
public class ModelToolCallingTests
{
    private const string OpenAiKey = "sk-test-openai-ferramentas-4c1e";
    private const string AnthropicKey = "sk-ant-test-ferramentas-8d2f_x";
    private const string GoogleKey = "AIzaSyTestFerramentas-2b7c_x9de4f11";

    private static readonly ChatTool ListTasks = new("list_open_tasks", "Lista as tarefas abertas do projeto.",
        new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["mine"] = new JsonObject { ["type"] = "boolean" } },
            ["additionalProperties"] = false
        });

    private static readonly ChatToolCall Call = new("call_1", "list_open_tasks", new JsonObject { ["mine"] = true });

    // Uma volta completa: o modelo pediu a ferramenta, o chamador executou e devolve o resultado.
    private static ChatRequest RoundTrip() => new(
    [
        new ChatMessage(ChatRoles.System, "Use as ferramentas."),
        new ChatMessage(ChatRoles.User, "Liste minhas tarefas."),
        new ChatMessage(ChatRoles.Assistant, "", ToolCalls: [Call]),
        new ChatMessage(ChatRoles.Tool, "2 tarefas: APP-1, APP-2.", ToolCallId: "call_1")
    ], 256, false, [ListTasks]);

    [Fact]
    public async Task OpenAI_recebe_as_ferramentas_a_chamada_e_o_resultado_no_formato_dele()
    {
        var handler = new RecordingHandler(new JsonObject
        {
            ["model"] = "gpt-x",
            ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["content"] = "São 2." } }),
            ["usage"] = new JsonObject { ["prompt_tokens"] = 10, ["completion_tokens"] = 3 }
        }.ToJsonString());
        using var transport = new HttpsModelTransport(handler);

        var result = await transport.SendChatAsync(ModelProviders.OpenAi.Endpoint, OpenAiKey, "gpt-x", RoundTrip(), CancellationToken.None);

        var tool = handler.Body["tools"]![0]!;
        Assert.Equal("function", tool["type"]!.GetValue<string>());
        Assert.Equal("list_open_tasks", tool["function"]!["name"]!.GetValue<string>());
        var messages = handler.Body["messages"]!.AsArray();
        Assert.Equal("{\"mine\":true}", messages[2]!["tool_calls"]![0]!["function"]!["arguments"]!.GetValue<string>());
        Assert.Null(messages[2]!["content"]);
        Assert.Equal(("tool", "call_1"), (messages[3]!["role"]!.GetValue<string>(), messages[3]!["tool_call_id"]!.GetValue<string>()));
        Assert.Equal("São 2.", result.Text);
        Assert.Null(result.ToolCalls);
    }

    [Fact]
    public async Task OpenAI_devolve_as_chamadas_que_o_modelo_pediu()
    {
        var handler = new RecordingHandler(new JsonObject
        {
            ["model"] = "gpt-x",
            ["choices"] = new JsonArray(new JsonObject
            {
                ["message"] = new JsonObject
                {
                    ["content"] = null,
                    ["tool_calls"] = new JsonArray(new JsonObject
                    {
                        ["id"] = "call_9", ["type"] = "function",
                        ["function"] = new JsonObject { ["name"] = "list_open_tasks", ["arguments"] = "{\"mine\":false}" }
                    })
                }
            })
        }.ToJsonString());
        using var transport = new HttpsModelTransport(handler);

        var result = await transport.SendChatAsync(ModelProviders.OpenAi.Endpoint, OpenAiKey, "gpt-x",
            new ChatRequest([new ChatMessage("user", "liste")], 64, false, [ListTasks]), CancellationToken.None);

        var call = Assert.Single(result.ToolCalls!);
        Assert.Equal(("call_9", "list_open_tasks", false), (call.Id, call.Name, call.Arguments["mine"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task OpenAI_com_argumentos_fora_de_um_objeto_e_resposta_invalida()
    {
        var handler = new RecordingHandler(new JsonObject
        {
            ["choices"] = new JsonArray(new JsonObject
            {
                ["message"] = new JsonObject
                {
                    ["tool_calls"] = new JsonArray(new JsonObject
                    {
                        ["id"] = "c", ["function"] = new JsonObject { ["name"] = "list_open_tasks", ["arguments"] = "[1,2" }
                    })
                }
            })
        }.ToJsonString());
        using var transport = new HttpsModelTransport(handler);

        var error = await Assert.ThrowsAsync<EngineException>(() => transport.SendChatAsync(ModelProviders.OpenAi.Endpoint, OpenAiKey, "gpt-x",
            new ChatRequest([new ChatMessage("user", "liste")], 64, false, [ListTasks]), CancellationToken.None));
        Assert.Equal("MODEL_INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public async Task Anthropic_junta_os_resultados_numa_vez_do_usuario_e_le_o_tool_use()
    {
        var handler = new RecordingHandler(new JsonObject
        {
            ["model"] = "claude-x",
            ["content"] = new JsonArray(
                new JsonObject { ["type"] = "text", ["text"] = "Vou olhar." },
                new JsonObject { ["type"] = "tool_use", ["id"] = "toolu_2", ["name"] = "list_open_tasks", ["input"] = new JsonObject { ["mine"] = true } }),
            ["usage"] = new JsonObject { ["input_tokens"] = 20, ["output_tokens"] = 5 }
        }.ToJsonString());
        using var transport = new HttpsModelTransport(handler);

        var second = new ChatToolCall("call_2", "list_open_tasks", []);
        var request = RoundTrip() with
        {
            Messages =
            [
                new ChatMessage(ChatRoles.User, "Liste."),
                new ChatMessage(ChatRoles.Assistant, "Olhando.", ToolCalls: [Call, second]),
                new ChatMessage(ChatRoles.Tool, "A", ToolCallId: "call_1"),
                new ChatMessage(ChatRoles.Tool, "B", ToolCallId: "call_2")
            ]
        };
        var result = await transport.SendChatAsync(ModelProviders.Anthropic.Endpoint, AnthropicKey, "claude-x", request, CancellationToken.None);

        Assert.Equal("list_open_tasks", handler.Body["tools"]![0]!["name"]!.GetValue<string>());
        Assert.NotNull(handler.Body["tools"]![0]!["input_schema"]);
        var messages = handler.Body["messages"]!.AsArray();
        Assert.Equal(3, messages.Count);
        var assistant = messages[1]!["content"]!.AsArray();
        Assert.Equal(["text", "tool_use", "tool_use"], assistant.Select(block => block!["type"]!.GetValue<string>()));
        var results = messages[2]!["content"]!.AsArray();
        Assert.Equal("user", messages[2]!["role"]!.GetValue<string>());
        Assert.Equal(["call_1", "call_2"], results.Select(block => block!["tool_use_id"]!.GetValue<string>()));

        Assert.Equal("Vou olhar.", result.Text);
        var call = Assert.Single(result.ToolCalls!);
        Assert.Equal(("toolu_2", true), (call.Id, call.Arguments["mine"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Google_responde_pelo_nome_da_funcao_e_tira_o_que_o_esquema_dele_recusa()
    {
        var handler = new RecordingHandler(new JsonObject
        {
            ["candidates"] = new JsonArray(new JsonObject
            {
                ["content"] = new JsonObject
                {
                    ["parts"] = new JsonArray(new JsonObject
                    {
                        ["functionCall"] = new JsonObject { ["name"] = "list_open_tasks", ["args"] = new JsonObject { ["mine"] = true } }
                    })
                }
            }),
            ["usageMetadata"] = new JsonObject { ["promptTokenCount"] = 4, ["candidatesTokenCount"] = 2 }
        }.ToJsonString());
        using var transport = new HttpsModelTransport(handler);

        var result = await transport.SendChatAsync(ModelProviders.Google.Endpoint, GoogleKey, ModelProviders.Google.DefaultModel, RoundTrip(), CancellationToken.None);

        var declaration = handler.Body["tools"]![0]!["functionDeclarations"]![0]!;
        Assert.Null(declaration["parameters"]!["additionalProperties"]);
        var contents = handler.Body["contents"]!.AsArray();
        Assert.Equal("list_open_tasks", contents[1]!["parts"]![0]!["functionCall"]!["name"]!.GetValue<string>());
        Assert.Equal("list_open_tasks", contents[2]!["parts"]![0]!["functionResponse"]!["name"]!.GetValue<string>());

        var call = Assert.Single(result.ToolCalls!);
        Assert.StartsWith("call-", call.Id, StringComparison.Ordinal);
        Assert.Equal("list_open_tasks", call.Name);
    }

    [Fact]
    public async Task O_gateway_recusa_a_ferramenta_que_nao_foi_oferecida()
    {
        var chat = new ScriptedToolChat(new ChatToolCall("x", "delete_everything", []));
        var gateway = new ModelGateway(new EnvModelSettings("openai", OpenAiKey), new NoTransport(), chat: chat);

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            gateway.ChatAsync(new ChatRequest([new ChatMessage("user", "oi")], 64, false, [ListTasks]), CancellationToken.None));
        Assert.Equal("MODEL_INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public async Task O_gateway_tira_o_segredo_dos_argumentos_nos_dois_sentidos()
    {
        var chat = new ScriptedToolChat(new ChatToolCall("c2", "list_open_tasks", new JsonObject { ["note"] = $"chave {OpenAiKey}" }));
        var gateway = new ModelGateway(new EnvModelSettings("openai", OpenAiKey), new NoTransport(), chat: chat);
        var leaky = new ChatToolCall("c1", "list_open_tasks", new JsonObject { ["note"] = $"veio {OpenAiKey}" });

        var completion = await gateway.ChatAsync(new ChatRequest(
        [
            new ChatMessage("user", "oi"),
            new ChatMessage("assistant", "", ToolCalls: [leaky]),
            new ChatMessage("tool", "ok", ToolCallId: "c1")
        ], 64, false, [ListTasks]), CancellationToken.None);

        Assert.DoesNotContain(OpenAiKey, chat.Seen!.Messages[1].ToolCalls![0].Arguments.ToJsonString());
        Assert.DoesNotContain(OpenAiKey, completion.RequestedTools[0].Arguments.ToJsonString());
    }

    [Theory]
    [InlineData("json")]
    [InlineData("orphan")]
    [InlineData("name")]
    [InlineData("unanswered")]
    public async Task Pedido_mal_montado_e_recusado_antes_de_sair(string problem)
    {
        var chat = new ScriptedToolChat(null);
        var gateway = new ModelGateway(new EnvModelSettings("openai", OpenAiKey), new NoTransport(), chat: chat);
        ChatRequest request = problem switch
        {
            "json" => new([new ChatMessage("user", "oi")], 64, true, [ListTasks]),
            "orphan" => new([new ChatMessage("user", "oi"), new ChatMessage("tool", "x", ToolCallId: "nada")], 64, false, [ListTasks]),
            "name" => new([new ChatMessage("user", "oi")], 64, false, [ListTasks with { Name = "Listar Tarefas" }]),
            _ => new([new ChatMessage("user", "oi"), new ChatMessage("assistant", "", ToolCalls: [Call])], 64, false, [ListTasks])
        };

        var error = await Assert.ThrowsAsync<EngineException>(() => gateway.ChatAsync(request, CancellationToken.None));
        Assert.Equal("MODEL_TOOLS_INVALID", error.Code);
        Assert.Null(chat.Seen);
    }

    private sealed class ScriptedToolChat(ChatToolCall? reply) : IModelChatTransport
    {
        public ChatRequest? Seen { get; private set; }

        public Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest request, CancellationToken ct)
        {
            Seen = request;
            return Task.FromResult(new ChatTransportResult("", model, 3, 2, reply is null ? null : [reply]));
        }
    }

    private sealed class NoTransport : IModelTransport
    {
        public Task<ModelTransportResult> SendAsync(Uri endpoint, string key, string prompt, int maxTokens, CancellationToken ct) =>
            throw new InvalidOperationException("Não deveria chamar.");
    }
}
