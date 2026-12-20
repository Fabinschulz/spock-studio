using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Readiness;

namespace Mariliz.Application.Protocol;

internal sealed class TaskReadinessRequestHandler(TaskReadinessService readiness) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.TaskReadiness;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct)
    {
        if (method == ProtocolMethods.TaskReadinessTicketPreview) return IntegrationJson.Node(readiness.TicketPreview(p.Str("projectId"), p.Str("taskKey")))!.AsObject();
        ReadinessView view = method switch
        {
            ProtocolMethods.TaskReadinessGet => readiness.Get(p.Str("projectId"), p.Str("taskKey")),
            ProtocolMethods.TaskReadinessTicketRegister => await readiness.RegisterInTicketAsync(p.Str("projectId"), p.Str("taskKey"), p.OptionalInt("round") ?? 0, p.Str("previewHash"), p.Flag("confirmed"), ct),
            ProtocolMethods.TaskReadinessEvaluate => await readiness.EvaluateAsync(p.Str("projectId"), p.Str("taskKey"), p.Flag("withModel"), p.Actor(), ct),
            ProtocolMethods.TaskReadinessAnswer => await readiness.AnswerAsync(p.Str("projectId"), p.Str("taskKey"), p.Str("questionId"),
                new ReadinessAnswerInput(p.OptionalStr("text") ?? "", p.OptionalStr("source") ?? ReadinessAnswerSources.Other, p.OptionalStr("who"), p.OptionalStr("reference")), p.Actor(), ct),
            ProtocolMethods.TaskReadinessDismiss => await readiness.DismissAsync(p.Str("projectId"), p.Str("taskKey"), p.Str("questionId"), p.OptionalStr("reason") ?? "", p.OptionalStr("who"), p.Actor(), ct),
            _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
        };
        return IntegrationJson.Node(view)!.AsObject();
    }
}
