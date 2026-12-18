using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Intelligence;
using Mariliz.Application.TaskEnvironments;

namespace Mariliz.Application.Protocol;

internal sealed class TaskEnvironmentRequestHandler(TaskEnvironmentService service, AgentActivityService? agent = null) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.TaskEnvironment;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.TaskEnvironmentStatus => Wrap(await service.StatusAsync(p.Str("projectId"), p.Str("branch"), ct)),
        ProtocolMethods.TaskEnvironmentIntelligence => new JsonObject
        {
            ["intelligence"] = IntegrationJson.Node(await service.ExecutionIntelligenceAsync(p.Str("projectId"), p.Str("branch"), ct) ?? ExecutionIntelligence.Empty)
        },
        ProtocolMethods.TaskEnvironmentAgent => new JsonObject
        {
            ["agent"] = IntegrationJson.Node(await (agent ?? throw new InvalidOperationException("O acompanhamento do agente não foi montado.")).ReadAsync(p.Str("projectId"), p.Str("branch"), ct))
        },
        ProtocolMethods.TaskEnvironmentHarness => new JsonObject { ["harness"] = IntegrationJson.Node(await service.HarnessWithVersioningAsync(p.Str("projectId"), ct)) },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static JsonObject Wrap(TaskEnvironment environment) => new() { ["environment"] = IntegrationJson.Node(environment) };
}
