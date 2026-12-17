using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Tests.Support;

// O Jira que recebe a publicação: guarda cada pedido que o motor tentou enviar e responde como o Jira responde. O Jira de verdade nunca é chamado.
internal sealed class FakeWriteTransport : IConnectorWriteTransport
{
    private int _issues = 100;

    public List<ConnectorWriteRequest> Requests { get; } = [];

    /// <summary>Lançada pelo transporte, como uma rede que cortou: o pedido pode ter chegado.</summary>
    public Exception? Failure { get; set; }

    public Func<ConnectorWriteRequest, ConnectorResponse> Handler { get; set; }

    public FakeWriteTransport() => Handler = Default;

    public Task<ConnectorResponse> SendAsync(ConnectorWriteRequest request, CancellationToken ct)
    {
        Requests.Add(request);
        if (Failure is not null) throw Failure;
        return Task.FromResult(Handler(request));
    }

    public IEnumerable<ConnectorWriteRequest> Comments => Requests.Where(request => request.Url.AbsolutePath.EndsWith("/comment", StringComparison.Ordinal));

    public IEnumerable<ConnectorWriteRequest> Created => Requests.Where(request => request.Url.AbsolutePath == "/rest/api/3/issue");

    public IEnumerable<ConnectorWriteRequest> Attachments => Requests.Where(request => request.Upload is not null);

    // Tudo o que saiu da máquina, num texto só: o que se procura nele nunca pode ter saído.
    public string Everything => string.Join('\n', Requests.Select(request => request.Url + "\n" + request.JsonBody + "\n" + request.Upload?.FileName));

    public static ConnectorResponse Status(int status, string body = "{}") => new(status, FakeConnectorTransport.Headers(), body);

    private ConnectorResponse Default(ConnectorWriteRequest request)
    {
        var path = request.Url.AbsolutePath;
        if (path.EndsWith("/comment", StringComparison.Ordinal)) return Status(201, new JsonObject { ["id"] = "10001" }.ToJsonString());
        if (path.EndsWith("/attachments", StringComparison.Ordinal)) return Status(200, "[]");
        if (path.EndsWith("/transitions", StringComparison.Ordinal)) return Status(204, "");
        if (path == "/rest/api/3/issue") return Status(201, new JsonObject { ["id"] = "20001", ["key"] = "APP-" + ++_issues }.ToJsonString());
        return Status(404);
    }
}
