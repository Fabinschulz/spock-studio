using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Models;
using Mariliz.Application.Planning;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Readiness;

/// <summary>O que o ciclo precisa saber para recusar a passagem ao agente. Nunca lê o ticket: só a última rodada gravada.</summary>
/// <param name="Evaluated">Houve ao menos uma avaliação. Sem avaliação o Spock não conhece pergunta nenhuma, e não inventa uma.</param>
public sealed record ReadinessGateStatus(bool Evaluated, string State, int BlockingOpen, IReadOnlyList<string> Questions);

public interface IReadinessGate
{
    ReadinessGateStatus Status(string projectId, string taskKey);
}

/// <summary>
/// A única regra de liberação: tarefa avaliada como impedida, com pergunta obrigatória sem resposta, não vai ao agente nem ganha ambiente. Tarefa que nunca foi
/// avaliada não tem pergunta que o Spock conheça, então passa: a barreira recusa o que o Spock sabe estar impedido, não inventa impedimento.
/// </summary>
public static class ReadinessGateGuard
{
    public static void Require(IReadinessGate? gate, string projectId, string taskKey, string what)
    {
        if (gate?.Status(projectId, taskKey) is not { Evaluated: true, State: ReadinessStates.Blocked, BlockingOpen: > 0 } status) return;
        throw new EngineException(ReadinessErrors.TaskBlocked,
            $"A tarefa {taskKey} está impedida: {status.BlockingOpen} pergunta(s) obrigatória(s) sem resposta. Responda na tela da tarefa (ou complete o ticket com o que falta e reavalie) antes de {what}.");
    }
}

