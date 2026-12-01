using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Reporting;

// O que vale um relatório é o defeito do motor. Erro de negócio (EngineException traz o código: MODEL_AUTH_FAILED, CLOUD_*,
// INTEGRATION_*...), parâmetro inválido, cancelamento e falha de rede são respostas esperadas, e a pessoa as vê na tela.
public static class UnexpectedFailures
{
    public static bool IsUnexpected(Exception exception) =>
        exception is not (EngineException
            or ParamException
            or OperationCanceledException
            or TimeoutException
            or HttpRequestException
            or ConnectorTransportException
            or VulnerabilitySourceException
            or McpToolException
            or McpOptionsException);
}
