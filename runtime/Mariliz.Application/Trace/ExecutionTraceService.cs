using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Audit;
using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Registry;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Trace;

public static class TraceSources
{
    public const string Audit = "audit";
    public const string Boot = "boot";
    public const string Context = "context";
    public const string Review = "review";
    public const string Knowledge = "knowledge";
}

/// <summary>
/// O Execution Trace é uma leitura: junta a auditoria (inclusive os arquivos que a rotação deixou), os registros do Boot, as entregas de contexto e as
/// revisões de um projeto por sessão de IDE (<c>connectionId</c>) e calcula o estado e as lacunas. Não grava nada e nunca copia texto de pedido,
/// código, achado, caminho nem segredo: só ids, contagens, tempos e vocabulário fechado, e tudo o que não casa com o formato esperado é descartado.
/// Com o registro de conhecimento, devolve também a métrica das sugestões de agentes (quantas a pessoa aprovou e quantas voltaram como
/// evidência em outra sessão), sem título nem texto. A retenção é a dos registros de origem. O <c>traceId</c> é opcional: quando a sessão tocou a tarefa do ciclo, o id da tarefa agrupa os registros dela; sem ele, a conexão
/// continua sendo a unidade do trace.
/// </summary>
public sealed partial class ExecutionTraceService(
    WorkspaceAuthorizer workspace, IClock clock, IAuditReader? audit, IBootStore? boots = null, IContextDeliveryStore? deliveries = null, IReviewReader? reviews = null,
    IKnowledgeStore? knowledge = null, IPipelineStore? pipeline = null)
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 50;

    // O hook de sessão roda antes de o servidor MCP ser chamado, e o de encerramento depois: a janela alarga a da sessão por esse tanto.
    public static readonly TimeSpan HookMargin = TimeSpan.FromMinutes(2);

    public const int MaxLessonEntries = 20;

    private const int MaxDeliveriesRead = 300;

    public ExecutionTraces Read(string projectId, string? connectionId, int? limit)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        if (connectionId is not null && !ConnectionIdPattern().IsMatch(connectionId))
            throw new EngineException("TRACE_CONNECTION_INVALID", "O id da conexão não tem o formato esperado (cx- e 12 caracteres hexadecimais).");
        var page = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
        var now = clock.UtcNow;
        var sources = new List<TraceSource>();

        IReadOnlyList<AuditRecord> records = [];
        if (audit is not null) records = Collect(TraceSources.Audit, "Arquivo de auditoria", () => audit.ReadAll(), sources) ?? [];
        var inProject = records.Where(record => ProjectOf(record) == projectId).OrderBy(record => record.Line).ToList();

        var deliveryList = deliveries is null ? null : Collect(TraceSources.Context, "Entregas de contexto", () => deliveries.List(projectId, MaxDeliveriesRead), sources);
        var reviewList = reviews is null ? null : Collect(TraceSources.Review, "Revisões", () => reviews.List(projectId), sources);
        var bootsAvailable = boots is not null && Probe(TraceSources.Boot, "Registros do Boot", () => boots.Count(projectId), sources);
        var knowledgeList = knowledge is null ? null : Collect(TraceSources.Knowledge, "Registro de conhecimento", () => knowledge.List(projectId), sources);

        var groups = inProject
            .Where(record => Text(record.Detail, ConnectionAuditLog.ConnectionIdKey) is { } id && ConnectionIdPattern().IsMatch(id))
            .GroupBy(record => Text(record.Detail, ConnectionAuditLog.ConnectionIdKey)!, StringComparer.Ordinal)
            .Select(group => (Id: group.Key, Records: group.OrderBy(record => record.Line).ToList()))
            .ToList();
        var spans = groups.ToDictionary(group => group.Id, group => (First: group.Records[0].At, Last: group.Records.Max(record => record.At)), StringComparer.Ordinal);

        var traces = groups
            .Where(group => connectionId is null || group.Id == connectionId)
            .Select(group => Build(projectId, group.Id, group.Records, inProject, spans, deliveryList, reviewList, bootsAvailable, now))
            .OrderByDescending(trace => trace.LastActivityAt)
            .ThenBy(trace => trace.ConnectionId, StringComparer.Ordinal)
            .Take(page)
            .ToList();
        return new ExecutionTraces(TraceSchema.Current, projectId, now, traces, sources, NotCovered(traces), Lessons(knowledgeList, deliveryList, inProject, spans));
    }

    // Cada limite só some da lista quando todas as sessões devolvidas o cobrem: com uma sessão sem traceId (ou sem a passagem ao agente registrada), ele continua valendo.
    private static IReadOnlyList<string> NotCovered(IReadOnlyList<ExecutionTrace> traces) =>
        traces.Count == 0
            ? TraceNotCovered.All
            : [.. TraceNotCovered.All.Where(item =>
                !(item == TraceNotCovered.TraceIdNotRecorded && traces.All(trace => trace.TraceId is not null))
                && !(item == TraceNotCovered.HandoffNotRecorded && traces.All(trace => trace.HandoffRecorded == true)))];

    // O candidato nasce na sessão que o propôs (o servidor MCP carimba a conexão em knowledge.proposed); uma entrega a IDE depois da aprovação e fora da
    // janela dessa sessão é o conhecimento voltando como evidência em outra tarefa. Sem a sessão (auditoria rodada), só vale estar depois da aprovação.
    private static TraceLessons? Lessons(
        IReadOnlyList<KnowledgeEntry>? entries, IReadOnlyList<ContextDeliveryRecord>? deliveryList, IReadOnlyList<AuditRecord> project,
        IReadOnlyDictionary<string, (DateTimeOffset First, DateTimeOffset Last)> spans)
    {
        if (entries is null) return null;
        var proposers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var record in project.Where(record => record.Action == AuditActions.KnowledgeProposed))
            if (Safe(Text(record.Detail, "entryId")) is { } entryId && Text(record.Detail, ConnectionAuditLog.ConnectionIdKey) is { } cx && ConnectionIdPattern().IsMatch(cx))
                proposers[entryId] = cx;

        var mine = entries.Where(entry => entry.Origin.Source == KnowledgeProposeTool.IdeSource).ToList();
        var approved = mine
            .Where(entry => entry.Classification == ContextClassifications.Approved && entry.DecidedAt is not null && Safe(entry.Id) is not null && Safe(entry.Kind) is not null)
            .OrderByDescending(entry => entry.DecidedAt).ThenBy(entry => entry.Id, StringComparer.Ordinal)
            .Select(entry => Lesson(entry, deliveryList, proposers, spans))
            .ToList();
        return new TraceLessons(
            KnowledgeProposeTool.MaxPendingFromIde, mine.Count, mine.Count(entry => entry.State == KnowledgeStates.Candidate), approved.Count,
            mine.Count(entry => entry.State == KnowledgeStates.Invalidated && entry.Classification != ContextClassifications.Approved),
            deliveryList is null ? null : approved.Count(entry => entry.Reappeared > 0), [.. approved.Take(MaxLessonEntries)]);
    }

    private static TraceLessonEntry Lesson(
        KnowledgeEntry entry, IReadOnlyList<ContextDeliveryRecord>? deliveryList, IReadOnlyDictionary<string, string> proposers,
        IReadOnlyDictionary<string, (DateTimeOffset First, DateTimeOffset Last)> spans)
    {
        var approvedAt = entry.DecidedAt!.Value;
        if (deliveryList is null) return new TraceLessonEntry(entry.Id, entry.Kind, entry.State, approvedAt, null, null);
        (DateTimeOffset From, DateTimeOffset To)? own = proposers.TryGetValue(entry.Id, out var cx) && spans.TryGetValue(cx, out var span)
            ? (span.First - HookMargin, span.Last + HookMargin)
            : null;
        var later = deliveryList
            .Where(delivery => delivery.DeliveredAt >= approvedAt
                && delivery.Destination.Channel is ContextChannels.McpTool or ContextChannels.McpResource or ContextChannels.SessionHook
                && (own is not { } window || delivery.DeliveredAt < window.From || delivery.DeliveredAt > window.To)
                && delivery.Sources.Any(source => source is { Section: "knowledge", Source: "knowledge" } && source.Ref == entry.Id))
            .Select(delivery => delivery.DeliveredAt)
            .ToList();
        return new TraceLessonEntry(entry.Id, entry.Kind, entry.State, approvedAt, later.Count, later.Count == 0 ? null : later.Max());
    }

    // Uma fonte que falha aparece como indisponível sem derrubar as outras.
    private static IReadOnlyList<T>? Collect<T>(string kind, string label, Func<IReadOnlyList<T>> read, List<TraceSource> sources)
    {
        try
        {
            var items = read();
            sources.Add(new TraceSource(kind, label, items.Count, true));
            return items;
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            sources.Add(new TraceSource(kind, label, 0, false));
            return null;
        }
    }

    private static bool Probe(string kind, string label, Func<int> count, List<TraceSource> sources)
    {
        try
        {
            sources.Add(new TraceSource(kind, label, count(), true));
            return true;
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            sources.Add(new TraceSource(kind, label, 0, false));
            return false;
        }
    }

    private ExecutionTrace Build(
        string projectId, string connectionId, IReadOnlyList<AuditRecord> own, IReadOnlyList<AuditRecord> project,
        IReadOnlyDictionary<string, (DateTimeOffset First, DateTimeOffset Last)> spans, IReadOnlyList<ContextDeliveryRecord>? deliveryList,
        IReadOnlyList<ReviewRecord>? reviewList, bool bootsAvailable, DateTimeOffset now)
    {
        var steps = new List<TraceStep>();
        TraceBrief? brief = null;
        string? client = null;
        var origin = "";
        var bootRecordGone = false;
        var reviewIds = new HashSet<string>(StringComparer.Ordinal);
        var proposed = new HashSet<string>(StringComparer.Ordinal);
        var reviewsById = (reviewList ?? []).ToDictionary(review => review.Id, StringComparer.Ordinal);

        foreach (var record in own)
        {
            var d = record.Detail;
            if (SafeClient(Text(d, "client")) is { } declared) client = declared;
            if (origin.Length == 0 && Safe(Text(d, "origin")) is { } stated) origin = stated;
            var id = $"audit:{record.Line}";

            switch (record.Action)
            {
                case AuditActions.IdeBoot:
                {
                    var bootId = Safe(Text(d, "bootId"));
                    long? ms = null;
                    if (bootsAvailable && bootId is not null && BootIds.IsValid(bootId))
                    {
                        var found = FindBoot(projectId, bootId);
                        if (found is null) bootRecordGone = true;
                        else if (found.FinishedAt is { } finished) ms = Math.Max(0, (long)(finished - found.CreatedAt).TotalMilliseconds);
                    }
                    brief = BriefOf(d["brief"] as JsonObject) ?? brief;
                    steps.Add(new TraceStep(id, record.At, TraceStepKinds.Boot, Safe(Text(d, "mode")) ?? "request", Safe(Text(d, "outcome")) ?? Safe(Text(d, "state")) ?? "", ms, bootId, TraceLinks.Exact));
                    break;
                }
                case AuditActions.IdeContextRead:
                {
                    var isResource = Text(d, "resource") is not null;
                    var name = isResource ? "resource" : Safe(Text(d, "tool")) ?? "unknown";
                    steps.Add(new TraceStep(id, record.At, TraceStepKinds.Tool, name, Safe(Text(d, "outcome")) ?? "", Long(d, "durationMs"), null, TraceLinks.Exact,
                        Items: IntOf(d, "items"), Version: Safe(Text(d, "contextVersion"))));
                    break;
                }
                case AuditActions.KnowledgeProposed:
                    // A chamada da ferramenta já é um passo; aqui só se conta o candidato que de fato nasceu.
                    if (Safe(Text(d, "entryId")) is { } entryId) proposed.Add(entryId);
                    break;
                case AuditActions.IdeDenied:
                    steps.Add(new TraceStep(id, record.At, TraceStepKinds.Denied, Text(d, "resource") is not null ? "resource" : Safe(Text(d, "tool")) ?? "unknown",
                        Safe(Text(d, "code")) ?? "", Long(d, "durationMs"), null, TraceLinks.Exact));
                    break;
                case AuditActions.QualityReviewed:
                {
                    var reviewId = Safe(Text(d, "reviewId"));
                    if (reviewId is null) break;
                    reviewIds.Add(reviewId);
                    reviewsById.TryGetValue(reviewId, out var stored);
                    steps.Add(new TraceStep(id, record.At, TraceStepKinds.Review, Safe(Text(d, "mode")) ?? "workingTree", Safe(Text(d, "verdict")) ?? "",
                        stored is null ? null : Math.Max(0, (long)(stored.FinishedAt - stored.CreatedAt).TotalMilliseconds), reviewId, TraceLinks.Exact,
                        Items: IntOf(d, "findings"), Tree: Safe(stored?.TreeId)));
                    break;
                }
            }
        }

        var decisions = DecisionsOf(project, reviewIds, steps);
        var (first, last) = spans[connectionId];
        var overlapping = spans.Any(other => other.Key != connectionId && other.Value.First <= last + HookMargin && other.Value.Last >= first - HookMargin);
        AddWindowSteps(steps, project, deliveryList, client, first, last);

        steps.Sort((a, b) => a.At != b.At ? a.At.CompareTo(b.At) : string.CompareOrdinal(a.Id, b.Id));
        var (plan, missing) = TraceJudgement.Plan(brief, steps);
        var traceId = TraceIdOf(own);
        var originBootId = traceId is null ? null : OriginBootOf(project, traceId);
        var originBoot = originBootId is null || !bootsAvailable ? null : FindBoot(projectId, originBootId);
        bool? originBootFound = originBootId is null || !bootsAvailable ? null : originBoot is not null;
        if (originBootFound == false) bootRecordGone = true;
        var (state, gaps) = TraceJudgement.Judge(steps, decisions, missing, bootRecordGone, overlapping, now);
        var lastActivity = steps.Count == 0 ? last : steps.Max(step => step.At);
        if (last > lastActivity) lastActivity = last;
        return new ExecutionTrace(connectionId, client, origin.Length == 0 ? "mcp" : origin, first, lastActivity,
            brief is null ? null : new TraceTask(brief.Kind, brief.Risk), plan, steps, state, gaps, new TraceLesson(LessonSignal(brief, steps), proposed.Count),
            traceId, traceId is null ? null : HandoffRecorded(projectId, traceId), originBootId, originBootFound,
            RecoveryLink(originBoot?.RecoversBootId), RecoveryLink(originBoot?.RecoveredByBootId));
    }

    // O traceId é o taskId que a ferramenta carimbou; o último da sessão vale, e só o que tem o formato de id sai.
    private static string? TraceIdOf(IReadOnlyList<AuditRecord> own) =>
        own.Select(record => Text(record.Detail, PipelineTrail.TraceIdKey)).LastOrDefault(id => PipelineIds.IsValid(id));

    // Os ids da recuperação vêm do registro do Boot; só o que tem o formato de id sai.
    private static string? RecoveryLink(string? id) => id is not null && BootIds.IsValid(id) ? id : null;

    // O bootId vem do registro de progresso que abriu a tarefa (a tela o grava ao lado do traceId); o primeiro vale, e só o que tem o formato de id sai.
    private static string? OriginBootOf(IReadOnlyList<AuditRecord> project, string traceId) =>
        project
            .Where(record => record.Action == AuditActions.PipelineProgress && Text(record.Detail, PipelineTrail.TraceIdKey) == traceId)
            .Select(record => Text(record.Detail, "bootId"))
            .FirstOrDefault(id => id is not null && BootIds.IsValid(id));

    private bool? HandoffRecorded(string projectId, string traceId)
    {
        if (pipeline is null) return null;
        try
        {
            return pipeline.Find(projectId, traceId) is { } task ? PipelineGuard.Live(task, AuxiliaryArtifactKinds.AgentHandoff).Count > 0 : null;
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static string LessonSignal(TraceBrief? brief, IReadOnlyList<TraceStep> steps) =>
        brief?.Kind is TaskKinds.Bugfix or TaskKinds.Security && steps.Any(step => step.Kind == TraceStepKinds.Review) ? TraceLessonSignals.RootCauseFix : TraceLessonSignals.None;

    // As decisões da pessoa sobre revisões desta sessão: não levam o id da conexão (vêm da tela), mas levam o da revisão.
    private static List<TraceDecision> DecisionsOf(IReadOnlyList<AuditRecord> project, HashSet<string> reviewIds, List<TraceStep> steps)
    {
        var result = new List<TraceDecision>();
        foreach (var record in project)
        {
            if (record.Action is not (AuditActions.QualityDeliveryDecided or AuditActions.QualityFindingDecided)) continue;
            if (Safe(Text(record.Detail, "reviewId")) is not { } reviewId || !reviewIds.Contains(reviewId)) continue;
            var decision = Safe(Text(record.Detail, "decision")) ?? "";
            var name = record.Action == AuditActions.QualityDeliveryDecided ? $"delivery_{decision}" : decision;
            result.Add(new TraceDecision(record.At, reviewId, name));
            steps.Add(new TraceStep($"audit:{record.Line}", record.At, TraceStepKinds.Decision, name, "", null, reviewId, TraceLinks.Exact));
        }
        return result;
    }

    // Os hooks rodam noutro processo, sem o id da conexão, e as entregas de contexto não o guardam: entram só por projeto e horário, e dizem isso.
    private static void AddWindowSteps(
        List<TraceStep> steps, IReadOnlyList<AuditRecord> project, IReadOnlyList<ContextDeliveryRecord>? deliveryList, string? client, DateTimeOffset first, DateTimeOffset last)
    {
        var from = first - HookMargin;
        var to = last + HookMargin;
        foreach (var record in project)
        {
            if (record.At < from || record.At > to || Text(record.Detail, ConnectionAuditLog.ConnectionIdKey) is not null) continue;
            var (name, outcome) = record.Action switch
            {
                AuditActions.IdeBootstrap => ("session", "delivered"),
                AuditActions.IdePrompt => ("prompt", "warned"),
                AuditActions.IdeStop => ("stop", "reminded"),
                _ => ("", "")
            };
            if (name.Length == 0) continue;
            steps.Add(new TraceStep($"audit:{record.Line}", record.At, TraceStepKinds.Hook, name, outcome, null, null, TraceLinks.Window, Version: Safe(Text(record.Detail, "contextVersion"))));
        }

        foreach (var delivery in deliveryList ?? [])
        {
            if (delivery.DeliveredAt < from || delivery.DeliveredAt > to) continue;
            var channel = delivery.Destination.Channel;
            if (channel is not (ContextChannels.McpTool or ContextChannels.McpResource or ContextChannels.SessionHook)) continue;
            // O hook não diz o cliente; no MCP, outro cliente declarado não é desta sessão.
            if (channel != ContextChannels.SessionHook && client is not null && delivery.Destination.Client is { } other && !string.Equals(other, client, StringComparison.Ordinal)) continue;
            if (!ContextDeliveryIds.IsValid(delivery.Id)) continue;
            steps.Add(new TraceStep(delivery.Id, delivery.DeliveredAt, TraceStepKinds.Context, Safe(channel) ?? "unspecified", delivery.Reused ? "reused" : "composed", null,
                delivery.Id, TraceLinks.Window, Items: delivery.Sources.Count, Tokens: delivery.UsedTokens, Version: Safe(delivery.ContextVersion)));
        }
    }

    private BootRecord? FindBoot(string projectId, string bootId)
    {
        try
        {
            return boots!.Find(projectId, bootId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static TraceBrief? BriefOf(JsonObject? brief)
    {
        if (brief is null) return null;
        var kind = Safe(Text(brief, "kind"));
        var risk = Safe(Text(brief, "risk"));
        if (kind is null || risk is null || !TaskKinds.All.Contains(kind) || !TaskRisks.All.Contains(risk)) return null;
        return new TraceBrief(kind, risk, Strings(brief["steps"]), Strings(brief["required"]));
    }

    private static IReadOnlyList<string> Strings(JsonNode? node) =>
        node is JsonArray list ? [.. list.Select(item => Safe(JsonRead.Text(item))).OfType<string>().Distinct(StringComparer.Ordinal).Take(20)] : [];

    private static string? ProjectOf(AuditRecord record) => Text(record.Detail, "projectId");

    private static string? Text(JsonObject detail, string name) => JsonRead.Text(detail, name);

    private static int? IntOf(JsonObject detail, string name) => Long(detail, name) is { } number ? (int)Math.Min(number, int.MaxValue) : null;

    // Lido do disco o número é long; montado na memória, pode ser int.
    private static long? Long(JsonObject detail, string name) =>
        detail[name] is not JsonValue value ? null
        : value.TryGetValue<long>(out var number) ? Math.Max(0, number)
        : value.TryGetValue<int>(out var small) ? Math.Max(0, small)
        : null;

    // Identificadores, nomes de ferramenta e códigos: o que sai do formato some em vez de ir para a tela.
    private static string? Safe(string? text) => text is not null && SafePattern().IsMatch(text) ? text : null;

    // O nome que a IDE diz ter é livre; só passa texto curto, sem barra nem caractere de controle.
    private static string? SafeClient(string? text) => text is not null && ClientPattern().IsMatch(text) ? text : null;

    [GeneratedRegex("^cx-[0-9a-f]{12}$")]
    private static partial Regex ConnectionIdPattern();

    [GeneratedRegex(@"^[A-Za-z0-9_.:+\-]{1,80}$")]
    private static partial Regex SafePattern();

    [GeneratedRegex(@"^[A-Za-z0-9_.+\- ]{1,60}$")]
    private static partial Regex ClientPattern();
}
