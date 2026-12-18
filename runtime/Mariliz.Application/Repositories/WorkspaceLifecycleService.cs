using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Repositories;

public static class WorkspaceStates
{
    /// <summary>A worktree existe e o git a conhece.</summary>
    public const string Ready = "ready";
    /// <summary>O registro existe, mas a pasta de trabalho não (apagada à mão ou descartada).</summary>
    public const string Gone = "gone";
    /// <summary>Registro de uma versão antiga do Spock, sem o projeto: não dá para avaliar com segurança.</summary>
    public const string Legacy = "legacy";
}

/// <param name="Safe">Descartar não perde nada: árvore limpa e todos os commits já estão em algum branch remoto.</param>
/// <param name="Reasons">O que se perderia, em palavras da pessoa. Vazio quando <paramref name="Safe"/>.</param>
public sealed record DiscardAssessment(bool Safe, IReadOnlyList<string> Reasons);

public sealed record WorkspaceEntry(
    string WorkspaceId, string? ProjectId, string Branch, string? BaseBranch, string? BaseCommit, string? Kind, string? RepositoryUrl,
    DateTimeOffset? PreparedAt, string State, DiscardAssessment Assessment, DateTimeOffset? LastActivityAt = null);

public static class DiscardReasons
{
    public const string Manual = "manual";
    /// <summary>Limpeza em lote pedida pela pessoa, só do que passou da idade e é seguro.</summary>
    public const string Retention = "retention";
    /// <summary>Limpeza automática (ligada pela pessoa): a mesma política da retenção, disparada pelo app uma vez por dia.</summary>
    public const string AutoRetention = "auto-retention";
}

public sealed record DiscardResult(string WorkspaceId, string Branch, bool Discarded, string EvidenceFolder);

/// <summary>
/// O ciclo de vida depois da preparação: listar os ambientes que o Spock criou, dizer com verdade se descartar um perde trabalho, e
/// descartar só o que é seguro. Nada é apagado por conta própria (quem decide é a pessoa, um ambiente por vez) e nada que tenha
/// alteração não commitada ou commit não publicado é apagado. O registro e o pedido ficam como evidência depois do descarte.
/// </summary>
public sealed class WorkspaceLifecycleService(WorkspaceAuthorizer workspace, GitExecutor git, IFileSystem fs, string dataRoot, IClock clock, IAuditLog? audit = null)
{
    private const string EvidenceFile = "descartado.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<WorkspaceEntry>> ListAsync(string? projectId, CancellationToken ct)
    {
        var tasksFolder = Path.Combine(dataRoot, TaskEnvironmentService.Folder);
        if (!fs.DirectoryExists(tasksFolder)) return [];

        var entries = new List<WorkspaceEntry>();
        foreach (var folder in fs.EnumerateDirectories(tasksFolder).Order(StringComparer.Ordinal))
        {
            var record = TaskEnvironmentService.ReadRecord(fs, Path.Combine(folder, "environment.json"));
            if (record is null || (projectId is not null && record.ProjectId != projectId)) continue;
            entries.Add(await EntryAsync(folder, record, ct));
        }
        return entries;
    }

    public async Task<DiscardAssessment> AssessAsync(string projectId, string branch, CancellationToken ct)
    {
        var (folder, record) = Find(projectId, branch);
        return (await EntryAsync(folder, record, ct)).Assessment;
    }

