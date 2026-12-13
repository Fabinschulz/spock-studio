using System.Net;
using System.Text;
using Mariliz.Application.Integrations;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// O transporte de escrita das operações de pull request: só POST, PATCH e PUT, só HTTPS, corpo limitado, e a falha de rede não carrega o endereço.
// Usa um manipulador de mensagens falso: nenhuma chamada sai da máquina.
public sealed class HttpsProviderWriteTransportTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Url, string Body, string? Authorization)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add((request.Method, request.RequestUri!.ToString(), request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken), request.Headers.Authorization?.ToString()));
            return respond(request);
        }
    }

    private static ProviderWriteRequest Request(string method = "POST", string url = "https://api.github.com/repos/acme/app/pulls", string body = "{}") =>
        new(method, new Uri(url), new Dictionary<string, string> { ["Authorization"] = "Bearer token-de-teste", ["Accept"] = "application/vnd.github+json" }, body);

    [Fact]
    public async Task Envia_o_metodo_o_corpo_e_a_credencial_e_devolve_o_status_os_cabecalhos_e_o_corpo()
    {
        var handler = new StubHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("{\"number\":3}", Encoding.UTF8, "application/json") };
            response.Headers.Add("X-RateLimit-Remaining", "41");
            return response;
        });
        using var transport = new HttpsProviderWriteTransport(handler);

        var result = await transport.SendAsync(Request("PUT", body: "{\"merge_method\":\"squash\"}"), CancellationToken.None);

        var call = Assert.Single(handler.Calls);
        Assert.Equal((HttpMethod.Put, "{\"merge_method\":\"squash\"}", "Bearer token-de-teste"), (call.Method, call.Body, call.Authorization));
        Assert.Equal(201, result.Status);
        Assert.Equal("41", result.Headers["x-ratelimit-remaining"]);
        Assert.Contains("\"number\":3", result.Body);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Resposta_de_erro_volta_como_esta_e_nao_e_repetida(HttpStatusCode status)
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(status) { Content = new StringContent("{\"message\":\"no\"}") });
        using var transport = new HttpsProviderWriteTransport(handler);

        var result = await transport.SendAsync(Request(), CancellationToken.None);

        Assert.Equal((int)status, result.Status);
        Assert.Single(handler.Calls);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("DELETE")]
    [InlineData("HEAD")]
    [InlineData("post")]
    public async Task Metodo_fora_de_post_patch_e_put_e_recusado_sem_chamar_a_rede(string method)
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var transport = new HttpsProviderWriteTransport(handler);

        await Assert.ThrowsAsync<ConnectorTransportException>(() => transport.SendAsync(Request(method), CancellationToken.None));

        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task Http_sem_tls_e_corpo_grande_demais_sao_recusados_sem_chamar_a_rede()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var transport = new HttpsProviderWriteTransport(handler);

        await Assert.ThrowsAsync<ConnectorTransportException>(() => transport.SendAsync(Request(url: "http://api.github.com/repos/acme/app/pulls"), CancellationToken.None));
        await Assert.ThrowsAsync<ConnectorTransportException>(() => transport.SendAsync(Request(body: new string('x', HttpsProviderWriteTransport.MaxRequestBytes + 1)), CancellationToken.None));

        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task Falha_de_rede_vira_excecao_de_transporte_sem_o_endereco_na_mensagem()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("falha ao conectar em https://api.github.com/repos/acme/app/pulls com Bearer token-de-teste"));
        using var transport = new HttpsProviderWriteTransport(handler);

        var error = await Assert.ThrowsAsync<ConnectorTransportException>(() => transport.SendAsync(Request(), CancellationToken.None));

        Assert.Equal(nameof(HttpRequestException), error.Message);
        Assert.DoesNotContain("api.github.com", error.Message);
        Assert.DoesNotContain("token-de-teste", error.Message);
    }

    [Fact]
    public async Task O_cancelamento_da_pessoa_nao_vira_falha_de_transporte()
    {
        var handler = new StubHandler(_ => throw new OperationCanceledException());
        using var transport = new HttpsProviderWriteTransport(handler);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.SendAsync(Request(), cancelled.Token));
    }
}