/// <summary>
/// A tarefa impedida: lê o ticket sincronizado, decide por regra escrita se há impacto e se falta informação para implementar com precisão, gera as perguntas,
/// guarda cada rodada e reavalia a cada resposta. O modelo só entra quando a pessoa pede, só acrescenta perguntas opcionais e nunca decide o estado. Não escreve no
/// tracker, no git nem no projeto, e não chama a rede: lê o que as fontes já sincronizaram.
/// </summary>
public sealed class TaskReadinessService(
    WorkspaceAuthorizer workspace,
    IntegrationHub? hub,
    IReadinessStore store,
    IClock clock,
    TaskContextService? taskContext = null,
    ModelGateway? models = null,
    TimeSpan? modelTimeout = null,
    IReadinessRecordStore? records = null,
    ReadinessSpecService? spec = null,
    ReadinessTicketNote? ticketNote = null) : IReadinessGate, IReadinessSpecSync
{
    public const int MaxSummaryChars = 300;

    private static readonly Regex KeyPattern = new(@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,63}\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

    // ----------------------------------------------------------------------------------------------------------------------------
    // Ler
    // ----------------------------------------------------------------------------------------------------------------------------

    /// <summary>A última rodada gravada, sem reler o ticket nem gravar nada.</summary>
    public ReadinessView Get(string projectId, string taskKey)
    {
        var key = NormalizeKey(taskKey);
        workspace.RequireRoot(projectId);
        var rounds = store.Rounds(projectId, key);
        var read = ReadTicket(projectId, key);
        return ViewOf(projectId, key, rounds, read.Ticket, read.Summary, rounds.Count == 0 ? NotEvaluatedReason(projectId, key) : null);
    }

    // Sem rodada nesta máquina nem na spec, mas com um comentário do Spock no ticket dizendo que está impedida: a barreira continua valendo e a tela diz por quê.
    private ReadinessReason NotEvaluatedReason(string projectId, string key) =>
        BlockedMarker(projectId, key) is { } marker
            ? new(ReadinessErrors.NotEvaluated,
                $"O ticket tem um comentário do Spock dizendo que esta tarefa está impedida (rodada {marker.Round}), mas o histórico não está nesta máquina nem na branch da tarefa. Avalie de novo para ver as perguntas; até lá a tarefa segue barrada.")
            : new(ReadinessErrors.NotEvaluated, "A tarefa ainda não foi avaliada.");

    // Só no sentido seguro: um comentário que diz "impedida" mantém a barreira; um que diz "pronta" não libera nada, porque qualquer pessoa pode escrever no ticket.
    private ReadinessCommentMarker? BlockedMarker(string projectId, string key) =>
        ReadinessTicketComment.LatestMarker(key, SyncedComments(projectId, key)) is { State: ReadinessStates.Blocked, BlockingOpen: > 0 } marker ? new(marker.Round, marker.BlockingOpen) : null;

    private sealed record ReadinessCommentMarker(int Round, int BlockingOpen);

    private IReadOnlyList<string> SyncedComments(string projectId, string key)
    {
        if (hub is null) return [];
        var texts = new List<string>();
        foreach (var link in hub.Projects.List(projectId).Where(link => link.Scope.DataKinds.Contains(DataKinds.Issues)))
            foreach (var stored in hub.Projects.Data(link).Items.Values)
                if (stored.Item.Kind == DataKinds.Issues && string.Equals(stored.Item.ExternalId.TrimStart('#'), key, StringComparison.OrdinalIgnoreCase))
                    texts.AddRange((stored.Item.Detail?.Comments ?? []).Select(comment => comment.Text));
        return texts;
    }

    public ReadinessGateStatus Status(string projectId, string taskKey)
    {
        var key = NormalizeKey(taskKey);
        var last = store.Rounds(projectId, key).LastOrDefault();
        if (last is null)
            return BlockedMarker(projectId, key) is { } marker
                ? new ReadinessGateStatus(true, ReadinessStates.Blocked, marker.BlockingOpen, [])
                : new ReadinessGateStatus(false, ReadinessStates.NotAssessed, 0, []);
        var open = last.Questions.Where(question => question is { Status: ReadinessQuestionStatuses.Open, Blocking: true }).Select(question => question.Text).ToList();
        return new ReadinessGateStatus(true, last.State, open.Count, open);
    }

    // ----------------------------------------------------------------------------------------------------------------------------
    // Avaliar
    // ----------------------------------------------------------------------------------------------------------------------------

    public async Task<ReadinessView> EvaluateAsync(string projectId, string taskKey, bool withModel, string actor, CancellationToken ct)
    {
        var key = NormalizeKey(taskKey);
        var root = workspace.RequireRoot(projectId);
        var read = ReadTicket(projectId, key);
        if (read.Ticket is null)
            return ViewOf(projectId, key, store.Rounds(projectId, key), null, null, read.Reason);

        var ticket = read.Ticket;
        var signals = TaskSignalReader.Read(ticket.Ask);
        var map = await ReadMapAsync(projectId, key, ticket, ct);
        var context = new RuleContext(ticket, signals, map, MissingPaths(root, signals));

        ReadinessModelResult modelResult = new(ReadinessModelStates.NotRequested, null, 0);
        ReadinessModelOutcome? outcome = null;
        if (withModel)
        {
            if (models is null || models.Connection() is not { Configured: true })
                modelResult = new(ReadinessModelStates.Unavailable, "MODEL_NOT_CONFIGURED", 0);
            else
            {
                var before = store.Rounds(projectId, key).LastOrDefault();
                outcome = await new ReadinessModelStage(models, modelTimeout).AskAsync(ticket.Title, ticket.Description, before?.Questions ?? [], ct);
                if (outcome.State == ReadinessModelStates.Failed) modelResult = new(ReadinessModelStates.Failed, outcome.Code, 0);
            }
        }

        var rounds = store.Locked(projectId, () => Commit(projectId, key, context, outcome, modelResult, withModel, actor));
        await SyncAsync(projectId, key, ct);
        return ViewOf(projectId, key, rounds, ticket, read.Summary, null);
    }

    private IReadOnlyList<ReadinessRound> Commit(
        string projectId, string key, RuleContext context, ReadinessModelOutcome? outcome, ReadinessModelResult modelResult, bool withModel, string actor)
    {
        var rounds = store.Rounds(projectId, key);
        var last = rounds.LastOrDefault();
        var number = (last?.Round ?? 0) + 1;
        var evaluation = ReadinessEvaluator.Evaluate(context, last?.Questions ?? [], number);
        var questions = evaluation.Questions.ToList();
        var opened = evaluation.Opened.ToList();

        if (outcome is { State: ReadinessModelStates.Used } && evaluation.State != ReadinessStates.NoImpact)
        {
            var added = 0;
            foreach (var asked in outcome.Questions)
            {
                var id = "q-model-" + Hashing.Sha256(ReadinessText.Fold(asked.Text))[..8];
                if (questions.Any(question => question.Id == id)) continue;
                questions.Add(new ReadinessQuestion(id, "model", ReadinessOrigins.Model, false, asked.Text, asked.Why, [asked.Owner], null,
                    ReadinessQuestionStatuses.Open, null, number, null, null, []));
                opened.Add(id);
                added++;
            }
            modelResult = new(ReadinessModelStates.Used, null, added);
        }

        var inputHash = context.Ticket.Hash;
        var fingerprint = ReadinessHash.Fingerprint(inputHash, evaluation.State, evaluation.Impact, questions);
        if (last is not null && !withModel && ReadinessHash.Fingerprint(last.InputHash, last.State, last.Impact, last.Questions) == fingerprint) return rounds;

        var trigger = last is null ? ReadinessTriggers.Initial : withModel ? ReadinessTriggers.Model : ReadinessTriggers.Reevaluate;
        var round = Seal(new ReadinessRound(ReadinessContract.Round, projectId, key.ToUpperInvariant(), number, last?.Round, clock.UtcNow, trigger, actor, inputHash,
            ReadinessContract.RuleSet, evaluation.State, evaluation.Impact, questions, opened, evaluation.Closed, modelResult, ""));
        store.Save(round);
        return [.. rounds, round];
    }

    // ----------------------------------------------------------------------------------------------------------------------------
    // Responder e dispensar
    // ----------------------------------------------------------------------------------------------------------------------------

    public ReadinessView Answer(string projectId, string taskKey, string questionId, ReadinessAnswerInput input, string actor)
    {
        var key = NormalizeKey(taskKey);
        workspace.RequireRoot(projectId);
        if (!ReadinessAnswerSources.All.Contains(input.Source, StringComparer.Ordinal))
            throw new EngineException(ProtocolErrorCodes.InvalidParams, $"'source' precisa ser um destes: {string.Join(", ", ReadinessAnswerSources.All)}.");
        RequireSafeText(input.Text, input.Who, input.Reference);
        var read = ReadTicket(projectId, key);
        var ticket = read.Ticket ?? throw new EngineException(read.Reason!.Code, read.Reason.Message);

        var rounds = store.Locked(projectId, () =>
        {
            var current = store.Rounds(projectId, key);
            var last = current.LastOrDefault() ?? throw new EngineException(ReadinessErrors.NotEvaluated, "Avalie a tarefa antes de responder.");
            var context = ContextFrom(projectId, ticket, last);
            var number = last.Round + 1;
            var now = clock.UtcNow;
            var (questions, opened, closed) = ReadinessEvaluator.Answer(last.Questions, questionId, input, context, now, actor, number);
            return Append(current, last, context, questions, opened, closed, ReadinessTriggers.Answer, actor, projectId, key);
        });
        return ViewOf(projectId, key, rounds, ticket, read.Summary, null);
    }

    public ReadinessView Dismiss(string projectId, string taskKey, string questionId, string reason, string? who, string actor)
    {
        var key = NormalizeKey(taskKey);
        workspace.RequireRoot(projectId);
        RequireSafeText(reason, who, null);
        var read = ReadTicket(projectId, key);
        var ticket = read.Ticket ?? throw new EngineException(read.Reason!.Code, read.Reason.Message);

        var rounds = store.Locked(projectId, () =>
        {
            var current = store.Rounds(projectId, key);
            var last = current.LastOrDefault() ?? throw new EngineException(ReadinessErrors.NotEvaluated, "Avalie a tarefa antes de dispensar uma pergunta.");
            var context = ContextFrom(projectId, ticket, last);
            var (questions, closed) = ReadinessEvaluator.Dismiss(last.Questions, questionId, reason, who, clock.UtcNow, actor, last.Round + 1);
            return Append(current, last, context, questions, [], closed, ReadinessTriggers.Dismiss, actor, projectId, key);
        });
        return ViewOf(projectId, key, rounds, ticket, read.Summary, null);
    }

    // Depois de registrar a resposta o Spock reavalia com as mesmas regras e o mapa que valia na última rodada: o que a pessoa respondeu não muda o ticket.
    private IReadOnlyList<ReadinessRound> Append(
        IReadOnlyList<ReadinessRound> rounds, ReadinessRound last, RuleContext context, IReadOnlyList<ReadinessQuestion> questions, IReadOnlyList<string> opened,
        IReadOnlyList<string> closed, string trigger, string actor, string projectId, string key)
    {
        var number = last.Round + 1;
        var evaluation = ReadinessEvaluator.Evaluate(context, questions, number);
        var allOpened = opened.Concat(evaluation.Opened).Distinct(StringComparer.Ordinal).ToList();
        var allClosed = closed.Concat(evaluation.Closed).Distinct(StringComparer.Ordinal).ToList();
        var round = Seal(new ReadinessRound(ReadinessContract.Round, projectId, key.ToUpperInvariant(), number, last.Round, clock.UtcNow, trigger, actor, context.Ticket.Hash,
            ReadinessContract.RuleSet, evaluation.State, evaluation.Impact, evaluation.Questions, allOpened, allClosed, new(ReadinessModelStates.NotRequested, null, 0), ""));
        store.Save(round);
        return [.. rounds, round];
    }

    private RuleContext ContextFrom(string projectId, ReadinessTicket ticket, ReadinessRound last)
    {
        var signals = TaskSignalReader.Read(ticket.Ask);
        var impact = last.Impact;
        var map = impact.EvidenceFiles is { } files ? new ReadinessMap(true, files, impact.Dependents, impact.Tests) : ReadinessMap.Unknown;
        return new RuleContext(ticket, signals, map, MissingPaths(workspace.RequireRoot(projectId), signals));
    }

    // ----------------------------------------------------------------------------------------------------------------------------
    // Ticket e mapa
    // ----------------------------------------------------------------------------------------------------------------------------

    private sealed record TicketRead(ReadinessTicket? Ticket, string? Summary, ReadinessReason? Reason);

    private TicketRead ReadTicket(string projectId, string key)
    {
        if (hub is null) return Missing(ReadinessErrors.TicketNotFound, "As fontes sincronizadas não estão disponíveis nesta sessão.");

        var links = hub.Projects.List(projectId).Where(link => link.Scope.DataKinds.Contains(DataKinds.Issues)).ToList();
        var items = links.SelectMany(link => hub.Projects.Data(link).Items.Values.Select(stored => stored.Item)).Where(item => item.Kind == DataKinds.Issues).ToList();
        var byKey = items.GroupBy(item => item.ExternalId.TrimStart('#'), StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        if (!byKey.TryGetValue(key, out var item))
            return Missing(ReadinessErrors.TicketNotFound, "O item desta tarefa não está entre os sincronizados do projeto: sincronize a fonte na tela Integrações.");
        if (item.Detail is not { } detail)
            return Missing(ReadinessErrors.TicketNotRead, "O item está sincronizado só pelo resumo: leia a descrição, os comentários e os anexos (preparar o item) antes de avaliar.");

        var limits = new List<string>();
        var attachmentTexts = new List<string>();
        var attachments = detail.Attachments ?? [];
        if (attachments.Count > 0 && hub.Insights is { } insights)
        {
            var ready = insights.Read(projectId, item.ExternalId.TrimStart('#'))
                .Where(insight => insight is { Status: "ready", Text: not null } && insight.Basis == InsightBasis.DeterministicExtraction).ToList();
            attachmentTexts.AddRange(ready.Select(insight => IntelligencePolicy.RedactMachinePaths(SecretScanner.RedactLines(insight.Text!.Text))));
            if (ready.Count < attachments.Count)
                limits.Add($"{attachments.Count - ready.Count} de {attachments.Count} anexo(s) sem texto lido: para essas, as regras só viram o nome do arquivo.");
        }
        else if (attachments.Count > 0)
            limits.Add($"{attachments.Count} anexo(s) sem texto lido: as regras só viram o nome do arquivo.");
        if (detail.Comments is null) limits.Add("Os comentários do item não foram lidos.");
        if (detail.CommentsTruncated) limits.Add("Só os comentários mais recentes foram lidos.");

        var blockers = BlockersOf(item, detail, byKey);
        // O que sai daqui vai para a spec versionada e para o comentário do ticket: sem segredo e sem caminho desta máquina. O comentário que o próprio Spock deixou
        // (reconhecido pelo marcador) não é texto do ticket: contá-lo faria a resposta de uma pergunta mudar as regras que a geraram.
        static string Clean(string text) => IntelligencePolicy.RedactMachinePaths(SecretScanner.RedactLines(text));
        var description = Clean(item.Description ?? "");
        var criteria = Clean(detail.AcceptanceCriteriaField?.Text ?? "");
        var comments = (detail.Comments ?? []).Where(comment => !ReadinessTicketComment.IsOwn(comment.Text)).Select(comment => Clean(comment.Text)).ToList();
        var names = attachments.Select(attachment => attachment.Name).ToList();
        var remote = (detail.RemoteLinks ?? []).Select(link => $"{link.Title} {link.Url}").ToList();

        var hash = Hashing.Sha256(JsonSerializer.Serialize(new { item.Title, description, criteria, comments, names, attachmentTexts, remote, blockers }, IntegrationJson.Options));
        var ticket = new ReadinessTicket(key, item.Title, item.Type, description, criteria, comments, names, attachmentTexts, remote, blockers, limits, hash);
        return new TicketRead(ticket, ReadinessText.Flat(description, MaxSummaryChars), null);

        static TicketRead Missing(string code, string message) => new(null, null, new ReadinessReason(code, message));
    }

    private static IReadOnlyList<ReadinessBlocker> BlockersOf(WorkItem item, WorkItemDetail detail, IReadOnlyDictionary<string, WorkItem> byKey)
    {
        var blockers = new List<ReadinessBlocker>();
        void Add(string key, string? title, string? status)
        {
            var cleaned = key.TrimStart('#');
            if (blockers.Any(existing => string.Equals(existing.Key, cleaned, StringComparison.OrdinalIgnoreCase))) return;
            if (byKey.TryGetValue(cleaned, out var found))
                blockers.Add(new ReadinessBlocker(cleaned, found.Title, found.Status, PlanningText.StatusCategory(found.StatusCategory, found.Status) == Mariliz.Application.Planning.StatusCategories.Done, true));
            else if (status is not null)
                blockers.Add(new ReadinessBlocker(cleaned, title, status, PlanningText.StatusCategory(null, status) == Mariliz.Application.Planning.StatusCategories.Done, true));
            else
                blockers.Add(new ReadinessBlocker(cleaned, title, null, false, false));
        }

        foreach (var key in item.BlockedBy ?? []) Add(key, null, null);
        foreach (var link in detail.Links ?? [])
        {
            var relation = ReadinessText.Fold(link.Relation);
            if (relation.Contains("blocked by", StringComparison.Ordinal) || relation.Contains("bloquead", StringComparison.Ordinal)
                || (ReadinessText.Fold(link.Type).Contains("block", StringComparison.Ordinal) && link.Direction == WorkItemDirections.Inward))
                Add(link.Key, link.Title, link.Status);
        }
        return blockers;
    }

    private async Task<ReadinessMap> ReadMapAsync(string projectId, string key, ReadinessTicket ticket, CancellationToken ct)
    {
        if (taskContext is null) return ReadinessMap.Unknown;
        try
        {
            var found = await taskContext.ComposeAsync(projectId, null, key, ReadinessText.Flat(ticket.Ask, 600), ContextRole.Implementer, ct);
            // Sem evidência e com limitação dita, o índice pode simplesmente não estar pronto: não afirmo "não achou", digo "Sem dado".
            if (found.Evidence.Count == 0 && found.Limitations.Count > 0) return ReadinessMap.Unknown;
            return new ReadinessMap(true, found.Evidence.Count, found.ImpactChecked ? found.Dependents.Count : null, found.ImpactChecked ? found.Tests.Count : null);
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException or HttpRequestException)
        {
            return ReadinessMap.Unknown;
        }
    }

    private static IReadOnlyList<string> MissingPaths(string root, TaskSignals signals)
    {
        var missing = new List<string>();
        foreach (var path in signals.CitedPaths.Take(TaskSignalReader.MaxCitedPaths))
        {
            var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full) && !Directory.Exists(full)) missing.Add(path);
        }
        return missing;
    }

    // ----------------------------------------------------------------------------------------------------------------------------
    // Montar a resposta
    // ----------------------------------------------------------------------------------------------------------------------------

    private ReadinessView ViewOf(string projectId, string key, IReadOnlyList<ReadinessRound> rounds, ReadinessTicket? ticket, string? summary, ReadinessReason? reason)
    {
        var current = rounds.LastOrDefault();
        var open = current?.Questions.Where(question => question.Status == ReadinessQuestionStatuses.Open).ToList() ?? [];
        var history = rounds.Select(round => new ReadinessRoundSummary(round.Round, round.At, round.Trigger, round.Actor, round.State, round.Opened, round.Closed,
            round.Questions.Count(question => question is { Blocking: true } && question.OpenedInRound <= round.Round && (question.ClosedInRound is null || question.ClosedInRound > round.Round)))).ToList();
        // Sem o ticket lido agora, o estado é "não avaliada": a última rodada vale como histórico, não como liberação.
        var state = ticket is null ? ReadinessStates.NotAssessed : current?.State ?? ReadinessStates.NotAssessed;
        return new ReadinessView(projectId, key.ToUpperInvariant(), ticket?.Title, summary, state, reason, open.Count(question => question.Blocking), open.Count(question => !question.Blocking),
            current, history, models is not null && models.Connection() is { Configured: true }, RecordOf(projectId, key, current));
    }

    private ReadinessRecordView RecordOf(string projectId, string key, ReadinessRound? current)
    {
        var specState = records?.Read(projectId, key).Spec
            ?? new ReadinessSpecState(ReadinessSpecStates.Pending, null, 0, null,
                spec is null ? "Sem dado: a spec da tarefa não está configurada nesta sessão." : "Ainda não gravada: o ambiente da tarefa ainda não existe, ou nenhuma rodada foi feita depois dele.", null);
        var ticketState = ticketNote?.StateOf(projectId, key, current) ?? new ReadinessTicketState(ReadinessTicketStates.None, current?.Round, null, null, false, "Sem dado: o registro no ticket não está configurado nesta sessão.");
        return new ReadinessRecordView(specState, ticketState);
    }

    // Segredo e caminho desta máquina não entram em resposta nenhuma: ela vai para a spec versionada e para o ticket. A recusa diz o que fazer.
    private static void RequireSafeText(params string?[] texts)
    {
        var joined = string.Join("\n", texts.Where(text => !string.IsNullOrEmpty(text)));
        if (SecretScanner.Scan(joined) is { Count: > 0 } secrets)
            throw new EngineException(ReadinessErrors.AnswerHasSecret,
                $"A resposta parece conter um segredo ({secrets[0].Rule}, linha {secrets[0].Line}). Ela vai para a spec da tarefa e para o ticket, então credenciais não entram: tire o valor e diga só onde ele fica guardado.");
        if (IntelligencePolicy.UnsafeReason(joined) is { } reason)
            throw new EngineException(ReadinessErrors.AnswerHasMachinePath,
                $"A resposta {reason}. Ela vai para a spec da tarefa e para o ticket: troque pelo caminho relativo ao repositório ou pelo nome do arquivo.");
    }

    // ----------------------------------------------------------------------------------------------------------------------------
    // Spec da tarefa e comentário no ticket
    // ----------------------------------------------------------------------------------------------------------------------------

    /// <summary>Como <see cref="Answer"/>, e depois leva a rodada à spec da tarefa se o ambiente já existe.</summary>
    public async Task<ReadinessView> AnswerAsync(string projectId, string taskKey, string questionId, ReadinessAnswerInput input, string actor, CancellationToken ct)
    {
        Answer(projectId, taskKey, questionId, input, actor);
        await SyncAsync(projectId, taskKey, ct);
        return Get(projectId, taskKey);
    }

    public async Task<ReadinessView> DismissAsync(string projectId, string taskKey, string questionId, string reason, string? who, string actor, CancellationToken ct)
    {
        Dismiss(projectId, taskKey, questionId, reason, who, actor);
        await SyncAsync(projectId, taskKey, ct);
        return Get(projectId, taskKey);
    }

    /// <summary>
    /// Grava na spec da tarefa (na branch) as rodadas que ainda não estão lá, quando o ambiente existe. Só depois de gravadas e commitadas o cache local deixa de guardar as
    /// antigas e fica com a última, que é o que a barreira precisa. Sem ambiente, nada muda: o histórico fica no cache e no ticket.
    /// </summary>
    public async Task SyncAsync(string projectId, string taskKey, CancellationToken ct)
    {
        if (spec is null) return;
        var key = NormalizeKey(taskKey);
        var rounds = store.Rounds(projectId, key);
        if (rounds.Count == 0) return;
        var state = await spec.SyncAsync(projectId, key, rounds, ct);
        if (state.State == ReadinessSpecStates.Recorded) store.Locked(projectId, () => { store.Compact(projectId, key); return 0; });
    }

    public ReadinessTicketPreview TicketPreview(string projectId, string taskKey)
    {
        var key = NormalizeKey(taskKey);
        workspace.RequireRoot(projectId);
        var note = ticketNote ?? throw new EngineException(ReadinessErrors.TicketUnavailable, "O registro no ticket não está disponível nesta sessão.");
        var round = store.Rounds(projectId, key).LastOrDefault() ?? throw new EngineException(ReadinessErrors.NotEvaluated, "Avalie a tarefa antes de registrar no ticket.");
        return note.Preview(projectId, key, round, SyncedComments(projectId, key));
    }

    public async Task<ReadinessView> RegisterInTicketAsync(string projectId, string taskKey, int round, string previewHash, bool confirmed, CancellationToken ct)
    {
        var key = NormalizeKey(taskKey);
        workspace.RequireRoot(projectId);
        var note = ticketNote ?? throw new EngineException(ReadinessErrors.TicketUnavailable, "O registro no ticket não está disponível nesta sessão.");
        var current = store.Rounds(projectId, key).LastOrDefault() ?? throw new EngineException(ReadinessErrors.NotEvaluated, "Avalie a tarefa antes de registrar no ticket.");
        if (current.Round != round)
            throw new EngineException(ReadinessErrors.TicketRoundChanged, $"A tarefa já está na rodada {current.Round}. Gere a prévia de novo para registrar a rodada atual.");
        await note.RegisterAsync(projectId, key, current, previewHash, confirmed, SyncedComments(projectId, key), ct);
        return Get(projectId, key);
    }


    private static ReadinessRound Seal(ReadinessRound round) => round with { Hash = ReadinessHash.Of(round) };

    private static string NormalizeKey(string? taskKey)
    {
        var key = taskKey?.Trim().TrimStart('#') ?? "";
        return KeyPattern.IsMatch(key) ? key : throw new EngineException(ProtocolErrorCodes.InvalidParams, "'taskKey' precisa ser uma chave de item (letras, números, '.', '_' e '-').");
    }
}
