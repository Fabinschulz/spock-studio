using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Audit;
using Mariliz.Application.Integrations;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Core.Text;

namespace Mariliz.Application.Readiness;

/// <summary>
/// O comentário que o Spock deixa no ticket com a prontidão da tarefa: o que está impedido e o que já foi respondido. Uma última linha com marcador deixa o Spock
/// reconhecer o que ele mesmo escreveu (para não repetir e para não tomar o próprio comentário como texto do ticket) e reconstruir o mínimo que a barreira precisa.
/// </summary>
public static partial class ReadinessTicketComment
{
    private const int AnswerChars = 240;

    [GeneratedRegex(@"spock-prontidao:\s+(?<key>\S+)\s+rodada=(?<round>\d+)\s+estado=(?<state>[a-z_]+)\s+obrigatorias=(?<open>\d+)\s+hash=(?<hash>[0-9a-f]{8})", RegexOptions.CultureInvariant, 250)]
    private static partial Regex MarkerPattern();

    public sealed record Marker(string TaskKey, int Round, string State, int BlockingOpen, string Hash);

    public static bool IsOwn(string commentText) => MarkerPattern().IsMatch(commentText);

    /// <summary>O marcador mais recente (maior rodada) que o Spock deixou em comentários desta tarefa, ou nulo.</summary>
    public static Marker? LatestMarker(string taskKey, IEnumerable<string> comments) =>
        comments.Select(comment => MarkerPattern().Match(comment)).Where(match => match.Success && string.Equals(match.Groups["key"].Value, taskKey, StringComparison.OrdinalIgnoreCase))
            .Select(match => new Marker(match.Groups["key"].Value.ToUpperInvariant(), int.Parse(match.Groups["round"].Value), match.Groups["state"].Value, int.Parse(match.Groups["open"].Value), match.Groups["hash"].Value))
            .OrderByDescending(marker => marker.Round).FirstOrDefault();

    public static string MarkerLine(ReadinessRound round) =>
        $"spock-prontidao: {round.TaskKey} rodada={round.Round} estado={round.State} obrigatorias={round.Questions.Count(question => question is { Blocking: true, Status: ReadinessQuestionStatuses.Open })} hash={round.Hash[..8]}";

    public static IReadOnlyList<RichBlock> Build(ReadinessRound round)
    {
        var open = round.Questions.Where(question => question is { Blocking: true, Status: ReadinessQuestionStatuses.Open }).ToList();
        var blocks = new List<RichBlock>
        {
            RichBlock.Para(round.State switch
            {
                ReadinessStates.Blocked => $"Spock: tarefa impedida (rodada {round.Round}). Faltam respostas a {open.Count} pergunta(s) obrigatória(s) antes de implementar.",
                ReadinessStates.Implementable => $"Spock: tarefa pronta para implementar (rodada {round.Round}). As perguntas obrigatórias foram respondidas.",
                ReadinessStates.NoImpact => $"Spock: sem sinal de impacto no sistema (rodada {round.Round}). Isso não prova que não há impacto, só que nada no ticket ou no mapa do projeto aponta.",
                _ => $"Spock: avaliação da tarefa (rodada {round.Round})."
            })
        };
        if (open.Count > 0)
        {
            blocks.Add(RichBlock.Para("Perguntas obrigatórias em aberto:"));
            blocks.Add(RichBlock.Bullets(open.Select(question =>
                $"{question.Text} Por que importa: {question.Why} Quem costuma responder: {string.Join(", ", question.Owners.Select(ReadinessSpecFile.OwnerLabel))}.")));
        }

        var answered = round.Questions.Where(question => question.Answers.Any(answer => answer is { Kind: ReadinessAnswerKinds.Answer, Valid: true })).ToList();
        if (answered.Count > 0)
        {
            blocks.Add(RichBlock.Para("Respondido até aqui:"));
            blocks.Add(RichBlock.Bullets(answered.Select(question =>
            {
                var answer = question.Answers.Last(item => item is { Kind: ReadinessAnswerKinds.Answer, Valid: true });
                var who = string.IsNullOrWhiteSpace(answer.Who) ? "Sem dado" : Short(answer.Who, 80);
                return $"{question.Text} Resposta: {Short(answer.Text, AnswerChars)} (quem respondeu: {who}, fonte: {ReadinessSpecFile.OwnerLabel(answer.Source)}).";
            })));
        }

        var dismissed = round.Questions.Where(question => question.Status == ReadinessQuestionStatuses.Dismissed).ToList();
        if (dismissed.Count > 0)
        {
            blocks.Add(RichBlock.Para("Perguntas opcionais dispensadas, com o motivo:"));
            blocks.Add(RichBlock.Bullets(dismissed.Select(question =>
                $"{question.Text} Motivo: {Short(question.Answers.LastOrDefault(answer => answer.Kind == ReadinessAnswerKinds.Dismiss)?.Text ?? "Sem dado", AnswerChars)}.")));
        }

        blocks.Add(RichBlock.Para("Registrado pelo Spock Studio, com a confirmação de quem trabalha na tarefa."));
        blocks.Add(RichBlock.Para(MarkerLine(round)));
        return blocks;
    }

