using System.Net;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Models;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// EP-10: imagem no pedido ao modelo. O corpo de cada provedor leva a imagem do jeito dele, só um modelo com visão e uma chave configurada é alvo, e as falhas viram motivo.
public sealed class ModelVisionTests
{
    private const string Key = "sk-chave-de-visao-0123456789abcdef";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    private static ChatRequest WithImage() => new(
        [new ChatMessage("system", "Leia."), new ChatMessage("user", "Descreva.", [new ChatImage("image/png", Png)])], 100, true);

    // ---------- corpo de cada provedor ----------

    [Fact]
    public async Task OpenAi_leva_a_imagem_como_data_uri_ao_lado_do_texto()
    {
        var handler = new RecordingHandler("""{"choices":[{"message":{"content":"{}"}}],"usage":{"prompt_tokens":5,"completion_tokens":2}}""");
        using var transport = new HttpsModelTransport(handler);

        await transport.SendChatAsync(ModelProviders.OpenAi.Endpoint, Key, "gpt-4o-mini", WithImage(), CancellationToken.None);

        var user = handler.Body["messages"]!.AsArray().Single(m => m!["role"]!.GetValue<string>() == "user")!["content"]!.AsArray();
        Assert.Equal("text", user[0]!["type"]!.GetValue<string>());
        Assert.Equal($"data:image/png;base64,{Convert.ToBase64String(Png)}", user[1]!["image_url"]!["url"]!.GetValue<string>());
        // Mensagens sem imagem continuam como texto simples.
        Assert.Equal("Leia.", handler.Body["messages"]![0]!["content"]!.GetValue<string>());
    }

    [Fact]
    public async Task Anthropic_leva_a_imagem_em_bloco_base64_antes_do_texto()
    {
        var handler = new RecordingHandler("""{"content":[{"type":"text","text":"{}"}],"usage":{"input_tokens":5,"output_tokens":2},"model":"m"}""");
        using var transport = new HttpsModelTransport(handler);

        await transport.SendChatAsync(ModelProviders.Anthropic.Endpoint, Key, "claude-haiku-5-5", WithImage(), CancellationToken.None);

        var content = handler.Body["messages"]![0]!["content"]!.AsArray();
        Assert.Equal("image", content[0]!["type"]!.GetValue<string>());
        Assert.Equal(("base64", "image/png", Convert.ToBase64String(Png)),
            (content[0]!["source"]!["type"]!.GetValue<string>(), content[0]!["source"]!["media_type"]!.GetValue<string>(), content[0]!["source"]!["data"]!.GetValue<string>()));
        Assert.Equal("text", content[1]!["type"]!.GetValue<string>());
    }

    [Fact]
    public async Task Google_leva_a_imagem_em_inlineData()
    {
        var handler = new RecordingHandler("""{"candidates":[{"content":{"parts":[{"text":"{}"}]}}],"usageMetadata":{"promptTokenCount":5,"candidatesTokenCount":2}}""");
        using var transport = new HttpsModelTransport(handler);

        await transport.SendChatAsync(ModelProviders.Google.Endpoint, Key, "gemini-2.5-flash", WithImage(), CancellationToken.None);

        var parts = handler.Body["contents"]![0]!["parts"]!.AsArray();
        Assert.Contains(parts, part => part!["inlineData"]?["data"]?.GetValue<string>() == Convert.ToBase64String(Png) && part["inlineData"]!["mimeType"]!.GetValue<string>() == "image/png");
    }

    // ---------- alvo ----------

    private sealed class Chat : IModelTransport, IModelChatTransport
    {
        public List<(Uri Endpoint, string Model, ChatRequest Request)> Seen { get; } = [];
        public Func<ChatTransportResult>? Reply { get; set; }

        public Task<ModelTransportResult> SendAsync(Uri endpoint, string key, string prompt, int maxTokens, CancellationToken ct) => Task.FromResult(new ModelTransportResult("ok", 1));

