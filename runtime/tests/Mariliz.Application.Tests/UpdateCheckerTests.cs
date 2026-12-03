using System.Net;
using System.Net.Http;
using System.Text;
using Mariliz.Application.Settings;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

public sealed class UpdateCheckerTests
{
    [Fact]
    public async Task Detecta_versao_mais_nova()
    {
        var handler = new FixedHandler("""{"tag_name":"v0.2.0","name":"0.2.0","html_url":"https://example.test/r","body":"Notas"}""");
        var checker = new UpdateChecker(handler, "https://example.test/releases/latest", new FakeClock { UtcNow = DateTimeOffset.Parse("2026-12-03T16:00:00Z") });
        var result = await checker.CheckAsync("0.1.0", CancellationToken.None);
        Assert.True(result.NewerAvailable);
        Assert.Equal("0.2.0", result.LatestVersion);
        Assert.Equal("https://example.test/r", result.ReleaseUrl);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task Sem_release_explica_o_canal()
    {
        var checker = new UpdateChecker(new FixedHandler("{}", HttpStatusCode.NotFound));
        var result = await checker.CheckAsync("0.1.0", CancellationToken.None);
        Assert.False(result.NewerAvailable);
        Assert.Contains("release", result.Error!, StringComparison.OrdinalIgnoreCase);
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