    /// <summary>O texto exato do comentário, como a pessoa o vê na prévia. É o que o hash da prévia cobre.</summary>
    public static string Flat(IReadOnlyList<RichBlock> blocks)
    {
        var text = new StringBuilder();
        foreach (var block in blocks)
        {
            if (block.Kind == RichBlock.List) foreach (var item in block.Items ?? []) text.Append("- ").Append(item).Append('\n');
            else text.Append(block.Text).Append('\n');
            text.Append('\n');
        }
        return text.ToString().TrimEnd() + "\n";
    }

    private static string Short(string value, int max)
    {
        var one = string.Join(' ', value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return one.Length <= max ? one : one[..max].TrimEnd() + "...";
    }
}

/// <summary>
/// Registrar a prontidão no ticket, em dois tempos que a pessoa vê: a prévia (o texto exato, já conferido contra segredo e caminho desta máquina) e a confirmação, que vale para
/// aquela prévia e para mais nenhuma. Um comentário por rodada, nunca automático e nunca repetido sozinho: uma escrita cortada pode ter chegado, então o estado "envio
/// interrompido" manda conferir o ticket antes de tentar de novo. Só o motor do app escreve no provedor.
/// </summary>
public sealed class ReadinessTicketNote(IReadinessTicketWriter writer, IReadinessRecordStore records, IClock clock, IAuditLog audit)
{
    private readonly object _gate = new();
    private readonly HashSet<string> _sending = new(StringComparer.Ordinal);

    /// <summary>O estado do que já foi dito ao ticket sobre a rodada, e se há como dizer.</summary>
    public ReadinessTicketState StateOf(string projectId, string taskKey, ReadinessRound? round)
    {
        var target = writer.Resolve(projectId, taskKey);
        var (available, unavailable) = (target.Available, target.Unavailable);
        if (round is null) return new(ReadinessTicketStates.None, null, null, null, available, unavailable);
        var entry = records.Read(projectId, taskKey).Comments.LastOrDefault(comment => comment.Round == round.Round && comment.Hash == round.Hash[..8]);
        return entry is null
            ? new(ReadinessTicketStates.None, round.Round, null, null, available, unavailable)
            : new(entry.State, round.Round, entry.Reason, entry.At, available, unavailable);
    }

    public ReadinessTicketPreview Preview(string projectId, string taskKey, ReadinessRound round, IReadOnlyList<string> syncedComments)
    {
        var text = ReadinessTicketComment.Flat(ReadinessTicketComment.Build(round));
        if (IntelligencePolicy.UnsafeReason(text) is { } unsafeReason)
            throw new EngineException(ReadinessErrors.TicketUnsafe,
                $"Não vou registrar no ticket: o texto {unsafeReason}. Remova esse trecho de onde ele veio (resposta ou ticket) e reavalie a tarefa.");
        var state = StateOf(projectId, taskKey, round);
        return new ReadinessTicketPreview(projectId, taskKey.ToUpperInvariant(), round.Round, text, Hashing.Sha256(text), writer.Resolve(projectId, taskKey).Site, AlreadyIn(round, syncedComments, state), state);
    }

    public async Task<ReadinessTicketState> RegisterAsync(
        string projectId, string taskKey, ReadinessRound round, string previewHash, bool confirmed, IReadOnlyList<string> syncedComments, CancellationToken ct)
    {
        if (!confirmed) throw new EngineException(ReadinessErrors.TicketNotConfirmed, "O comentário só vai ao ticket com a sua confirmação, depois de ler a prévia.");
        var preview = Preview(projectId, taskKey, round, syncedComments);
        if (!string.Equals(preview.Hash, previewHash, StringComparison.Ordinal))
            throw new EngineException(ReadinessErrors.TicketPreviewChanged, "A prévia que você confirmou não é mais a atual. Confira a prévia e confirme de novo.");
        if (preview.AlreadyRegistered)
            throw new EngineException(ReadinessErrors.TicketAlreadyRegistered, $"A rodada {round.Round} já foi registrada no ticket. Só uma rodada nova gera outro comentário.");

        if (writer.Resolve(projectId, taskKey) is { Available: false } target)
            throw new EngineException(ReadinessErrors.TicketUnavailable, target.Unavailable ?? "Esta tarefa não tem um ticket em que o Spock possa escrever.");

        var token = $"{projectId}:{taskKey.ToUpperInvariant()}:{round.Round}";
        lock (_gate)
        {
            if (!_sending.Add(token)) throw new EngineException(ReadinessErrors.TicketAlreadyRegistered, "O envio desta rodada já está em andamento.");
        }

        var hash8 = round.Hash[..8];
        try
        {
            Remember(projectId, taskKey, new(round.Round, hash8, ReadinessTicketStates.Sending, clock.UtcNow, "O envio começou e não terminou: o comentário pode ter chegado ao ticket. Confira o ticket antes de tentar de novo."));
            try
            {
                await writer.WriteAsync(projectId, taskKey.ToUpperInvariant(), ReadinessTicketComment.Build(round), ct);
            }
            catch (EngineException ex)
            {
                Remember(projectId, taskKey, new(round.Round, hash8, ReadinessTicketStates.Failed, clock.UtcNow,
                    $"{ex.Message} Confira o ticket: uma escrita cortada pode ter chegado. O Spock não repete sozinho."));
                Record(projectId, taskKey, round, ReadinessTicketStates.Failed);
                return StateOf(projectId, taskKey, round);
            }

            Remember(projectId, taskKey, new(round.Round, hash8, ReadinessTicketStates.Registered, clock.UtcNow, null));
            Record(projectId, taskKey, round, ReadinessTicketStates.Registered);
            return StateOf(projectId, taskKey, round);
        }
        finally
        {
            lock (_gate) _sending.Remove(token);
        }
    }

