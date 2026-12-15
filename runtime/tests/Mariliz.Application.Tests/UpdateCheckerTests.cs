using System.Net;
using System.Net.Http;
using System.Text;
using Mariliz.Application.Ports;
using Mariliz.Application.Settings;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Settings;

namespace Mariliz.Application.Tests;

public sealed class UpdateCheckerTests
{
    [Fact]
    public async Task Detecta_versao_mais_nova()
    {
        var feed = new FixedFeed("""{"tag_name":"v0.2.0","name":"0.2.0","html_url":"https://example.test/r","body":"Notas"}""");
        var checker = new UpdateChecker(feed, new FakeClock { UtcNow = DateTimeOffset.Parse("2026-12-03T16:00:00Z") });
        var result = await checker.CheckAsync("0.1.0", CancellationToken.None);
        Assert.True(result.NewerAvailable);
        Assert.Equal("0.2.0", result.LatestVersion);
        Assert.Equal("https://example.test/r", result.ReleaseUrl);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task Sem_release_explica_o_canal()
    {
        var checker = new UpdateChecker(new FixedFeed(null));
        var result = await checker.CheckAsync("0.1.0", CancellationToken.None);
        Assert.False(result.NewerAvailable);
        Assert.Contains("release", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Falha_do_canal_vira_erro_legivel_e_nao_excecao()
    {
        var checker = new UpdateChecker(new FixedFeed(null, new HttpRequestException("sem rede")));
        var result = await checker.CheckAsync("0.1.0", CancellationToken.None);
        Assert.False(result.NewerAvailable);
        Assert.Contains("HttpRequestException", result.Error!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Canal_http_devolve_o_corpo_e_trata_404_como_sem_release()
    {
        var found = new HttpReleaseFeed(new FixedHandler("""{"tag_name":"v1"}"""), "https://example.test/releases/latest");
        Assert.Equal("""{"tag_name":"v1"}""", await found.LatestAsync(CancellationToken.None));

        var missing = new HttpReleaseFeed(new FixedHandler("{}", HttpStatusCode.NotFound), "https://example.test/releases/latest");
        Assert.Null(await missing.LatestAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Canal_http_com_erro_de_servidor_lanca()
    {
        var feed = new HttpReleaseFeed(new FixedHandler("{}", HttpStatusCode.InternalServerError), "https://example.test/releases/latest");
        await Assert.ThrowsAsync<HttpRequestException>(() => feed.LatestAsync(CancellationToken.None));
    }

    private sealed class FixedFeed(string? body, Exception? failure = null) : IReleaseFeed
    {
        public Task<string?> LatestAsync(CancellationToken ct) => failure is null ? Task.FromResult(body) : Task.FromException<string?>(failure);
    }

    private sealed class FixedHandler(string body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
    }
}
