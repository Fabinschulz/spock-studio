using System.Text;
using Mariliz.Application.Harness;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Readiness;

/// <summary>O que a prontidão guarda fora das rodadas: onde a spec está e o que já foi dito ao ticket. É só estado, nunca histórico: se faltar, nada se perde.</summary>
public sealed record ReadinessCommentRecord(int Round, string Hash, string State, DateTimeOffset At, string? Reason);

public sealed record ReadinessRecord(ReadinessSpecState? Spec, IReadOnlyList<ReadinessCommentRecord> Comments)
{
    public static readonly ReadinessRecord Empty = new(null, []);
}

public interface IReadinessRecordStore
{
    ReadinessRecord Read(string projectId, string taskKey);

    /// <summary>Lê, muda e grava numa trava só.</summary>
    void Update(string projectId, string taskKey, Func<ReadinessRecord, ReadinessRecord> change);
}

/// <summary>Quem sabe onde fica a pasta da tarefa (a worktree do ambiente), se o ambiente já existe.</summary>
public interface IReadinessSpecTarget
{
    string? WorktreeOf(string projectId, string taskKey);
}

/// <summary>Grava a prontidão da tarefa na spec dela, na branch, quando o ambiente existe. Chamado depois de cada rodada e quando o ambiente passa a existir.</summary>
public interface IReadinessSpecSync
{
    Task SyncAsync(string projectId, string taskKey, CancellationToken ct);
}

/// <summary>
/// A spec da tarefa no repositório: <c>&lt;pasta de estado do Harness&gt;/tasks/&lt;CHAVE&gt;/prontidao/</c> na worktree da tarefa, uma rodada por arquivo, num commit só delas. Só existe depois que
/// o ambiente da tarefa existe; antes disso o registro compartilhado é o comentário no ticket e o histórico fica no cache local. Nada vai à spec com segredo ou caminho
/// desta máquina, e o commit só mexe nos arquivos da spec, na branch que o Spock criou.
/// </summary>
public sealed class ReadinessSpecService(IProjectFilesFactory files, GitExecutor git, IReadinessSpecTarget target, IReadinessRecordStore records, IClock clock)
{
    private const string FallbackName = "Spock Studio";
    private static readonly TimeSpan CommitTimeout = TimeSpan.FromMinutes(1);

    /// <summary>As rodadas que a spec da tarefa já traz (nenhuma sem ambiente). Arquivo ilegível ou de outra tarefa é ignorado.</summary>
    public IReadOnlyList<ReadinessRound> Rounds(string projectId, string taskKey)
    {
        if (OpenWorktree(projectId, taskKey) is not { } worktree) return [];
        var rounds = new List<ReadinessRound>();
        // Lê a pasta de qualquer nome do Harness: o mesmo hash em dois lugares vale uma rodada só, e quem grava é sempre o nome que o projeto usa.
        foreach (var path in HarnessNaming.All.SelectMany(naming => worktree.Files.EnumerateFiles(ReadinessSpecPaths.Folder(naming, taskKey), 1)))
        {
            if (!path.EndsWith(".md", StringComparison.Ordinal) || worktree.Files.ReadText(path) is not { } content) continue;
            if (ReadinessSpecFile.TryParse(content) is { } round && round.ProjectId == projectId && string.Equals(round.TaskKey, taskKey, StringComparison.OrdinalIgnoreCase)
                && path.EndsWith($"r{round.Round:D4}-{round.Hash[..8]}.md", StringComparison.Ordinal))
                rounds.Add(round);
        }
        return rounds;
    }

    /// <summary>Grava na spec as rodadas que ainda não estão lá e commita. Devolve onde ficou; nunca lança por causa do disco ou do git.</summary>
    public async Task<ReadinessSpecState> SyncAsync(string projectId, string taskKey, IReadOnlyList<ReadinessRound> rounds, CancellationToken ct)
    {
        var key = taskKey.ToUpperInvariant();
        if (OpenWorktree(projectId, key) is not { } worktree)
            return Remember(projectId, key, new(ReadinessSpecStates.Pending, null, 0, null,
                "O ambiente da tarefa ainda não existe. O histórico fica nesta máquina e no ticket; ele vai para a spec quando o ambiente for criado.", clock.UtcNow));

        var naming = worktree.Files.Naming();
        var folder = ReadinessSpecPaths.Folder(naming, key);
        try
        {
            var written = new List<string>();
            foreach (var round in rounds.Where(round => round.Trigger != ReadinessTriggers.Merge))
            {
                var path = ReadinessSpecPaths.FileOf(naming, round);
                if (worktree.Files.FileExists(path)) continue;
                var content = ReadinessSpecFile.Render(round);
                if (IntelligencePolicy.UnsafeReason(content) is { } unsafeReason)
                    return Remember(projectId, key, new(ReadinessSpecStates.Refused, folder, CountIn(worktree, naming, key), null,
                        $"Não gravei a rodada {round.Round} na spec: {unsafeReason}. Remova esse trecho de onde ele veio (ticket ou resposta) e reavalie a tarefa.", clock.UtcNow));
                worktree.Files.WriteAtomic(path, new UTF8Encoding(false).GetBytes(content), WriteScope.TaskSpec);
                written.Add(path);
            }

            var (commit, error) = await CommitAsync(worktree.Path, folder, key, ct);
            var count = CountIn(worktree, naming, key);
            if (error is not null)
                return Remember(projectId, key, new(ReadinessSpecStates.Uncommitted, folder, count, null,
                    $"A spec foi gravada na pasta da tarefa, mas o commit não saiu ({error}). Commite a pasta {folder} junto com o código da tarefa.", clock.UtcNow));
            var existing = records.Read(projectId, key).Spec;
            return Remember(projectId, key, new(ReadinessSpecStates.Recorded, folder, count, commit ?? existing?.Commit, null, clock.UtcNow));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Remember(projectId, key, new(ReadinessSpecStates.Failed, folder, 0, null, $"Não consegui gravar a spec da tarefa: {ex.Message}", clock.UtcNow));
        }
    }

