using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Boot;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Protocol;

internal sealed partial class BootRequestHandler(
    BootService service,
    WorkspaceAuthorizer? workspace = null,
    Func<TaskBriefReader?>? briefs = null,
    EventRelay? relay = null) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Boot;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.BootStart => await StartAsync(p, ct),
        ProtocolMethods.BootProject => Wrap(await service.StartProjectAsync(p.Str("projectId"), Autonomy(p), "ui", Source(p), ct, Progress(p))),
        ProtocolMethods.BootResume => await WithBriefAsync(await service.ResumeAsync(p.OptionalStr("projectId"), p.Str("bootId"), ct, Progress(p)), ct),
        ProtocolMethods.BootDetail => await WithBriefAsync(service.Detail(p.OptionalStr("projectId"), p.Str("bootId")), ct),
        ProtocolMethods.BootList => new JsonObject { ["boots"] = new JsonArray([.. service.List(p.OptionalStr("projectId"), p.OptionalInt("limit") ?? 20).Select(Summary)]) },
        ProtocolMethods.BootCapabilities => Capabilities(p),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    // O padrão é o teto da fundação (nível 1, preparação); a tela nunca precisa pedir mais, e pedir mais é recusado pelo serviço.
    private static AutonomyLevel Autonomy(RequestParams p) => p.OptionalInt("autonomy") switch
    {
        null => PermissionEvaluator.Ceiling,
        >= 0 and <= 4 and var level => (AutonomyLevel)level,
        _ => throw new ParamException("'autonomy' precisa ficar entre 0 e 4.")
    };

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex ProgressIdPattern();

    /// <summary>
    /// Quando a tela manda um <c>progressId</c>, o andamento do pedido sai como eventos desse canal enquanto o pedido roda
    /// (o pedido só responde no fim). Sem ele, ou numa sessão sem canal de eventos, nada é publicado.
    /// </summary>
    private BootProgressSink? Progress(RequestParams p)
    {
        var id = p.OptionalStr("progressId");
        if (id is null) return null;
        if (!ProgressIdPattern().IsMatch(id))
            throw new ParamException("'progressId' precisa ter até 64 caracteres entre letras, números, '-' e '_'.");
        if (relay is null) return null;
        var seq = 0;
        return (type, data) => relay.Emit(id, Interlocked.Increment(ref seq), type, data, DateTimeOffset.UtcNow);
    }

    private static string? Source(RequestParams p) =>
        p.OptionalStr("source") is { Length: <= 40 } source ? source : null;

    private static IReadOnlyList<BootAttachmentDraft>? AttachmentDrafts(RequestParams p)
    {
        if (p.Values?["attachments"] is null) return null;
        if (p.Values["attachments"] is not JsonArray array)
            throw new ParamException("'attachments' precisa ser uma lista de objetos.");

        var drafts = new List<BootAttachmentDraft>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonObject body)
                throw new ParamException("'attachments' precisa ser uma lista de objetos.");
            drafts.Add(new BootAttachmentDraft(
                Text(body, "name") ?? throw new ParamException("'attachments[].name' é obrigatório."),
                Text(body, "mediaType"),
                Long(body, "byteLength")));
        }
        return drafts;
    }

    private static string? Text(JsonObject body, string name) =>
        body[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static long? Long(JsonObject body, string name)
    {
        if (body[name] is not JsonValue value) return null;
        if (value.TryGetValue<long>(out var number)) return number;
        if (value.TryGetValue<int>(out var asInt)) return asInt;
        throw new ParamException($"'{name}' precisa ser um número inteiro.");
    }

    private async Task<JsonObject> StartAsync(RequestParams p, CancellationToken ct)
    {
        var capabilityId = p.OptionalStr("capabilityId");
        var record = await service.StartAsync(
            new BootStartRequest(
                p.OptionalStr("projectId"),
                p.OptionalStr("text"),
                p.OptionalStr("hint"),
                capabilityId,
                Autonomy(p),
                "ui",
                Source(p),
                AttachmentDrafts(p),
                Progress(p)),
            ct);
        // No start, capabilityId explícito (escolha na tela) dispensa o brief: mesmo critério do spock_boot.
        return await WithBriefAsync(record, ct, capabilityId);
    }

    // Recompõe o brief a partir do pedido guardado (detail/resume/start): não persiste o JSON do brief.
    // Escolha explícita na origem (source=explicit) continua sem brief; free-text de mudança/investigação traz.
    private async Task<JsonObject> WithBriefAsync(BootRecord record, CancellationToken ct, string? capabilityId = null)
    {
        var response = Wrap(record);
        var gate = capabilityId ?? (record.Intent?.Source == "explicit" ? record.Intent.CapabilityId : null);
        if (workspace is not null && record.ProjectId is { } projectId)
        {
            var brief = await TaskBriefAttachment.TryComposeAsync(briefs?.Invoke(), workspace, projectId, record, gate, ct);
            if (brief is not null) response["brief"] = TaskBriefJson.Node(brief);
        }
        return response;
    }

    private static JsonObject Wrap(BootRecord record) => new() { ["boot"] = IntegrationJson.Node(record) };

    private static JsonNode? Summary(BootRecord record) => IntegrationJson.Node(new
    {
        record.Id,
        record.Mode,
        record.State,
        record.ProjectId,
        record.CreatedAt,
        record.FinishedAt,
        record.RecoversBootId,
        record.RecoveredByBootId,
        Outcome = record.Result?.Outcome,
        Headline = record.Result?.Headline,
        // Um Boot interrompido não tem manchete: o objetivo (ou o pedido) é o que o distingue na lista.
        Objective = Brief(record.Plan?.Objective ?? record.Request),
        // Sem plano não há o que retomar: o motor recusa, então a tela nem oferece.
        Resumable = BootService.CanResume(record),
        Capabilities = record.Plan?.Capabilities ?? []
    });

    private static string? Brief(string? text) => text is null ? null : text.Length <= 120 ? text : text[..119] + "…";

    private JsonObject Capabilities(RequestParams p)
    {
        var autonomy = Autonomy(p);
        var views = service.Capabilities(p.OptionalStr("projectId"), autonomy).Select(entry => new
        {
            entry.Status.Capability.Id,
            entry.Status.Capability.Name,
            entry.Status.Capability.Description,
            entry.Status.Capability.Domain,
            entry.Status.Capability.Goals,
            entry.Status.Capability.Operation,
            entry.Status.Capability.Mode,
            entry.Status.Capability.Route,
            entry.Status.Capability.Agents,
            entry.Status.Capability.Skills,
            entry.Status.Capability.Workflows,
            entry.Status.Capability.Composes,
            entry.Status.Capability.ExpectedResult,
            entry.Status.Capability.Preconditions,
            Parameters = CapabilityParameters.For(entry.Status.Capability.Id)
                .Select(spec => new { spec.Name, spec.Label, spec.Min, spec.Max }).ToList(),
            Needs = Enum.GetValues<CapabilityNeeds>().Where(flag => flag != CapabilityNeeds.None && entry.Status.Capability.Needs.HasFlag(flag)).Select(flag => flag.ToString()).ToList(),
            entry.Status.Availability,
            entry.Status.Reason,
            Verdict = entry.Decision.Verdict,
            entry.Decision.NeedsApproval,
            RequiredLevel = (int)entry.Decision.RequiredLevel
        }).ToList();
        return new JsonObject { ["autonomy"] = (int)(autonomy > PermissionEvaluator.Ceiling ? PermissionEvaluator.Ceiling : autonomy), ["capabilities"] = IntegrationJson.Node(views) };
    }
}
