using System.Text.Json.Nodes;
using Mariliz.Application.AiTools;

namespace Mariliz.Application.Protocol;

internal sealed class AgentRequestHandler(IAgentRuntime runtime) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Agent;

    Task<JsonObject> IRequestHandler.HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(Handle(method, p));

    public JsonObject Handle(string method, RequestParams p) => method switch
    {
        ProtocolMethods.AgentRuntimeDescribe => Describe(runtime.Honesty),
        ProtocolMethods.AgentRun => new JsonObject
        {
            ["runId"] = runtime.Start(p.Str("projectId"), p.Str("tool"), p.Str("prompt")).RunId
        },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static JsonObject Describe(AgentRuntimeHonesty honesty) => new()
    {
        ["readOnlyCli"] = honesty.ReadOnlyCli,
        ["write"] = honesty.Write,
        ["appServer"] = honesty.AppServer,
        ["surface"] = honesty.Surface
    };
}