    private static int CountIn((IProjectFiles Files, string Path) worktree, HarnessNaming naming, string key) => worktree.Files.EnumerateFiles(ReadinessSpecPaths.Folder(naming, key), 1).Count(path => path.EndsWith(".md", StringComparison.Ordinal));

    private ReadinessSpecState Remember(string projectId, string key, ReadinessSpecState state)
    {
        records.Update(projectId, key, record => record with { Spec = state });
        return state;
    }

    private (IProjectFiles Files, string Path)? OpenWorktree(string projectId, string taskKey)
    {
        var path = target.WorktreeOf(projectId, taskKey);
        if (path is null || !Directory.Exists(path)) return null;
        try
        {
            return (files.Open(path), path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    // Só os arquivos da spec desta tarefa, mesmo que o agente já tenha outras coisas preparadas no índice.
    private async Task<(string? Sha, string? Error)> CommitAsync(string worktree, string folder, string key, CancellationToken ct)
    {
        var added = await git.RunAsync(["--literal-pathspecs", "add", "--", folder], worktree, ct, CommitTimeout);
        if (added.ExitCode != 0) return (null, FirstLine(added.StandardError));
        if ((await git.RunAsync(["diff", "--cached", "--quiet", "--", folder], worktree, ct)).ExitCode == 0) return (null, null);

        List<string> identity = [];
        if (await git.TextAsync(["config", "user.name"], worktree, ct) is null) identity.AddRange(["-c", $"user.name={FallbackName}"]);
        if (await git.TextAsync(["config", "user.email"], worktree, ct) is null) identity.AddRange(["-c", $"user.email={HarnessCarryService.FallbackEmail}"]);

        var message = $"chore(spock): registra a prontidão da tarefa {key}\n\n"
            + "Perguntas, respostas e dispensas da tarefa impedida, na spec da própria tarefa. Não tem código: revise à parte.\n";
        var commit = await git.RunAsync([.. identity, "-c", "commit.gpgsign=false", "commit", "-q", "--no-verify", "-m", message, "--only", "--", folder], worktree, ct, CommitTimeout);
        if (commit.ExitCode != 0) return (null, FirstLine(commit.StandardError));
        return (await git.TextAsync(["rev-parse", "HEAD"], worktree, ct), null);
    }

    private static string FirstLine(string error) =>
        error.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) is { } line ? (line.Length > 200 ? line[..200] : line) : "falha desconhecida";
}

/// <summary>
/// As rodadas de uma tarefa vistas de dois lugares: o cache local (o que a barreira precisa, sem rede e sem ambiente) e a spec da tarefa na branch (o histórico
/// compartilhado). A leitura junta os dois sem repetir rodada, e duas rodadas de mesmo número e conteúdo diferente viram uma só (<see cref="ReadinessMerge"/>).
/// Gravar é só no cache; quem leva à spec é <see cref="ReadinessSpecService"/>, e só depois disso o cache perde as rodadas antigas.
/// </summary>
public sealed class SpecBackedReadinessStore(IReadinessStore local, ReadinessSpecService spec) : IReadinessStore
{
    public T Locked<T>(string projectId, Func<T> action) => local.Locked(projectId, action);

    public IReadOnlyList<ReadinessRound> Rounds(string projectId, string taskKey)
    {
        var all = local.Rounds(projectId, taskKey).Concat(spec.Rounds(projectId, taskKey))
            .GroupBy(round => round.Hash, StringComparer.Ordinal).Select(group => group.First()).ToList();
        return [.. all.GroupBy(round => round.Round).OrderBy(group => group.Key).Select(group => group.Count() == 1 ? group.First() : ReadinessMerge.Merge([.. group]))];
    }

    public void Save(ReadinessRound round) => local.Save(round);

    public void Compact(string projectId, string taskKey) => local.Compact(projectId, taskKey);
}