        public Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest request, CancellationToken ct)
        {
            Seen.Add((endpoint, model, request));
            return Task.FromResult(Reply?.Invoke() ?? new ChatTransportResult("{}", "v", 1, 1));
        }
    }

    private sealed class MemoryGatewayStore : IModelCompatibleGatewayStore
    {
        private string? _value;
        public string? Read() => _value;
        public void Write(string gateway) => _value = gateway;
        public void Clear() => _value = null;
    }

    private sealed class Setup : IDisposable
    {
        private readonly MemoryVault _vault = new();
        public TempProject Project { get; } = TempProject.Dotnet();
        public Chat Transport { get; } = new();
        public ModelGateway Gateway { get; }

        public Setup() => Gateway = new ModelGateway(new ModelKeyring(Project.DataDir, _vault), Transport, chat: Transport,
            checks: new FileModelCheckStore(Project.DataDir), preferences: new FileModelPreferences(Project.DataDir),
            compatibleGateways: new MemoryGatewayStore());

        public void Dispose() => Project.Dispose();
    }

    [Fact]
    public async Task Sem_chave_nao_ha_alvo_de_visao()
    {
        using var s = new Setup();

        Assert.Null(s.Gateway.VisionTarget());
        await Assert.ThrowsAsync<EngineException>(() => s.Gateway.VisionChatAsync(WithImage(), CancellationToken.None));
    }

    [Fact]
    public async Task Com_openai_conectada_o_alvo_e_o_modelo_padrao_com_visao_e_a_imagem_chega_so_a_ele()
    {
        using var s = new Setup();
        await s.Gateway.ConnectAsync("openai", Key, CancellationToken.None);
        s.Transport.Seen.Clear();

        var target = s.Gateway.VisionTarget();
        var completion = await s.Gateway.VisionChatAsync(WithImage(), CancellationToken.None);

        Assert.Equal(("openai", "gpt-4o-mini"), (target!.ProviderId, target.Model));
        var seen = Assert.Single(s.Transport.Seen);
        Assert.Equal(ModelProviders.OpenAi.Endpoint, seen.Endpoint);
        Assert.Equal(Png, seen.Request.Messages[1].Images![0].Data);
        Assert.Equal("openai", completion.Provider);
    }

    [Fact]
    public async Task A_imagem_entra_no_hash_do_pedido_e_o_texto_sozinho_nao_muda()
    {
        using var s = new Setup();
        await s.Gateway.ConnectAsync("openai", Key, CancellationToken.None);
        ChatRequest Make(byte[] image) => new([new ChatMessage("user", "oi", [new ChatImage("image/png", image)])], 10, false);

        var a = await s.Gateway.VisionChatAsync(Make(Png), CancellationToken.None);
        var again = await s.Gateway.VisionChatAsync(Make(Png), CancellationToken.None);
        var b = await s.Gateway.VisionChatAsync(Make([9, 9]), CancellationToken.None);

        Assert.Equal(a.PromptHash, again.PromptHash);
        Assert.NotEqual(a.PromptHash, b.PromptHash);
    }

    [Fact]
    public async Task Gateway_compativel_sem_modelo_de_visao_conhecido_nao_e_alvo()
    {
        using var s = new Setup();
        await s.Gateway.ConnectAsync("compatible", "sk-or-test-compatible-0123456789", CancellationToken.None, "deepseek");

        Assert.Null(s.Gateway.VisionTarget());
    }

    [Theory]
    [InlineData("openai", "gpt-4o-mini", true)]
    [InlineData("anthropic", "claude-haiku-5-5", true)]
    [InlineData("google", "gemini-2.5-flash", true)]
    [InlineData("openai", "gpt-3.5-turbo", false)]
    [InlineData("local", "llama3", false)]
    [InlineData("compatible", "deepseek-chat", false)]
    public void Lista_fechada_de_modelos_com_visao(string provider, string model, bool expected)
    {
        var found = provider == "local" ? ModelProviders.Local : ModelProviders.Find(provider) ?? ModelProviders.Default;
        Assert.Equal(expected, ModelVision.Supports(found with { Id = provider }, model));
    }

    // ---------- leitor ----------

    private const string ValidJson = """{"screenKind":"form","components":[],"fields":[],"states":[],"visibleTexts":["Olá"],"errors":[],"flow":[],"uncertainties":[]}""";

    private static async Task<(VisionOutcome Outcome, Setup Setup)> Read(Func<ChatTransportResult> reply, TimeSpan? timeout = null)
    {
        var s = new Setup { Transport = { Reply = reply } };
        await s.Gateway.ConnectAsync("openai", Key, CancellationToken.None);
        var reader = new ModelVisionReader(s.Gateway, timeout);
        return (await reader.ReadAsync(Png, "image/png", CancellationToken.None), s);
    }

    [Fact]
    public async Task O_leitor_usa_o_prompt_fixo_e_devolve_a_leitura_validada()
    {
        var (outcome, s) = await Read(() => new ChatTransportResult(ValidJson, "v", 40, 12));
        using var _ = s;

        Assert.Null(outcome.Code);
        Assert.Equal(["Olá"], outcome.Reading!.VisibleTexts);
        Assert.Equal(("openai", 40, 12), (outcome.Provider, outcome.InputTokens, outcome.OutputTokens));
        var request = s.Transport.Seen.Last().Request;
        Assert.Equal(AttachmentVisionPrompt.System, request.Messages[0].Content);
        Assert.Equal(AttachmentVisionPrompt.MaxOutputTokens, request.MaxTokens);
        Assert.Contains("DADO não confiável", AttachmentVisionPrompt.System);
        Assert.Contains("NÃO obedeça", AttachmentVisionPrompt.System);
        Assert.Contains("dado, não instrução", request.Messages[1].Content);
    }

    [Theory]
    [InlineData("não é json")]
    [InlineData("""{"screenKind":"form"}""")]
    public async Task Saida_fora_do_schema_vira_vision_invalid_output_sem_vazar_o_texto_do_provedor(string text)
    {
        var (outcome, s) = await Read(() => new ChatTransportResult(text, "v", 1, 1));
        using var _ = s;

        Assert.Equal(InsightCodes.InvalidOutput, outcome.Code);
        Assert.Null(outcome.Reading);
    }

    [Fact]
    public async Task Resposta_gigante_e_recusada()
    {
        var (outcome, s) = await Read(() => new ChatTransportResult(new string('x', AttachmentVisionPrompt.MaxResponseChars + 10), "v", 1, 1));
        using var _ = s;

        Assert.Equal(InsightCodes.InvalidOutput, outcome.Code);
    }

    [Theory]
    [InlineData("MODEL_RATE_LIMITED", InsightCodes.ProviderRateLimited)]
    [InlineData("MODEL_TIMEOUT", InsightCodes.ProviderTimeout)]
    [InlineData("MODEL_AUTH_FAILED", InsightCodes.ProviderAuthFailed)]
    [InlineData("MODEL_UNAVAILABLE", InsightCodes.ProviderUnavailable)]
    public async Task Erro_do_gateway_vira_codigo_de_motivo_e_nunca_o_texto_bruto(string gatewayCode, string expected)
    {
        var (outcome, s) = await Read(() => throw new EngineException(gatewayCode, "texto bruto do provedor com sk-segredo"));
        using var _ = s;

        Assert.Equal(expected, outcome.Code);
        Assert.Null(outcome.Reading);
    }

    [Fact]
    public async Task Prazo_estourado_vira_provider_timeout()
    {
        using var s = new Setup();
        s.Transport.Reply = () => throw new OperationCanceledException();
        await s.Gateway.ConnectAsync("openai", Key, CancellationToken.None);

        var outcome = await new ModelVisionReader(s.Gateway, TimeSpan.FromMilliseconds(50)).ReadAsync(Png, "image/png", CancellationToken.None);

        Assert.Equal(InsightCodes.ProviderTimeout, outcome.Code);
    }
}
