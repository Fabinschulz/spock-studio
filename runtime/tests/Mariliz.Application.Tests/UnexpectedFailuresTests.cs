using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Reporting;

namespace Mariliz.Application.Tests;

public class UnexpectedFailuresTests
{
    public static TheoryData<Exception> Expected() =>
    [
        new EngineException(ProtocolErrorCodes.InvalidParams, "inválido"),
        new EngineException("MODEL_AUTH_FAILED", "A chave foi recusada."),
        new EngineException("CLOUD_ACCESS_DENIED", "Sem acesso."),
        new EngineException("INTEGRATION_NOT_FOUND", "Conexão inexistente."),
        new ParamException("parâmetro ausente"),
        new OperationCanceledException(),
        new TaskCanceledException(),
        new TimeoutException(),
        new HttpRequestException("sem rede"),
        new ConnectorTransportException("falha de transporte"),
        new VulnerabilitySourceException("OSV_UNAVAILABLE"),
        new McpToolException("argumento inválido"),
        new McpOptionsException("opção inválida")
    ];

    public static TheoryData<Exception> Unexpected() =>
    [
        new NullReferenceException(),
        new InvalidOperationException("estado impossível"),
        new IndexOutOfRangeException(),
        new KeyNotFoundException(),
        new ArgumentException("argumento interno"),
        new Exception("genérica")
    ];

    [Theory]
    [MemberData(nameof(Expected))]
    public void Erro_esperado_nao_e_relatado(Exception exception) => Assert.False(UnexpectedFailures.IsUnexpected(exception));

    [Theory]
    [MemberData(nameof(Unexpected))]
    public void Defeito_do_motor_e_relatado(Exception exception) => Assert.True(UnexpectedFailures.IsUnexpected(exception));
}
