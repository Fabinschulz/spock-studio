using System.Net;
using System.Text;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Models.Local;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public class LocalModelGatewayTests
{
    private const string LocalRef = "qwen2.5-coder:7b";
    private static readonly ChatRequest Request = new([new ChatMessage("user", "oi")], 64, false);

    private sealed class Selection(string? chosen) : ILocalModelSelection
    {
        public string? Read() => chosen;
        public void Write(string modelRef) { }
        public void Clear() { }
    }

    private sealed class Preferences(params (string Purpose, string Model)[] chosen) : IModelPreferences
    {
        public IReadOnlyDictionary<string, string> Read() => chosen.ToDictionary(entry => entry.Purpose, entry => entry.Model);
        public void Write(string purpose, string? model) { }
        public void Clear() { }
    }

    private sealed class Chat(bool localDown = false) : IModelChatTransport
    {
        public List<(Uri Endpoint, string Key, string Model)> Calls { get; } = [];

        public Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest request, CancellationToken ct)
        {
            Calls.Add((endpoint, key, model));
            if (localDown && ModelProviders.ByEndpoint(endpoint)?.Id == ModelProviders.Local.Id)
                throw new EngineException("MODEL_UNAVAILABLE", "O modelo não pôde ser contactado (ConnectionRefused).");
            return Task.FromResult(new ChatTransportResult("resposta", model, 5, 3));
        }
    }

    private sealed class NoProbe : IModelTransport
    {
        public Task<ModelTransportResult> SendAsync(Uri endpoint, string key, string prompt, int maxTokens, CancellationToken ct) =>
            Task.FromResult(new ModelTransportResult("ok", 1));
    }

    private static ModelGateway Gateway(bool withKey, string? selected, Chat chat, IModelPreferences? preferences = null) =>
        new(new FakeModelSettings(withKey), new NoProbe(), chat: chat, preferences: preferences, localModel: new Selection(selected));

    [Fact]
    public async Task Sem_chave_o_modelo_em_uso_responde_sem_chave_e_conta_como_modelo_configurado()
    {
        var chat = new Chat();
        var gateway = Gateway(withKey: false, LocalRef, chat);

        Assert.Equal(new ModelStatus(true, "local"), gateway.Status());
        var completion = await gateway.ChatAsync(Request, CancellationToken.None);

        var call = Assert.Single(chat.Calls);
        Assert.Equal(LocalEngines.Ollama.ChatEndpoint, call.Endpoint);
        Assert.Equal("", call.Key);
        Assert.Equal(LocalRef, call.Model);
        Assert.Equal("local", completion.Provider);
        Assert.Null(completion.FallbackFrom);
        Assert.Equal(0, completion.CostUsd);
    }

    [Fact]
    public async Task Com_chave_o_modelo_local_vem_primeiro_e_a_nuvem_fica_de_reserva()
    {
        var chat = new Chat();
        var gateway = Gateway(withKey: true, LocalRef, chat);

        var completion = await gateway.ChatAsync(Request, CancellationToken.None);

        Assert.Equal("local", completion.Provider);
        Assert.Single(chat.Calls);
    }

    [Fact]
    public async Task Motor_local_fora_do_ar_passa_para_a_nuvem_e_diz_de_quem_veio()
    {
        var chat = new Chat(localDown: true);
        var gateway = Gateway(withKey: true, LocalRef, chat);

        var completion = await gateway.ChatAsync(Request, CancellationToken.None);

        Assert.Equal("openai", completion.Provider);
        Assert.Equal("local", completion.FallbackFrom);
        Assert.Equal(2, chat.Calls.Count);
    }

    [Fact]
    public async Task Motor_local_fora_do_ar_e_sem_reserva_diz_o_que_fazer()
    {
        var gateway = Gateway(withKey: false, LocalRef, new Chat(localDown: true));

        var failure = await Assert.ThrowsAsync<EngineException>(() => gateway.ChatAsync(Request, CancellationToken.None));

        Assert.Equal("MODEL_UNAVAILABLE", failure.Code);
        Assert.Contains("Ollama", failure.Message);
        Assert.DoesNotContain("ConnectionRefused", failure.Message);
    }

    [Fact]
    public async Task Finalidade_com_modelo_de_nuvem_escolhido_continua_na_nuvem()
    {
        var chat = new Chat();
        var gateway = Gateway(withKey: true, LocalRef, chat, new Preferences((ModelPurposes.Judge, "gpt-4o")));

        var judged = await gateway.ChatAsync(Request, CancellationToken.None, ModelPurposes.Judge);
        var other = await gateway.ChatAsync(Request, CancellationToken.None, ModelPurposes.Assistant);

        Assert.Equal("openai", judged.Provider);
        Assert.Equal("gpt-4o", judged.Model);
        Assert.Equal("local", other.Provider);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("modelo-fora-do-catalogo")]
    public async Task Sem_escolha_valida_nada_muda(string? selected)
    {
        var chat = new Chat();
        var gateway = Gateway(withKey: false, selected, chat);

        Assert.False(gateway.Status().Configured);
        var failure = await Assert.ThrowsAsync<EngineException>(() => gateway.ChatAsync(Request, CancellationToken.None));

        Assert.Equal("MODEL_NOT_CONFIGURED", failure.Code);
        Assert.Empty(chat.Calls);
    }

    [Fact]
    public void O_modelo_local_nao_e_um_provedor_para_conectar_chave()
    {
        var gateway = Gateway(withKey: false, LocalRef, new Chat());

        Assert.DoesNotContain(ModelProviders.All, provider => provider.Id == "local");
        Assert.Null(ModelProviders.Find("local"));
        Assert.DoesNotContain(gateway.Connection().Providers, provider => provider.Id == "local");
    }

    [Fact]
    public void Transporte_aceita_so_o_endereco_exato_do_motor_local()
    {
        Assert.Equal("local", ModelProviders.ByEndpoint(LocalEngines.Ollama.ChatEndpoint)?.Id);

        Assert.Null(ModelProviders.ByEndpoint(new Uri("http://127.0.0.1:11435/v1/chat/completions")));
        Assert.Null(ModelProviders.ByEndpoint(new Uri("http://localhost:11434/v1/chat/completions")));
        Assert.Null(ModelProviders.ByEndpoint(new Uri("http://127.0.0.1:11434/api/delete")));
        Assert.Null(ModelProviders.ByEndpoint(new Uri("http://192.168.0.10:11434/v1/chat/completions")));
    }

    [Fact]
    public async Task Chamada_ao_motor_local_sai_sem_cabecalho_de_autenticacao()
    {
        var handler = new Recording();
        using var transport = new HttpsModelTransport(handler);

        var result = await transport.SendChatAsync(LocalEngines.Ollama.ChatEndpoint, "", LocalRef, Request, CancellationToken.None);

        Assert.Equal("resposta", result.Text);
        Assert.Null(handler.Authorization);
        Assert.Contains(LocalRef, handler.Body);

        var denied = await Assert.ThrowsAsync<EngineException>(() =>
            transport.SendChatAsync(new Uri("http://127.0.0.1:9/v1/chat/completions"), "", LocalRef, Request, CancellationToken.None));
        Assert.Equal("MODEL_ENDPOINT_DENIED", denied.Code);
    }

    private sealed class Recording : HttpMessageHandler
    {
        public string? Authorization { get; private set; } = "não chamou";
        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization?.ToString();
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            var json = """{"choices":[{"message":{"content":"resposta"}}],"usage":{"total_tokens":4}}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
}
