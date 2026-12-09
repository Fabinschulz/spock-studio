using System.Net;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

public class LoopbackOAuthCallbackTests
{
    private const string State = "state-esperado-0001";

    private static readonly HttpClient Browser = new();

    private static async Task<HttpResponseMessage> Visit(IOAuthCallbackListener listener, string pathAndQuery) =>
        await Browser.GetAsync(new Uri(listener.RedirectUri, pathAndQuery));

    [Fact]
    public async Task Abre_so_em_127_0_0_1_numa_porta_livre_no_caminho_de_retorno()
    {
        using var listener = new LoopbackOAuthCallbackHost().Open();

        Assert.Equal("127.0.0.1", listener.RedirectUri.Host);
        Assert.Equal("/callback", listener.RedirectUri.AbsolutePath);
        Assert.InRange(listener.RedirectUri.Port, 1024, 65535);
        Assert.Equal("http", listener.RedirectUri.Scheme);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Entrega_o_codigo_e_o_state_do_retorno_do_navegador_e_responde_a_pagina_de_fim()
    {
        using var listener = new LoopbackOAuthCallbackHost().Open();
        var wait = listener.WaitAsync(State, TimeSpan.FromSeconds(10), default);

        var page = await Visit(listener, $"?code=abc%20123&state={State}");
        var query = await wait;

        Assert.Equal("abc 123", query["code"]);
        Assert.Equal(State, query["state"]);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("no-store", string.Join(",", page.Headers.CacheControl?.ToString()));
        Assert.Equal("no-referrer", page.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task Pedido_com_outro_state_ou_outro_caminho_nao_encerra_a_espera()
    {
        using var listener = new LoopbackOAuthCallbackHost().Open();
        var wait = listener.WaitAsync(State, TimeSpan.FromSeconds(10), default);

        var forged = await Visit(listener, "?code=falso&state=outro");
        var elsewhere = await Browser.GetAsync(new Uri(listener.RedirectUri, "/outra?code=x&state=" + State));
        var post = await Browser.PostAsync(listener.RedirectUri, new StringContent(""));

        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, elsewhere.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
        Assert.False(wait.IsCompleted);

        await Visit(listener, $"?code=certo&state={State}");
        Assert.Equal("certo", (await wait)["code"]);
    }

    [Fact]
    public async Task Recusa_no_navegador_chega_como_error_e_a_pagina_nao_diz_que_deu_certo()
    {
        using var listener = new LoopbackOAuthCallbackHost().Open();
        var wait = listener.WaitAsync(State, TimeSpan.FromSeconds(10), default);

        var page = await Visit(listener, $"?error=access_denied&state={State}");

        Assert.Equal("access_denied", (await wait)["error"]);
        Assert.DoesNotContain("Pronto", await page.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sem_retorno_a_espera_vira_timeout_e_libera_a_porta()
    {
        var listener = new LoopbackOAuthCallbackHost().Open();
        var port = listener.RedirectUri.Port;

        var error = await Assert.ThrowsAsync<EngineException>(() => listener.WaitAsync(State, TimeSpan.FromMilliseconds(150), default));
        listener.Dispose();

        Assert.Equal("INTEGRATION_OAUTH_TIMEOUT", error.Code);
        using var again = new HttpListener();
        again.Prefixes.Add($"http://127.0.0.1:{port}/");
        again.Start();
    }

    [Fact]
    public async Task Cancelar_interrompe_a_espera_com_cancelamento_e_nao_com_timeout()
    {
        using var listener = new LoopbackOAuthCallbackHost().Open();
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listener.WaitAsync(State, TimeSpan.FromSeconds(30), cancel.Token));
    }
}

public class HttpsOAuthTransportTests
{
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return reply(request);
        }
    }

    [Fact]
    public async Task Envia_o_POST_com_corpo_JSON_e_devolve_status_e_corpo()
    {
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("{\"ok\":true}") });
        using var transport = new HttpsOAuthTransport(handler);

        var response = await transport.SendAsync(new OAuthRequest("POST", new Uri("https://auth.atlassian.com/oauth/token"), "{\"a\":1}"), default);

        Assert.Equal(201, response.Status);
        Assert.Equal("{\"ok\":true}", response.Body);
        Assert.Equal(HttpMethod.Post, handler.Last!.Method);
        Assert.Equal("{\"a\":1}", handler.LastBody);
        Assert.Equal("application/json", handler.Last.Content!.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Envia_so_os_cabecalhos_do_servidor_MCP_e_aceita_resposta_em_fluxo_de_eventos()
    {
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("data: {}\n\n") });
        using var transport = new HttpsOAuthTransport(handler);
        var headers = new Dictionary<string, string>
        {
            ["Authorization"] = "Bearer abc", ["MCP-Protocol-Version"] = "2025-06-18", ["Mcp-Session-Id"] = "s-1"
        };

        await transport.SendAsync(new OAuthRequest("POST", new Uri("https://mcp.atlassian.com/v2/mcp"), "{}", headers), default);

        Assert.Equal("Bearer abc", handler.Last!.Headers.GetValues("Authorization").Single());
        Assert.Equal("s-1", handler.Last.Headers.GetValues("Mcp-Session-Id").Single());
        Assert.Contains("text/event-stream", string.Join(",", handler.Last.Headers.GetValues("Accept")));
    }

    [Theory]
    [InlineData("Cookie")]
    [InlineData("Host")]
    [InlineData("X-Forwarded-For")]
    public async Task Cabecalho_fora_da_lista_e_recusado_sem_enviar_nada(string name)
    {
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var transport = new HttpsOAuthTransport(handler);

        await Assert.ThrowsAsync<ConnectorTransportException>(() => transport.SendAsync(
            new OAuthRequest("POST", new Uri("https://mcp.atlassian.com/v2/mcp"), "{}", new Dictionary<string, string> { [name] = "x" }), default));

        Assert.Null(handler.Last);
    }

    [Theory]
    [InlineData("http://auth.atlassian.com/oauth/token", "POST")]
    [InlineData("https://auth.atlassian.com/oauth/token", "DELETE")]
    [InlineData("https://auth.atlassian.com/oauth/token", "PUT")]
    public async Task So_aceita_HTTPS_e_so_GET_ou_POST(string url, string method)
    {
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var transport = new HttpsOAuthTransport(handler);

        await Assert.ThrowsAsync<ConnectorTransportException>(() => transport.SendAsync(new OAuthRequest(method, new Uri(url), "{}"), default));

        Assert.Null(handler.Last);
    }

    [Fact]
    public async Task Falha_de_rede_vira_erro_de_transporte_sem_o_texto_original()
    {
        var handler = new Handler(_ => throw new HttpRequestException("falha ao falar com https://auth.atlassian.com/segredo?code=ABC"));
        using var transport = new HttpsOAuthTransport(handler);

        var error = await Assert.ThrowsAsync<ConnectorTransportException>(() =>
            transport.SendAsync(new OAuthRequest("GET", new Uri("https://auth.atlassian.com/x")), default));

        Assert.DoesNotContain("segredo", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("ABC", error.Message, StringComparison.Ordinal);
    }
}
