using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Tests.Support;

// Um runtime de IA que sempre pausa para aprovação e propõe o que o teste mandar; não sobe Python.
internal sealed class ProposingRuntime(Func<string, JsonObject[]> proposals) : IAiRuntime
{
    public const string Chunk = "docs/nota.md#1";
    public const string Interrupt = "int-0123456789ab";

    public JsonObject? Started;
    public JsonObject? Resumed;
    public bool FailOnResume;

    public Task EnsureReadyAsync(CancellationToken ct) => Task.CompletedTask;
    public string Probe() => "ready";
    public Task<IReadOnlyDictionary<string, string>> IndexedHashesAsync(string projectId, string indexRoot, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
    public List<string> Cancelled { get; } = [];

    public Task CancelAsync(string runId, string? projectId = null, string? executionRoot = null)
    {
        Cancelled.Add(runId);
        return Task.CompletedTask;
    }

    public Task ShutdownAsync() => Task.CompletedTask;

    public Task<WorkflowAck> StartAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct)
    {
        Started = (JsonObject)request.DeepClone();
        var executionId = request["executionId"]!.GetValue<string>();
        return Task.FromResult(Ack(request, AckStatus.Interrupted, Interrupt, proposals(executionId)));
    }

    // Roda quando o motor já decidiu e ainda não executou: é onde um teste revoga a regra no meio do caminho.
    public Action? BeforeResume { get; set; }

    public Task<WorkflowAck> ResumeAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct)
    {
        Resumed = (JsonObject)request.DeepClone();
        BeforeResume?.Invoke();
        return Task.FromResult(Ack(request, FailOnResume ? AckStatus.Failed : AckStatus.Completed, null, []));
    }

    private static WorkflowAck Ack(JsonObject request, AckStatus status, string? interrupt, JsonObject[] actions)
    {
        var output = new JsonObject
        {
            ["summary"] = "",
            ["stacks"] = new JsonArray(),
            ["evidence"] = new JsonArray(new JsonObject { ["chunkId"] = Chunk, ["filePath"] = "docs/nota.md", ["hash"] = new string('b', 64), ["score"] = 1.0, ["excerpt"] = "x" }),
            ["impact"] = new JsonObject { ["schema"] = "engineering.impact.v1", ["areas"] = new JsonArray("servico", "interface"), ["risks"] = new JsonArray(), ["evidence"] = new JsonArray(Chunk) }
        };
        return new WorkflowAck(WorkflowService.WorkflowId, request["runId"]!.GetValue<string>(), request["projectId"]!.GetValue<string>(),
            request["executionId"]!.GetValue<string>(), status, output, [], status == AckStatus.Failed ? [new WorkflowLimitation("PLAN_INVALID", "x")] : [], interrupt, actions);
    }
}
