using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Repositories;

/// <summary>
/// A retenção do clone gerenciado (a cópia que o Spock baixa quando a pessoa não tem o repositório no computador). Um clone sai só
/// quando nenhum ambiente de tarefa o usa, ninguém o usa há dias, a árvore está limpa e todos os commits dele estão no servidor. Só
/// apaga o que está dentro da pasta de clones do Spock e que o Spock reconhece como projeto dele.
/// </summary>
public sealed class ManagedCloneRetention(
    WorkspaceAuthorizer workspace, GitExecutor git, WorkspaceLifecycleService lifecycle, string dataRoot, IClock clock, IAuditLog? audit = null)
{
    public async Task<(IReadOnlyList<CloneCandidate> Candidates, IReadOnlyList<CloneKept> Kept)> PlanAsync(int minIdleDays, CancellationToken ct)
    {
        var candidates = new List<CloneCandidate>();
        var kept = new List<CloneKept>();
        var reposFolder = Path.Combine(dataRoot, ManagedCloneService.Folder);
        if (!Directory.Exists(reposFolder)) return (candidates, kept);

        foreach (var folder in Directory.EnumerateDirectories(reposFolder).Order(StringComparer.Ordinal))
        {
            var id = Path.GetFileName(folder);
            var root = Path.Combine(folder, ManagedCloneService.RepositoryFolder);
            if (!Directory.Exists(root)) continue; // clone que ainda está sendo baixado ou sobra de uma baixada que falhou: não é da retenção

            var projectId = ProjectOf(root);
            var origin = await git.TextAsync(["remote", "get-url", "origin"], root, ct);
            var repository = RepositoryRemoteParser.TryParse(origin, out var remote, out _) ? remote!.FullName : null;
            if (projectId is null)
            {
                kept.Add(new(id, repository, ["não está aberto como projeto no Spock; ele não apaga o que não reconhece"]));
                continue;
            }

            var reasons = new List<string>();
            var environments = (await lifecycle.ListAsync(projectId, ct)).Count(entry => entry.State != WorkspaceStates.Gone);
            if (environments > 0) reasons.Add($"{environments} ambiente(s) de tarefa ainda usam este clone");

            var idle = WorkspaceRetention.IdleDays(LastUse(folder, root), clock.UtcNow) ?? 0;
            if (idle < minIdleDays) reasons.Add($"usado há {idle} dia(s); só sai com {minIdleDays} ou mais");

            if (reasons.Count == 0) reasons.AddRange(await RiskAsync(root, ct));
            if (reasons.Count == 0) candidates.Add(new(id, projectId, repository ?? id, idle));
            else kept.Add(new(id, repository, reasons));
        }
        return (candidates, kept);
    }

    public async Task<bool> RemoveAsync(CloneCandidate candidate, CancellationToken ct)
    {
        var folder = Path.Combine(dataRoot, ManagedCloneService.Folder, candidate.CloneId);
        var reposFolder = Path.GetFullPath(Path.Combine(dataRoot, ManagedCloneService.Folder)) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(folder);
        // O id vem de fora do motor: só apaga uma pasta que é filha direta da pasta de clones.
        if (!full.StartsWith(reposFolder, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            || Path.GetDirectoryName(full.TrimEnd(Path.DirectorySeparatorChar))?.TrimEnd(Path.DirectorySeparatorChar) != reposFolder.TrimEnd(Path.DirectorySeparatorChar))
            return false;

        // O estado pode ter mudado entre o plano e agora: reavalia o risco com o que está no disco neste momento.
        var root = Path.Combine(full, ManagedCloneService.RepositoryFolder);
        if (Directory.Exists(root) && (await RiskAsync(root, ct)).Count > 0) return false;
        if (!DirectoryCleaner.TryDelete(full)) return false;

        workspace.Forget(candidate.ProjectId);
        try
        {
            audit?.Record(AuditActions.RepositoryCloneRemoved, new JsonObject { ["cloneId"] = candidate.CloneId, ["repository"] = candidate.Repository });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return true;
    }

    private string? ProjectOf(string root)
    {
        foreach (var project in workspace.Projects())
            if (workspace.TryGetRoot(project.ProjectId, out var projectRoot)
                && string.Equals(Path.GetFullPath(projectRoot).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar),
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                return project.ProjectId;
        return null;
    }

    // Último uso: a baixada ou a última busca de base (o git grava FETCH_HEAD a cada fetch), a que for mais recente.
    private static DateTimeOffset? LastUse(string folder, string root)
    {
        DateTimeOffset? last = null;
        try
        {
            var record = Path.Combine(folder, "clone.json");
            if (File.Exists(record) && JsonNode.Parse(File.ReadAllText(record)) is JsonObject json && DateTimeOffset.TryParse(json["clonedAt"]?.GetValue<string>(), out var cloned))
                last = cloned;
            var fetched = Path.Combine(root, ".git", "FETCH_HEAD");
            if (File.Exists(fetched) && new DateTimeOffset(File.GetLastWriteTimeUtc(fetched), TimeSpan.Zero) is var time && (last is null || time > last)) last = time;
            last ??= new DateTimeOffset(Directory.GetCreationTimeUtc(folder), TimeSpan.Zero);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {
        }
        return last;
    }

    private async Task<List<string>> RiskAsync(string root, CancellationToken ct)
    {
        var reasons = new List<string>();
        var status = await git.RunAsync(["status", "--porcelain", "--untracked-files=all"], root, ct);
        if (status.ExitCode != 0) reasons.Add("não consegui ler o estado do clone");
        else if (status.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length > 0) reasons.Add("o clone tem alterações não commitadas");

        var unpublished = await git.TextAsync(["rev-list", "--count", "--branches", "--not", "--remotes"], root, ct);
        if (int.TryParse(unpublished, out var count) && count > 0) reasons.Add($"{count} commit(s) do clone ainda não foram enviados ao servidor");

        var worktrees = await git.RunAsync(["worktree", "list", "--porcelain"], root, ct);
        if (worktrees.StandardOutput.Split('\n').Count(line => line.StartsWith("worktree ", StringComparison.Ordinal)) > 1)
            reasons.Add("há outras pastas de trabalho ligadas a este clone");
        return reasons;
    }
}
