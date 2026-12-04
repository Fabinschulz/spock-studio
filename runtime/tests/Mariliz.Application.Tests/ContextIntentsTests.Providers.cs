using Mariliz.Application.Cloud;
using Mariliz.Application.Compatibility;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Iac;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Models;
using Mariliz.Core.Discovery;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// PB-5 (docs/project-brain/README.md §4.7): o pacote de contexto é do projeto, não do modelo. Trocar o provedor no Hub de Modelos não pode
// mudar o que a IDE recebe nem a conta de tokens, senão o mesmo pedido teria duas respostas "com base em quê".
public sealed partial class ContextIntentsTests
{
    private const string OpenAiKey = "sk-test-openai-contexto-pb5-7c2d41xx";
    private const string AnthropicKey = "sk-ant-" + "api03-AbCdEfGhIjKlMnOpQrStUvWxYz0123";

    // O provedor que responde ao teste de conexão sem rede. Depois de conectado, compor contexto não pode chamá-lo.
    private sealed class OfflineModel : IModelTransport, IModelChatTransport
    {
        public int Calls { get; private set; }

        public Task<ModelTransportResult> SendAsync(Uri endpoint, string key, string prompt, int maxTokens, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new ModelTransportResult("ok", 2));
        }

        public Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new ChatTransportResult("resposta", "versao", 3, 4));
        }
    }

    private sealed record Delivered(string Json, string Text, ContextDeliveryRecord Record);

    private async Task<List<Delivered>> EveryPackageAsync(SpyTokenizers tokenizers)
    {
        var deliveries = new MemoryDeliveries();
        // Sem cache: cada rodada compõe do zero, senão a segunda só devolveria o pacote da primeira.
        var engine = Recording(search: new FakeIndex(IndexedHit(OrderFile, OrderCode, 1, "OrderService")), index: new IndexStore { State = Indexed("resumo-a") },
            deliveries: deliveries, tokenizers: tokenizers);
        var packages = new List<ContextPackage>();
        foreach (var intent in ContextIntents.Available) packages.Add(engine.Compose(_h.ProjectId, intent, destination: FromIde));
        packages.Add(await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, null, OrderFile, destination: FromIde));
        packages.Add(await engine.ComposeAsync(_h.ProjectId, ContextIntents.Investigation, null, "#7", destination: FromIde));
        return [.. packages.Select((package, i) => new Delivered(ContextBootstrapTool.Structured(package).ToJsonString(), package.Text, deliveries.Records[i]))];
    }

    [Fact]
    public async Task O_mesmo_pedido_da_o_mesmo_pacote_com_provedores_de_modelo_diferentes()
    {
        var integration = await LinkGitHubAsync(IdeLevel.Items);
        Sync(integration);
        Profile([new ProfileTool("test", "dotnet test", "dotnet test")], new ProjectModule("api", "dotnet", ".NET", "net8.0", ProjectModules.Stack, Confidence.High, []));
        Decide("Adotar fila", "Usar fila para pedidos.", "Desacopla o checkout.");
        CloudLink("l-aws", "c-aws", "Conta de dev", true, "aws.ec2.vpcs");
        IacFiles();
        Operation("iac-plan", IacOperationKind.Plan, TimeSpan.FromHours(2), summary: Summary(1, 2, 0, 0));
        BlockedReview(integration);
        _h.Project.Write(OrderFile, OrderCode);

        var provider = new OfflineModel();
        var hub = new ModelGateway(new ModelKeyring(_h.DataDir, _h.Vault), provider, chat: provider, checks: new FileModelCheckStore(_h.DataDir),
            clock: _h.Clock, preferences: new FileModelPreferences(_h.DataDir));
        await hub.ConnectAsync(ModelProviders.OpenAi.Id, OpenAiKey, CancellationToken.None);
        await hub.ConnectAsync(ModelProviders.Anthropic.Id, AnthropicKey, CancellationToken.None);
        var probes = provider.Calls;
        var tokenizers = new SpyTokenizers();

        hub.SetDefaultProvider(ModelProviders.OpenAi.Id);
        var withOpenAi = await EveryPackageAsync(tokenizers);
        hub.SetDefaultProvider(ModelProviders.Anthropic.Id);
        Assert.Equal(ModelProviders.Anthropic.Id, hub.Status().Provider);
        var withAnthropic = await EveryPackageAsync(tokenizers);

        Assert.Equal(ContextIntents.Available.Count + 2, withOpenAi.Count);
        Assert.Equal(withOpenAi.Select(package => package.Text), withAnthropic.Select(package => package.Text));
        // O JSON é o que a IDE recebe: itens, versão, tokens usados e o método da contagem.
        Assert.Equal(withOpenAi.Select(package => package.Json), withAnthropic.Select(package => package.Json));
        // E o registro das duas entregas diz que foi o mesmo pacote, fonte por fonte.
        Assert.Equal(withOpenAi.Select(package => (package.Record.PackageHash, package.Record.ContextVersion, package.Record.UsedTokens)),
            withAnthropic.Select(package => (package.Record.PackageHash, package.Record.ContextVersion, package.Record.UsedTokens)));
        Assert.All(withOpenAi.Zip(withAnthropic), pair => Assert.Equal(pair.First.Record.Sources, pair.Second.Record.Sources));

        // O que sustenta a igualdade: a contagem nunca pergunta de qual provedor é, e compor não fala com o modelo.
        Assert.NotEmpty(tokenizers.Asked);
        Assert.All(tokenizers.Asked, asked => Assert.Equal((null, null), asked));
        Assert.Equal(probes, provider.Calls);
        // A dobra distinguiria: perguntada pelo provedor, a conta da OpenAI é exata e a dos outros é estimativa.
        var real = new TiktokenTokenizers();
        Assert.NotEqual(real.For(ModelProviders.OpenAi.Id, "gpt-4o").Method, real.For(ModelProviders.Anthropic.Id, "claude-haiku-5-5").Method);
    }
}