    public async Task<DiscardResult> DiscardAsync(string projectId, string branch, CancellationToken ct, string reason = DiscardReasons.Manual)
    {
        var (folder, record) = Find(projectId, branch);
        var entry = await EntryAsync(folder, record, ct);
        if (!entry.Assessment.Safe)
            throw new EngineException(RepositoryErrorCodes.WorkspaceUnsafe,
                "Este ambiente ainda tem trabalho que se perderia, então o Spock não o descartou: " + string.Join("; ", entry.Assessment.Reasons) + ".");

        var root = workspace.RequireRoot(projectId);
        var worktree = Path.Combine(folder, "worktree");
        var head = fs.DirectoryExists(worktree) ? await git.TextAsync(["rev-parse", "HEAD"], worktree, ct) : null;
        var evidence = Path.Combine(folder, EvidenceFile);

        // A evidência vem antes: se a remoção falhar no meio, o que existia está descrito.
        fs.WriteTextAtomic(evidence, JsonSerializer.Serialize(new { record.Branch, record.BaseBranch, record.BaseCommit, head, DiscardedAt = clock.UtcNow, Reason = reason }, Json));

        if (fs.DirectoryExists(worktree))
        {
            // O git não remove, sem --force, uma worktree com submódulos baixados (nem depois do deinit: sobra a pasta dos repositórios deles
            // dentro da área do próprio git). A avaliação já provou que não há nada a perder neles; aqui sai o registro e essa pasta.
            if (!await ReleaseSubmodulesAsync(worktree, ct))
            {
                fs.DeleteFile(evidence);
                throw new EngineException(RepositoryErrorCodes.DiscardFailed,
                    "Não consegui soltar os submódulos deste ambiente, então nada foi apagado. Feche o que usa a pasta e tente de novo.");
            }

            // Sem --force: o git recusa sozinho se a pasta tiver algo que a avaliação não viu.
            var removed = await git.RunAsync(["worktree", "remove", worktree], root, ct, TimeSpan.FromMinutes(2));
            if (removed.ExitCode != 0 || fs.DirectoryExists(worktree))
            {
                fs.DeleteFile(evidence);
                throw new EngineException(RepositoryErrorCodes.DiscardFailed,
                    "Não consegui remover a pasta do ambiente (ela pode estar aberta em outro programa). Nada foi apagado além do que o git já tinha removido; feche o que a usa e tente de novo.");
            }
        }
        await git.RunAsync(["worktree", "prune"], root, ct);

        // A avaliação garantiu que os commits da branch já estão no servidor (ou que não há nenhum); apagar a referência local não perde nada.
        // Só a branch que o Spock criou: uma que a pessoa já tinha (o ambiente a reaproveitou) continua sendo dela. Registros antigos não
        // dizem quem criou; neles só o prefixo spock/ prova que foi o Spock.
        var createdBySpock = record.BranchCreated ?? record.Branch.StartsWith(TaskEnvironmentService.BranchPrefix, StringComparison.Ordinal);
        if (createdBySpock && await git.SucceedsAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", $"refs/heads/{branch}"], root, ct))
        {
            var deleted = await git.RunAsync(["branch", "-D", "--", branch], root, ct);
            if (deleted.ExitCode != 0)
                throw new EngineException(RepositoryErrorCodes.DiscardFailed, "A pasta do ambiente foi removida, mas não consegui apagar a branch local. Apague-a com 'git branch -D' se quiser.");
        }

        try
        {
            audit?.Record(AuditActions.WorkspaceDiscarded, new JsonObject { ["projectId"] = projectId, ["workspaceId"] = Path.GetFileName(folder), ["branch"] = branch });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return new DiscardResult(Path.GetFileName(folder), branch, true, folder);
    }

    // A pasta onde o git guarda os repositórios dos submódulos desta worktree, se algum foi baixado.
    private async Task<string?> SubmodulesDirectoryAsync(string worktree, CancellationToken ct)
    {
        if (await git.TextAsync(["rev-parse", "--absolute-git-dir"], worktree, ct) is not { } gitDir) return null;
        // Só a área de uma worktree adicional (<repo>/.git/worktrees/<id>): nunca a de outro lugar.
        if (!string.Equals(Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(gitDir))), "worktrees", StringComparison.Ordinal)) return null;
        var modules = Path.Combine(gitDir, "modules");
        return fs.DirectoryExists(modules) ? modules : null;
    }

    private async Task<bool> ReleaseSubmodulesAsync(string worktree, CancellationToken ct)
    {
        if (await SubmodulesDirectoryAsync(worktree, ct) is not { } modules) return true;
        // Sem --force: o git recusa se algum submódulo tiver alteração.
        var deinit = await git.RunAsync(["submodule", "deinit", "--all"], worktree, ct, TimeSpan.FromMinutes(2));
        if (deinit.ExitCode != 0) return false;
        fs.TryDeleteDirectory(modules);
        return !fs.DirectoryExists(modules);
    }

    private (string Folder, TaskEnvironmentRecord Record) Find(string projectId, string branch)
    {
        if (!TaskEnvironmentService.IsTaskBranch(branch)) throw new ParamException($"A branch da tarefa precisa ter o formato {TaskEnvironmentService.BranchFormat}.");
        workspace.RequireRoot(projectId);
        var folder = TaskEnvironmentService.EnvironmentFolder(dataRoot, projectId, branch);
        return TaskEnvironmentService.ReadRecord(fs, Path.Combine(folder, "environment.json")) is { } record && record.ProjectId == projectId
            ? (folder, record)
            : throw new EngineException(RepositoryErrorCodes.WorkspaceUnknown, "Não há ambiente registrado para esta tarefa.");
    }

