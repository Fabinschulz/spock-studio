using System.Net;
using System.Text;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public class OpenRouterCatalogTests
{
    private const string Key = "sk-or-test-openrouter-catalog-7c2d41xx";

    [Fact]
    public void Parse_marca_gratis_so_com_todo_pricing_zero()
    {
        var json = """
            {"data":[
              {"id":"meta-llama/llama-3.2-3b-instruct:free","pricing":{"prompt":"0","completion":"0","request":"0"},"architecture":{"output_modalities":["text"]}},
              {"id":"openai/gpt-4o-mini","pricing":{"prompt":"0.15","completion":"0.6"},"architecture":{"output_modalities":["text"]}},
              {"id":"vendor/image-only","pricing":{"prompt":"0","completion":"0"},"architecture":{"output_modalities":["image"]}},
              {"id":"bad id!","pricing":{"prompt":"0","completion":"0"}}
            ]}
            """;

        var models = OpenRouterCatalog.Parse(json);

        Assert.Equal(2, models.Count);
        var free = Assert.Single(models, model => model.Free);
        Assert.Equal("meta-llama/llama-3.2-3b-instruct:free", free.Id);
        Assert.Contains("Grátis", free.Name);
        Assert.False(models.Single(model => model.Id == "openai/gpt-4o-mini").Free);
    }

    [Fact]
    public void IsFree_recusa_taxa_positiva_em_qualquer_campo()
    {
        Assert.False(OpenRouterCatalog.IsFree(System.Text.Json.Nodes.JsonNode.Parse("""{"prompt":"0","completion":"0","request":"1"}""")));
        Assert.True(OpenRouterCatalog.IsFree(System.Text.Json.Nodes.JsonNode.Parse("""{"prompt":"0","completion":"0","request":"0"}""")));
        Assert.False(OpenRouterCatalog.IsFree(null));
    }

    [Fact]
    public async Task Conectar_openrouter_descobre_catalogo_e_aceita_modelo_gratis()
    {
        var body = """
            {"data":[
              {"id":"meta-llama/llama-3.2-3b-instruct:free","pricing":{"prompt":"0","completion":"0"},"architecture":{"output_modalities":["text"]}},
              {"id":"openai/gpt-4o-mini","pricing":{"prompt":"0.15","completion":"0.6"},"architecture":{"output_modalities":["text"]}}
            ]}
            """;
        using var s = new Setup(new CatalogHandler(body));

        var connection = await s.Gateway.ConnectAsync("compatible", Key, CancellationToken.None, "openrouter");
        var provider = Assert.Single(connection.Providers, item => item.Id == "compatible");

        Assert.Contains(provider.Models, model => model.Id == "meta-llama/llama-3.2-3b-instruct:free" && model.Free);
        Assert.Contains(provider.Gateways!.Single(item => item.Id == "openrouter").Models,
            model => model.Id == "meta-llama/llama-3.2-3b-instruct:free");

        s.Gateway.SetPurposeModel(ModelPurposes.Workflow, "meta-llama/llama-3.2-3b-instruct:free");
        var purpose = s.Gateway.Connection().Purposes.Single(item => item.Id == ModelPurposes.Workflow);
        Assert.Equal("meta-llama/llama-3.2-3b-instruct:free", purpose.Model);
        Assert.False(purpose.IsDefault);
    }

    [Fact]
    public async Task Falha_no_catalogo_mantem_lista_estatica()
    {
        using var s = new Setup(new CatalogHandler("{}", HttpStatusCode.InternalServerError));

        var connection = await s.Gateway.ConnectAsync("compatible", Key, CancellationToken.None, "openrouter");
        var provider = Assert.Single(connection.Providers, item => item.Id == "compatible");

        Assert.Equal(ModelCompatibleGateways.OpenRouter.Models.Count, provider.Models.Count);
        Assert.Contains(provider.Models, model => model.Id == "openai/gpt-4o-mini");
    }

    private sealed class CatalogHandler(string catalogBody, HttpStatusCode catalogStatus = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get
                && request.RequestUri?.AbsolutePath == ModelCompatibleGateways.OpenRouterCatalogEndpoint.AbsolutePath)
            {
                return Task.FromResult(new HttpResponseMessage(catalogStatus)
                {
                    Content = new StringContent(catalogBody, Encoding.UTF8, "application/json"),
                    RequestMessage = request
                });
            }

            // Probe / chat do ConnectAsync.
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"choices":[{"message":{"content":"ok"}}],"usage":{"total_tokens":2}}""", Encoding.UTF8, "application/json"),
                RequestMessage = request
            });
        }
    }

    private sealed class MemoryGatewayStore : IModelCompatibleGatewayStore
    {
        public string? Value { get; private set; }
        public string? Read() => Value;
        public void Write(string gateway) => Value = gateway;
        public void Clear() => Value = null;
    }

    private sealed class MemoryCatalogCache : IOpenRouterCatalogCache
    {
        public IReadOnlyList<ModelOption>? Models { get; private set; }
        public IReadOnlyList<ModelOption>? Read() => Models;
        public void Write(IReadOnlyList<ModelOption> models) => Models = models;
        public void Clear() => Models = null;
    }

    private sealed class Setup : IDisposable
    {
        private readonly MemoryVault _vault = new();
        public TempProject Project { get; } = TempProject.Dotnet();
        public ModelGateway Gateway { get; }
        private readonly OpenRouterCatalogClient _catalog;

        public Setup(HttpMessageHandler handler)
        {
            _catalog = new OpenRouterCatalogClient(handler);
            var transport = new HttpsModelTransport(handler);
            Gateway = new ModelGateway(new ModelKeyring(Project.DataDir, _vault), transport, chat: transport,
                checks: new FileModelCheckStore(Project.DataDir), preferences: new FileModelPreferences(Project.DataDir),
                compatibleGateways: new MemoryGatewayStore(), openRouterCatalog: _catalog, openRouterCache: new MemoryCatalogCache());
        }

        public void Dispose()
        {
            _catalog.Dispose();
            Project.Dispose();
        }
    }
}
