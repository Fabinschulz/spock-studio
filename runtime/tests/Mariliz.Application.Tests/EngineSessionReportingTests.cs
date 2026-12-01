using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Reporting;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Tests;

public class EngineSessionReportingTests
{
    private const string AuthorizeRequest =
        "{\"v\":1,\"kind\":\"request\",\"id\":\"a\",\"method\":\"workspace.authorize\",\"params\":{\"path\":\"C:\\\\loja\"}}";

    private sealed class RecordingReporter : IErrorReporter
    {
        public List<Exception> Reported { get; } = [];
        public void Report(Exception exception) => Reported.Add(exception);
        public void Flush(TimeSpan timeout)
        {
        }
    }

    private sealed class FailingFileSystem(Exception failure) : IWorkspaceFileSystem
    {
        public string HomeDirectory => "C:\\Users\\ana";
        public string? ResolveDirectory(string path) => throw failure;
        public bool CanEnumerate(string directory) => throw failure;
        public IReadOnlyList<string> RootFiles(string directory) => throw failure;
        public string? ReadRootFile(string directory, string fileName) => throw failure;
    }

    private static (RecordingReporter Reporter, string Code) Authorize(Exception failure)
    {
        var reporter = new RecordingReporter();
        var session = new EngineSession("0.1.0", workspace: new WorkspaceAuthorizer(new FailingFileSystem(failure)), errors: reporter);

        var (response, _) = session.Handle(AuthorizeRequest);

        return (reporter, response["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void Falha_interna_e_relatada_e_a_resposta_nao_muda()
    {
        var failure = new InvalidOperationException("estado impossível");

        var (reporter, code) = Authorize(failure);

        Assert.Equal(ProtocolErrorCodes.InternalError, code);
        Assert.Same(failure, Assert.Single(reporter.Reported));
    }

    [Fact]
    public void Erro_esperado_de_negocio_nao_e_relatado()
    {
        var (reporter, code) = Authorize(new EngineException("MODEL_AUTH_FAILED", "A chave foi recusada."));

        Assert.Equal("MODEL_AUTH_FAILED", code);
        Assert.Empty(reporter.Reported);
    }

    [Fact]
    public void Cancelamento_nao_e_relatado()
    {
        var (reporter, code) = Authorize(new OperationCanceledException());

        Assert.Equal(ProtocolErrorCodes.Cancelled, code);
        Assert.Empty(reporter.Reported);
    }

    [Fact]
    public void Sem_porta_de_envio_a_sessao_funciona_igual()
    {
        var session = new EngineSession("0.1.0", workspace: new WorkspaceAuthorizer(new FailingFileSystem(new InvalidOperationException())));

        var (response, _) = session.Handle(AuthorizeRequest);

        Assert.Equal(ProtocolErrorCodes.InternalError, response["error"]!["code"]!.GetValue<string>());
    }
}
