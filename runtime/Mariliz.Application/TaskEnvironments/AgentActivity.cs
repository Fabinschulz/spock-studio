using Mariliz.Application.Execution;
using Mariliz.Core.Policy;

namespace Mariliz.Application.TaskEnvironments;

/// <summary>O que o agente (Claude Code, Cursor, Codex) diz que está fazendo, ou o que o Spock soube por ele sem ele dizer.</summary>
public static class AgentPhases
{
    public const string Started = "started";
    public const string Progress = "progress";
    public const string Done = "done";
    public const string Failed = "failed";
    public const string Blocked = "blocked";

    public static readonly IReadOnlyList<string> All = [Started, Progress, Done, Failed, Blocked];

    public static bool IsFinal(string phase) => phase is Done or Failed or Blocked;
}

/// <summary>Onde o sinal nasceu: o agente chamou <c>spock_task_progress</c>, ou chamou qualquer ferramenta do Spock na pasta da tarefa (sinal de vida).</summary>
public static class AgentSignalSources
{
    public const string Agent = "agent";
    public const string Mcp = "mcp";
}

/// <summary>
/// O estado da implementação, na leitura da tela.
/// <c>none</c>: ninguém trabalhou na branch. <c>working</c>: há sinal recente. <c>stalled</c>: houve trabalho e o último sinal é antigo (o Spock não sabe se o
/// agente parou ou se está numa etapa longa). <c>completed</c>: o agente avisou que terminou, ou há pull request. <c>failed</c> e <c>blocked</c>: o agente avisou.
/// </summary>
public static class AgentStatuses
{
    public const string None = "none";
    public const string Working = "working";
    public const string Stalled = "stalled";
    public const string Completed = "completed";
    public const string Failed = "failed";
    public const string Blocked = "blocked";
}

public sealed record AgentMilestone(DateTimeOffset At, string Phase, string Source, string? Note);

/// <summary>
/// O que o Spock guarda em <c>agent-run.json</c>, ao lado do <c>environment.json</c> da tarefa. Só o que o agente declarou e o que o Spock viu passar; o código
/// e o texto da conversa nunca entram. Os commits, o PR e a atividade da pasta não ficam aqui: saem do git e do provedor a cada leitura.
/// </summary>
public sealed record AgentActivityRecord(
    string Branch, DateTimeOffset StartedAt, DateTimeOffset LastSignalAt, DateTimeOffset? FinishedAt, string Phase,
    string? Agent, string? Summary, int? PullRequestNumber, string? PullRequestUrl, IReadOnlyList<AgentMilestone> Milestones);

/// <summary>O que o git da worktree mostra, sem depender de o agente ter dito nada.</summary>
/// <param name="CommitsAhead">Commits da branch que a base da tarefa não tem. A base é a da tarefa (a branch de outra tarefa, numa tarefa empilhada), nunca a principal por suposição.</param>
public sealed record AgentWork(
    bool BranchExists, int CommitsAhead, string? Head, DateTimeOffset? LastCommitAt, int UncommittedFiles, DateTimeOffset? LastChangeAt);

/// <param name="State"><c>draft</c>, <c>open</c>, <c>merged</c>, <c>closed</c>, ou <c>declared</c> quando só o agente falou e o provedor não confirmou.</param>
/// <param name="Source"><c>provider</c> (o Spock leu) ou <c>agent</c> (o agente declarou).</param>
public sealed record AgentPullRequest(int Number, string? Url, string State, string? Base, string? Head, string Source);

/// <param name="Stacked">A base da tarefa é a branch de outra tarefa do Spock: o PR é empilhado e a base dele não é a principal.</param>
/// <param name="StallAfterMinutes">Depois de quanto tempo sem sinal o estado passa de <c>working</c> a <c>stalled</c>.</param>
public sealed record AgentActivity(
    string ProjectId, string Branch, string Status, bool EnvironmentReady, string? Agent, string? Summary,
    DateTimeOffset? StartedAt, DateTimeOffset? LastSignalAt, DateTimeOffset? FinishedAt, int StallAfterMinutes,
    string? BaseBranch, bool Stacked, AgentWork Work, AgentPullRequest? PullRequest, IReadOnlyList<AgentMilestone> Milestones,
    IReadOnlyList<string> Limitations);

/// <summary>As regras do acompanhamento, sem disco e sem git: o que cada sinal faz no registro e que estado os fatos dão.</summary>
public static class AgentActivityRules
{
    public static readonly TimeSpan StallAfter = TimeSpan.FromMinutes(20);
    public const int MaxMilestones = 20;
    public const int MaxNote = 300;
    public const int MaxAgent = 60;

