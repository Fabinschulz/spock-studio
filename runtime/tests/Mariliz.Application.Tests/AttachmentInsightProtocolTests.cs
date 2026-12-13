using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// EP-10: o contrato de integration.attachment.interpret|get|list. A resposta nunca leva a imagem, o arquivo nem texto bruto do provedor.
public sealed class AttachmentInsightProtocolTests : IDisposable
{
    private readonly InsightFixture _f = new();
    private readonly AttachmentInsightRequestHandler _handler;

    public AttachmentInsightProtocolTests() => _handler = new AttachmentInsightRequestHandler(_f.Service);

    public void Dispose() => _f.Dispose();

    private Task<JsonObject> Call(string method, JsonObject parameters) => _handler.HandleAsync(method, new RequestParams(parameters), CancellationToken.None);

    private JsonObject Params(string attachmentId, bool? confirm = null, string? provider = null)
    {
        var json = new JsonObject { ["projectId"] = _f.ProjectId, ["key"] = InsightFixture.Key, ["attachmentId"] = attachmentId };
        if (confirm is not null) json["confirmImageUpload"] = confirm;
        if (provider is not null) json["provider"] = provider;
        return json;
    }

    private JsonNode Golden(JsonObject response) => GoldenFixtures.Normalize(response, _f.ProjectId, _f.H.Project.Root);

    private async Task SeedAll()
    {
        await _f.Seed(("a1", "erro.txt", "text/plain", "Passo 1: abrir o carrinho\nPasso 2: pagar"u8.ToArray()), ("a2", "tela.png", "image/png", InsightFixture.Png()),
            ("a3", "scan.pdf", "application/pdf", PdfFixtures.Pdf(["q /Im1 Do Q"])));
        _f.AddNotDownloaded("a4", "video.mp4", "video/mp4", 99_000_000);
        _f.Persist();
    }

    [Fact]
    public async Task Os_metodos_estao_no_grupo_e_a_interpretacao_e_lenta()
    {
        string[] expected = [ProtocolMethods.IntegrationAttachmentInterpret, ProtocolMethods.IntegrationAttachmentGet, ProtocolMethods.IntegrationAttachmentList];
        Assert.Equal(expected.Order(), _handler.Methods.Order());
        Assert.Contains(ProtocolMethods.IntegrationAttachmentInterpret, ProtocolMethods.Slow);
        Assert.True(ProtocolDeadlines.ByMethod[ProtocolMethods.IntegrationAttachmentInterpret] > ModelVisionReader.DefaultTimeout);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task O_fluxo_lista_interpreta_e_le_de_volta_e_cada_resposta_tem_o_formato_do_contrato()
    {
        await SeedAll();

        var before = await Call(ProtocolMethods.IntegrationAttachmentList, new JsonObject { ["projectId"] = _f.ProjectId, ["key"] = InsightFixture.Key });
        var text = await Call(ProtocolMethods.IntegrationAttachmentInterpret, Params("a1"));
        var noText = await Call(ProtocolMethods.IntegrationAttachmentInterpret, Params("a3"));
        var vision = await Call(ProtocolMethods.IntegrationAttachmentInterpret, Params("a2", true, "openai"));
        var after = await Call(ProtocolMethods.IntegrationAttachmentList, new JsonObject { ["projectId"] = _f.ProjectId, ["key"] = InsightFixture.Key });
        var got = await Call(ProtocolMethods.IntegrationAttachmentGet, Params("a2"));
        _f.Vision.Outcome = () => FakeVisionReader.Fails(InsightCodes.ProviderRateLimited);
        _f.Vision.Current = new("anthropic", "Anthropic", "claude-sonnet-5-5");
        var failed = await Call(ProtocolMethods.IntegrationAttachmentInterpret, Params("a2", true, "anthropic"));

        Assert.Equal("ready", text["status"]!.GetValue<string>());
        Assert.Equal("pdf_no_text_layer", noText["code"]!.GetValue<string>());
        Assert.Equal("ready", vision["status"]!.GetValue<string>());
        Assert.Equal("Interpretação por modelo, não é fato verificado", vision["insight"]!["label"]!.GetValue<string>());
        Assert.Equal("failed", failed["status"]!.GetValue<string>());
        Assert.Null(failed["insight"]);
        Assert.Equal(4, after["attachments"]!.AsArray().Count);
        Assert.Equal("form", got["insight"]!["vision"]!["screenKind"]!.GetValue<string>());
        Assert.Null(before["attachments"]![0]!["insight"]);

        GoldenFixtures.Check("integration-attachment-list", Golden(after));
        GoldenFixtures.Check("integration-attachment-interpret-text", Golden(text));
        GoldenFixtures.Check("integration-attachment-interpret-vision", Golden(vision));
        GoldenFixtures.Check("integration-attachment-interpret-failed", Golden(failed));
        GoldenFixtures.Check("integration-attachment-get", Golden(got));
    }

    [Fact]
    public async Task Nenhuma_resposta_leva_a_imagem_o_caminho_local_ou_a_chave_do_modelo()
    {
        await SeedAll();
        var image = InsightFixture.Png();

        var responses = new[]
        {
            await Call(ProtocolMethods.IntegrationAttachmentInterpret, Params("a2", true, "openai")),
            await Call(ProtocolMethods.IntegrationAttachmentGet, Params("a2")),
            await Call(ProtocolMethods.IntegrationAttachmentList, new JsonObject { ["projectId"] = _f.ProjectId, ["key"] = InsightFixture.Key })
        };

        foreach (var response in responses)
        {
            var text = response.ToJsonString();
            Assert.DoesNotContain(Convert.ToBase64String(image), text);
            Assert.DoesNotContain("mariliz-data", text);
            Assert.DoesNotContain("localPath", text);
        }
    }

    [Fact]
    public async Task Imagem_sem_confirmacao_volta_como_erro_estruturado_pelo_tratador()
    {
        await SeedAll();

        var ex = await Assert.ThrowsAsync<EngineException>(() => Call(ProtocolMethods.IntegrationAttachmentInterpret, Params("a2")));

        Assert.Equal(InsightCodes.ConfirmationRequired, ex.Code);
        Assert.Empty(_f.Vision.Calls);
    }

    [Theory]
    [InlineData("projectId")]
    [InlineData("key")]
    [InlineData("attachmentId")]
    public async Task Parametro_ausente_ou_do_tipo_errado_e_recusado_sem_efeito(string missing)
    {
        await SeedAll();
        var parameters = Params("a1");
        parameters.Remove(missing);
        var wrong = Params("a1");
        wrong[missing] = 42;

        await Assert.ThrowsAsync<ParamException>(() => Call(ProtocolMethods.IntegrationAttachmentInterpret, parameters));
        await Assert.ThrowsAsync<ParamException>(() => Call(ProtocolMethods.IntegrationAttachmentInterpret, wrong));
        Assert.Empty(_f.Store.Read(_f.ProjectId, InsightFixture.Key));
    }
}
