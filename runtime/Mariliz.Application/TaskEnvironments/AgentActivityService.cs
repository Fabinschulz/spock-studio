using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Repositories;

namespace Mariliz.Application.TaskEnvironments;

/// <summary>Procura o pull request da branch da tarefa no provedor que o projeto já tem ligado; nulo quando não há ou quando o provedor não responde.</summary>
public delegate Task<AgentPullRequest?> AgentPullRequestFinder(string projectId, string branch, CancellationToken ct);

/// <summary>
/// O acompanhamento do agente que trabalha na tarefa, seja qual for: Claude Code, IDE, Cursor, Codex, um script. O Spock não vê o agente, mas vê o que ele
/// deixa: as chamadas às ferramentas do Spock na pasta da tarefa, o aviso explícito (<c>spock_task_progress</c>), os commits da branch, as alterações na pasta e
/// o pull request. Tudo isso vira um estado só (<see cref="AgentStatuses"/>), lido a cada pedido da tela e guardado em <c>agent-run.json</c> ao lado do
/// <c>environment.json</c>. Só quem tem ambiente isolado é acompanhado: sem worktree do Spock não há pasta onde guardar nem onde ler.
/// </summary>
public sealed class AgentActivityService(
    TaskEnvironmentService environments, IProcessRunner runner, IFileSystem fs, string dataRoot, IClock clock, AgentPullRequestFinder? pullRequests = null)
{
    public const string RecordFile = "agent-run.json";
    private const int MaxChangedFiles = 300;
    private static readonly TimeSpan GitTimeout = TimeSpan.FromSeconds(20);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly ConcurrentDictionary<string, object> Locks = new(StringComparer.OrdinalIgnoreCase);
    private readonly GitExecutor _git = GitExecutor.ForReading(runner);

    private string RecordPath(string projectId, string branch) => Path.Combine(TaskEnvironmentService.EnvironmentFolder(dataRoot, projectId, branch), RecordFile);

    /// <summary>
    /// Quem está na pasta de um ambiente de tarefa (a worktree dentro de <c>tasks/&lt;nome&gt;/worktree</c>): o projeto e a branch que o <c>environment.json</c> guardou.
    /// Nulo fora de um ambiente do Spock ou em registro antigo, sem projeto gravado: o agente então informa a branch.
    /// </summary>
    public (string ProjectId, string Branch)? EnvironmentOf(string directory)
    {
        string full;
        try
        {
            full = Path.GetFullPath(directory);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        var tasks = Path.GetFullPath(Path.Combine(dataRoot, TaskEnvironmentService.Folder));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        for (var folder = new DirectoryInfo(full); folder?.Parent is { } parent; folder = parent)
        {
            if (!string.Equals(Path.TrimEndingDirectorySeparator(parent.FullName), Path.TrimEndingDirectorySeparator(tasks), comparison)) continue;
            return TaskEnvironmentService.ReadRecord(fs, Path.Combine(folder.FullName, "environment.json")) is { ProjectId: { } project, Branch: var branch } ? (project, branch) : null;
        }
        return null;
    }

    /// <summary>Guarda um sinal do agente. Falha com <see cref="AgentErrors.NoEnvironment"/> quando a tarefa não tem ambiente preparado.</summary>
    public AgentActivityRecord Record(
        string projectId, string branch, string phase, string source, string? note, string? agent = null, int? prNumber = null, string? prUrl = null)
    {
        if (!AgentPhases.All.Contains(phase, StringComparer.Ordinal))
            throw new EngineException(ProtocolErrorCodes.InvalidParams, $"'phase' precisa ser um destes: {string.Join(", ", AgentPhases.All)}.");
        if (!TaskEnvironmentService.IsTaskBranch(branch))
            throw new EngineException(AgentErrors.NotTaskBranch, $"A branch '{branch}' não é de uma tarefa do Spock ({TaskEnvironmentService.BranchFormat}).");
        if (environments.RecordOf(projectId, branch) is null)
            throw new EngineException(AgentErrors.NoEnvironment, "Esta tarefa não tem ambiente isolado preparado pelo Spock: não há onde guardar o andamento do agente.");

        var cleanNote = AgentActivityRules.Clean(note, AgentActivityRules.MaxNote, "note");
        var cleanAgent = AgentActivityRules.Clean(agent, AgentActivityRules.MaxAgent, "agent");
        var cleanUrl = AgentActivityRules.Clean(prUrl, 300, "prUrl");
        if (cleanUrl is not null && !(Uri.TryCreate(cleanUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps))
            throw new EngineException(ProtocolErrorCodes.InvalidParams, "'prUrl' precisa ser um endereço https.");

        var path = RecordPath(projectId, branch);
        lock (Locks.GetOrAdd(path, _ => new object()))
        {
            var next = AgentActivityRules.Apply(ReadRecord(path), branch, phase, source, cleanNote, cleanAgent, prNumber, cleanUrl, clock.UtcNow);
            fs.WriteTextAtomic(path, JsonSerializer.Serialize(next, Json));
            return next;
        }
    }

    public AgentActivityRecord? RecordOf(string projectId, string branch) => ReadRecord(RecordPath(projectId, branch));

    private AgentActivityRecord? ReadRecord(string path)
    {
        try
        {
            return fs.FileExists(path) ? JsonSerializer.Deserialize<AgentActivityRecord>(fs.ReadAllText(path), Json) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public async Task<AgentActivity> ReadAsync(string projectId, string branch, CancellationToken ct)
    {
        var environment = await environments.StatusAsync(projectId, branch, ct);
        var env = environments.RecordOf(projectId, branch);
        var record = RecordOf(projectId, branch);
        var limitations = new List<string>();

        var ready = environment is { State: "ready", WorktreePath: not null };
        var work = AgentActivityRules.NoWork;
        if (ready) work = await ReadWorkAsync(environment.WorktreePath!, branch, env, limitations, ct);
        else limitations.Add("O ambiente isolado da tarefa não está pronto: o Spock só vê o que o agente avisou.");

        var pr = await PullRequestAsync(projectId, branch, record, limitations, ct);
        var now = clock.UtcNow;
        var status = AgentActivityRules.StatusOf(record, work, pr, now);
        var baseBranch = env?.BaseBranch;
        limitations.Add("O Spock não vê o agente por dentro: um estado \"em andamento\" é o último sinal que ele deixou (aviso, ferramenta do Spock, commit ou alteração na pasta), não prova de que o agente ainda roda.");

        return new AgentActivity(
            projectId, branch, status, ready, record?.Agent, record?.Summary,
            record?.StartedAt, AgentActivityRules.LastSignal(record, work), record?.FinishedAt, (int)AgentActivityRules.StallAfter.TotalMinutes,
            baseBranch, baseBranch is not null && TaskEnvironmentService.IsTaskBranch(baseBranch), work, pr, record?.Milestones ?? [], limitations);
    }

    // Só comandos de leitura. A base é a que a tarefa guardou ao nascer (o commit de onde a branch foi cortada), para a conta valer também numa tarefa empilhada
    // sobre a branch de outra: contra a principal, os commits da outra tarefa entrariam na conta desta.
    private async Task<AgentWork> ReadWorkAsync(string worktree, string branch, TaskEnvironmentRecord? env, List<string> limitations, CancellationToken ct)
    {
        var exists = (await _git.RunAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", $"refs/heads/{branch}"], worktree, ct, GitTimeout)).ExitCode == 0;
        if (!exists) return AgentActivityRules.NoWork;

        var baseRef = env?.BaseCommit ?? (env?.Base is { } declared && declared != $"refs/heads/{branch}" ? declared : null);
        var ahead = 0;
        if (baseRef is not null && GitChangeReader.IsSafeRef(baseRef))
        {
            var counted = await _git.RunAsync(["rev-list", "--count", $"{baseRef}..refs/heads/{branch}"], worktree, ct, GitTimeout);
            if (counted.ExitCode == 0 && int.TryParse(counted.StandardOutput.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number)) ahead = number;
            else limitations.Add("Não consegui contar os commits da branch contra a base da tarefa.");
        }
        else
        {
            limitations.Add("O ambiente não guardou a base da tarefa: os commits da branch não foram contados.");
        }

        string? head = null;
        DateTimeOffset? lastCommit = null;
        if (ahead > 0)
        {
            var last = await _git.RunAsync(["log", "-1", "--format=%H%x09%ct", $"refs/heads/{branch}"], worktree, ct, GitTimeout);
            var parts = last.ExitCode == 0 ? last.StandardOutput.Trim().Split('\t') : [];
            if (parts.Length == 2)
            {
                head = parts[0].Length >= 12 ? parts[0][..12] : parts[0];
                if (long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)) lastCommit = DateTimeOffset.FromUnixTimeSeconds(seconds);
            }
        }

        var (changed, lastChange) = await ReadPendingAsync(worktree, ct);
        return new AgentWork(true, ahead, head, lastCommit, changed, lastChange);
    }

    // As alterações ainda não commitadas e a hora da mais recente: é o que mostra um agente que edita sem commitar.
    private async Task<(int Count, DateTimeOffset? Last)> ReadPendingAsync(string worktree, CancellationToken ct)
    {
        var status = await _git.RunAsync(["status", "--porcelain=v1", "-z", "--untracked-files=normal"], worktree, ct, GitTimeout);
        if (status.ExitCode != 0) return (0, null);

        var entries = status.StandardOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var count = 0;
        DateTimeOffset? last = null;
        for (var index = 0; index < entries.Length; index++)
        {
            var entry = entries[index];
            if (entry.Length < 4) continue;
            count++;
            // Renomear e copiar trazem o caminho de origem na entrada seguinte.
            if (entry[0] is 'R' or 'C' || entry[1] is 'R' or 'C') index++;
            if (count > MaxChangedFiles) continue;
            var file = Path.Combine(worktree, entry[3..].Replace('/', Path.DirectorySeparatorChar));
            if (!fs.FileExists(file)) continue;
            var at = fs.LastWriteUtc(file);
            if (last is null || at > last) last = at;
        }
        return (count, last);
    }

    private async Task<AgentPullRequest?> PullRequestAsync(string projectId, string branch, AgentActivityRecord? record, List<string> limitations, CancellationToken ct)
    {
        if (pullRequests is not null)
        {
            try
            {
                if (await pullRequests(projectId, branch, ct) is { } found) return found;
            }
            catch (Exception ex) when (ex is EngineException or HttpRequestException or TimeoutException)
            {
                limitations.Add("Não consegui perguntar ao provedor se a branch já tem pull request agora.");
            }
        }
        return record?.PullRequestNumber is { } number ? new AgentPullRequest(number, record.PullRequestUrl, "declared", null, branch, "agent") : null;
    }
}