    public static readonly AgentWork NoWork = new(false, 0, null, null, 0, null);

    /// <summary>Texto curto de uma linha; recusa o que parece segredo, porque o registro é lido pela tela e pelo PR.</summary>
    public static string? Clean(string? text, int max, string field)
    {
        if (text is null) return null;
        var flat = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (flat.Length == 0) return null;
        if (SecretScanner.ContainsSecret(flat))
            throw new EngineException(AgentErrors.SecretRefused, $"'{field}' parece conter um segredo: o registro do agente não leva credencial.");
        return flat.Length > max ? flat[..(max - 1)].TrimEnd() + "…" : flat;
    }

    /// <summary>
    /// O registro depois de um sinal. <c>started</c> e <c>progress</c> reabrem um trabalho já encerrado (o agente voltou a trabalhar na tarefa); o sinal de vida
    /// (<paramref name="source"/> = mcp, sem nota) só renova o relógio de quem ainda trabalha e nunca reabre nem escreve marco.
    /// </summary>
    public static AgentActivityRecord Apply(
        AgentActivityRecord? current, string branch, string phase, string source, string? note, string? agent, int? prNumber, string? prUrl, DateTimeOffset now)
    {
        var heartbeat = source == AgentSignalSources.Mcp && phase == AgentPhases.Progress && note is null;
        if (current is null)
        {
            var first = heartbeat ? AgentPhases.Started : phase;
            return Finish(new AgentActivityRecord(branch, now, now, null, AgentPhases.Progress, agent, null, null, null, []), first, source, heartbeat ? "Primeira chamada às ferramentas do Spock na pasta da tarefa." : note, now, agent, prNumber, prUrl);
        }
        if (heartbeat)
            return AgentPhases.IsFinal(current.Phase) ? current : current with { LastSignalAt = now, Agent = current.Agent ?? agent };
        return Finish(current, phase, source, note, now, agent, prNumber, prUrl);
    }

    private static AgentActivityRecord Finish(
        AgentActivityRecord record, string phase, string source, string? note, DateTimeOffset now, string? agent, int? prNumber, string? prUrl)
    {
        var final = AgentPhases.IsFinal(phase);
        var reopened = !final && AgentPhases.IsFinal(record.Phase);
        var milestones = record.Milestones.Append(new AgentMilestone(now, phase, source, note)).TakeLast(MaxMilestones).ToList();
        return record with
        {
            StartedAt = reopened ? now : record.StartedAt,
            LastSignalAt = now,
            FinishedAt = final ? now : null,
            Phase = phase == AgentPhases.Started ? AgentPhases.Progress : phase,
            Agent = agent ?? record.Agent,
            Summary = final && note is not null ? note : record.Summary,
            PullRequestNumber = prNumber ?? record.PullRequestNumber,
            PullRequestUrl = prUrl ?? record.PullRequestUrl,
            Milestones = milestones
        };
    }

    /// <summary>O último sinal de qualquer origem: o que o agente disse, o último commit da branch e a última alteração na pasta.</summary>
    public static DateTimeOffset? LastSignal(AgentActivityRecord? record, AgentWork work)
    {
        DateTimeOffset?[] all = [record?.LastSignalAt, work.CommitsAhead > 0 ? work.LastCommitAt : null, work.UncommittedFiles > 0 ? work.LastChangeAt : null];
        return all.Where(at => at is not null).Max();
    }

    /// <summary>
    /// Um pull request da branch da tarefa é a entrega, mesmo que o agente não tenha avisado de nada. Fora isso, vale o que o agente declarou; sem registro, o que o git mostra
    /// (commits ou alterações na pasta) é trabalho, parado ou não conforme o último sinal.
    /// </summary>
    public static string StatusOf(AgentActivityRecord? record, AgentWork work, AgentPullRequest? pullRequest, DateTimeOffset now)
    {
        if (pullRequest is not null) return AgentStatuses.Completed;
        if (record?.Phase == AgentPhases.Failed) return AgentStatuses.Failed;
        if (record?.Phase == AgentPhases.Blocked) return AgentStatuses.Blocked;
        if (record?.Phase == AgentPhases.Done) return AgentStatuses.Completed;
        if (record is null && work.CommitsAhead == 0 && work.UncommittedFiles == 0) return AgentStatuses.None;
        return LastSignal(record, work) is { } last && now - last > StallAfter ? AgentStatuses.Stalled : AgentStatuses.Working;
    }
}

public static class AgentErrors
{
    public const string NoEnvironment = "AGENT_NO_ENVIRONMENT";
    public const string SecretRefused = "AGENT_SECRET_REFUSED";
    public const string NotTaskBranch = "AGENT_NOT_TASK_BRANCH";
}