    private async Task<WorkspaceEntry> EntryAsync(string folder, TaskEnvironmentRecord record, CancellationToken ct)
    {
        var id = Path.GetFileName(folder);
        var worktree = Path.Combine(folder, "worktree");
        if (record.ProjectId is null || !workspace.TryGetRoot(record.ProjectId, out var root))
        {
            var reason = record.ProjectId is null ? "O registro é de uma versão antiga do Spock e não diz de qual projeto é." : "O projeto deste ambiente não está mais aberto no Spock.";
            return Entry(id, record, WorkspaceStates.Legacy, new DiscardAssessment(false, [reason]));
        }

        var reasons = new List<string>();
        var exists = fs.DirectoryExists(worktree);
        if (exists)
        {
            var status = await git.RunAsync(["status", "--porcelain", "--untracked-files=all"], worktree, ct);
            var changed = status.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
            if (status.ExitCode != 0) reasons.Add("não consegui ler o estado da pasta de trabalho");
            else if (changed > 0) reasons.Add($"{changed} arquivo(s) com alterações não commitadas");

            // O status acima já mostra submódulo mexido ou em outro commit; falta o que só existe dentro deles: commits que ninguém enviou.
            if (await SubmodulesDirectoryAsync(worktree, ct) is not null)
            {
                var inside = await git.RunAsync(["submodule", "foreach", "--quiet", "--recursive", "git rev-list --count HEAD --branches --not --remotes"], worktree, ct, TimeSpan.FromMinutes(2));
                var counts = inside.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => int.TryParse(line.Trim(), out var n) ? n : -1).ToList();
                if (inside.ExitCode != 0 || counts.Contains(-1)) reasons.Add("não consegui conferir os submódulos");
                else if (counts.Sum() is var lost and > 0) reasons.Add($"{lost} commit(s) em submódulo(s) que ainda não foram enviados ao servidor");
            }
        }

        // Commits que existem só neste computador: alcançáveis pela branch e por nenhuma referência remota. O que já era da base quando a
        // tarefa começou não é trabalho da tarefa (num repositório sem remoto, é o histórico inteiro).
        List<string> counting = ["rev-list", "--count", .. GitIgnore.GitIgnoreTaskService.ExcludeFromWork, $"refs/heads/{record.Branch}", "--not", "--remotes"];
        if (record.BaseCommit is { } baseCommit && System.Text.RegularExpressions.Regex.IsMatch(baseCommit, "^[0-9a-f]{40,64}$")) counting.Add(baseCommit);
        var unpublished = await git.TextAsync(counting, root, ct);
        if (int.TryParse(unpublished, out var count) && count > 0) reasons.Add($"{count} commit(s) que ainda não foram enviados ao servidor");

        // O trabalho mais recente: um ambiente preparado há meses e mexido ontem não está abandonado.
        // Só commits da própria tarefa: o que veio da base não é mexida nela.
        var lastCommit = record.BaseCommit is { } started && System.Text.RegularExpressions.Regex.IsMatch(started, "^[0-9a-f]{40,64}$")
            ? await git.TextAsync(["log", "-1", "--format=%cI", .. GitIgnore.GitIgnoreTaskService.ExcludeFromWork, $"refs/heads/{record.Branch}", "--not", started], root, ct)
            : null;
        DateTimeOffset? prepared = record.PreparedAt == default ? null : record.PreparedAt;
        var activity = DateTimeOffset.TryParse(lastCommit, out var committed) && (prepared is null || committed > prepared) ? committed : prepared;
        return Entry(id, record, exists ? WorkspaceStates.Ready : WorkspaceStates.Gone, new DiscardAssessment(reasons.Count == 0, reasons), activity);
    }

    private static WorkspaceEntry Entry(string id, TaskEnvironmentRecord record, string state, DiscardAssessment assessment, DateTimeOffset? lastActivity = null) =>
        new(id, record.ProjectId, record.Branch, record.BaseBranch, record.BaseCommit, record.Kind, record.RepositoryUrl, record.PreparedAt, state, assessment, lastActivity);
}