    private bool AlreadyIn(ReadinessRound round, IReadOnlyList<string> syncedComments, ReadinessTicketState state) =>
        state.State == ReadinessTicketStates.Registered
        || syncedComments.Any(comment => ReadinessTicketComment.IsOwn(comment) && comment.Contains($"rodada={round.Round} ", StringComparison.Ordinal) && comment.Contains($"hash={round.Hash[..8]}", StringComparison.Ordinal));

    private void Remember(string projectId, string taskKey, ReadinessCommentRecord entry) =>
        records.Update(projectId, taskKey, record => record with { Comments = [.. record.Comments.Where(item => !(item.Round == entry.Round && item.Hash == entry.Hash)), entry] });

    private void Record(string projectId, string taskKey, ReadinessRound round, string outcome) =>
        audit.Record(AuditActions.ReadinessTicketComment, new JsonObject
        {
            ["projectId"] = projectId, ["taskKey"] = taskKey.ToUpperInvariant(), ["round"] = round.Round.ToString(System.Globalization.CultureInfo.InvariantCulture), ["state"] = outcome
        });
}

/// <param name="Site">O nome da conexão (ou endereço) a que o comentário vai, para a prévia dizer onde cai.</param>
public sealed record ReadinessTicketTarget(bool Available, string? Site, string? Unavailable);

/// <summary>Quem escreve de fato no ticket. Separado para que o registro, a prévia e a confirmação sejam provados sem um provedor.</summary>
public interface IReadinessTicketWriter
{
    ReadinessTicketTarget Resolve(string projectId, string taskKey);

    /// <exception cref="EngineException">O provedor recusou ou não respondeu.</exception>
    Task WriteAsync(string projectId, string taskKey, IReadOnlyList<RichBlock> body, CancellationToken ct);
}

/// <summary>O vínculo de ticket do projeto cuja chave de projeto abre a chave da tarefa, como no acompanhamento do andamento. Só o motor do app tem conector que escreve.</summary>
public sealed class ProviderReadinessTicketWriter(ProjectIntegrationService projects, ConnectionService connections, ConnectorRegistry connectors) : IReadinessTicketWriter
{
    public ReadinessTicketTarget Resolve(string projectId, string taskKey) =>
        Find(projectId, taskKey) is { Error: null } found ? new(true, found.Connection!.Name, null) : new(false, null, Find(projectId, taskKey).Error);

    public async Task WriteAsync(string projectId, string taskKey, IReadOnlyList<RichBlock> body, CancellationToken ct)
    {
        var found = Find(projectId, taskKey);
        if (found.Error is not null) throw new EngineException(ReadinessErrors.TicketUnavailable, found.Error);
        var access = await connections.AccessForAsync(found.Connection!, ct);
        await found.Publisher!.AddCommentAsync(access, taskKey, body, ct);
    }

    private (IIssuePublisher? Publisher, IntegrationConnection? Connection, string? Error) Find(string projectId, string taskKey)
    {
        var link = projects.List(projectId).FirstOrDefault(candidate => candidate.Scope.DataKinds.Contains(DataKinds.Issues)
            && taskKey.StartsWith(candidate.Scope.Resource + "-", StringComparison.OrdinalIgnoreCase));
        if (link is null) return (null, null, "Esta tarefa não tem um vínculo de tickets neste projeto: sem ticket, o registro fica só na spec da tarefa.");
        if (connectors.Find(link.Provider) is not IIssuePublisher publisher) return (null, null, "A fonte deste ticket não aceita comentários pelo Spock.");
        var connection = connections.List().FirstOrDefault(candidate => candidate.Id == link.ConnectionId);
        if (connection is null) return (null, null, "A conexão deste vínculo não existe mais.");
        var ability = publisher.Ability(connection.Settings);
        return ability.Allowed ? (publisher, connection, null) : (null, null, ability.Reason ?? "Esta conexão não escreve.");
    }
}
