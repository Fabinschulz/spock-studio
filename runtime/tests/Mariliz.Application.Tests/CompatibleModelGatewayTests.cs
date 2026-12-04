using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public class CompatibleModelGatewayTests
{
    private const string Key = "sk-or-test-compatible-fase-hub-7c2d41";

    private sealed class Capture : IModelTransport, IModelChatTransport
    {
        public List<(Uri Endpoint, string Key, string? Model)> Seen { get; } = [];

        public Task<ModelTransportResult> SendAsync(Uri endpoint, string key, string prompt, int maxTokens, CancellationToken ct)
        {
            Seen.Add((endpoint, key, null));
            return Task.FromResult(new ModelTransportResult("ok", 2));
        }

        public Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest request, CancellationToken ct)
        {
            Seen.Add((endpoint, key, model));
            return Task.FromResult(new ChatTransportResult("resposta", "versao", 3, 4));
        }
    }

    private sealed class MemoryGatewayStore : IModelCompatibleGatewayStore
    {
        public string? Value { get; private set; }
        public string? Read() => Value;
        public void Write(string gateway) => Value = gateway;
        public void Clear() => Value = null;
    }

    private sealed class Setup : IDisposable
    {
        private readonly MemoryVault _vault = new();
        public TempProject Project { get; } = TempProject.Dotnet();
        public Capture Transport { get; } = new();
        public MemoryGatewayStore Gateways { get; } = new();
        public ModelGateway Gateway { get; }

        public Setup() =>
            Gateway = new ModelGateway(new ModelKeyring(Project.DataDir, _vault), Transport, chat: Transport,
                checks: new FileModelCheckStore(Project.DataDir), preferences: new FileModelPreferences(Project.DataDir),
                compatibleGateways: Gateways);

        public void Dispose() => Project.Dispose();
    }

    [Fact]
    public void Allowlist_so_aceita_hosts_conhecidos_e_https()
    {
        Assert.Equal("compatible", ModelProviders.ByEndpoint(ModelCompatibleGateways.OpenRouter.Endpoint)?.Id);
        Assert.Equal("compatible", ModelProviders.ByEndpoint(ModelCompatibleGateways.Groq.Endpoint)?.Id);
        Assert.Null(ModelProviders.ByEndpoint(new Uri("https://evil.example/v1/chat/completions")));
        Assert.Null(ModelProviders.ByEndpoint(new Uri("http://openrouter.ai/api/v1/chat/completions")));
        Assert.Null(ModelCompatibleGateways.Find("localhost"));
    }

    [Fact]
    public async Task Conectar_compatible_exige_gateway_da_lista_e_usa_o_endpoint_dele()
    {
        using var s = new Setup();

        var denied = await Assert.ThrowsAsync<EngineException>(() =>
            s.Gateway.ConnectAsync("compatible", Key, CancellationToken.None));
        Assert.Equal("MODEL_GATEWAY_DENIED", denied.Code);

        var connection = await s.Gateway.ConnectAsync("compatible", Key, CancellationToken.None, "groq");

        var provider = Assert.Single(connection.Providers, item => item.Id == "compatible");
        Assert.Equal(("groq", true, "connected"), (provider.Gateway, provider.Configured, provider.Status));
        Assert.Equal(ModelCompatibleGateways.Groq.Endpoint, s.Transport.Seen.Single().Endpoint);
        Assert.Equal("groq", s.Gateways.Value);
        Assert.Equal(3, provider.Gateways!.Count);
    }

    [Fact]
    public async Task Chat_compatible_vai_ao_host_allowlisted_com_o_modelo_dele()
    {
        using var s = new Setup();
        await s.Gateway.ConnectAsync("compatible", Key, CancellationToken.None, "deepseek");
        s.Transport.Seen.Clear();

        var reply = await s.Gateway.ChatAsync(new ChatRequest([new ChatMessage("user", "oi")], 32, false), CancellationToken.None);

        Assert.Equal((ModelCompatibleGateways.DeepSeek.Endpoint, Key, "deepseek-chat"), s.Transport.Seen.Single());
        Assert.Equal(("compatible", null, "deepseek-chat"), (reply.Provider, reply.FallbackFrom, reply.Model));
    }

    [Fact]
    public async Task Url_livre_e_gateway_em_provedor_fixo_sao_recusados()
    {
        using var s = new Setup();
        await s.Gateway.ConnectAsync("openai", "sk-test-openai-compatible-hub-7c2d41xx", CancellationToken.None);

        var wrong = await Assert.ThrowsAsync<EngineException>(() =>
            s.Gateway.ConnectAsync("openai", "sk-test-openai-compatible-hub-7c2d41xx", CancellationToken.None, "openrouter"));
        Assert.Equal("MODEL_GATEWAY_DENIED", wrong.Code);
        Assert.Null(ModelProviders.ByEndpoint(new Uri("https://api.openai.com.evil/v1/chat/completions")));
    }

    [Fact]
    public async Task Trocar_gateway_descarta_modelo_que_nao_existe_no_novo()
    {
        using var s = new Setup();
        await s.Gateway.ConnectAsync("compatible", Key, CancellationToken.None, "openrouter");
        s.Gateway.SetPurposeModel(ModelPurposes.Workflow, "openai/gpt-4o");

        await s.Gateway.ConnectAsync("compatible", Key, CancellationToken.None, "groq");
        var purpose = s.Gateway.Connection().Purposes.Single(item => item.Id == ModelPurposes.Workflow);

        Assert.Equal(("compatible", "llama-3.3-70b-versatile", true), (purpose.Provider, purpose.Model, purpose.IsDefault));
    }
}
