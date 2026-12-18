using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.GitIgnore;

/// <param name="PlanId">O id que o apply confere; vazio quando não há o que gravar.</param>
/// <param name="Change">A diferença do .gitignore da raiz, como a pessoa vai aprová-la; nula quando o estado é "ok" ou "blocked".</param>
/// <param name="Tracked">O que já está versionado e devia ser ignorado (pastas inteiras viram uma linha).</param>
/// <param name="TrackedRead">Falso quando o git não respondeu (não é repositório, sem git): a lista vazia não prova nada.</param>
/// <param name="RemoveCommand">Tira do índice sem apagar do disco. O Spock não o roda: remover do versionamento é decisão da pessoa.</param>
public sealed record GitIgnorePlan(
    string PlanId,
    string Path,
    string State,
    string Message,
    IReadOnlyList<GitIgnoreStack> Stacks,
    IReadOnlyList<string> Added,
    ReviewedChange? Change,
    IReadOnlyList<GitIgnoreTracked> Tracked,
    bool TrackedRead,
    string? RemoveCommand);

// Achar é só leitura. Gravar segue o caminho do plano revisado (id do plano, cópia, diário, reversão), como a correção de segurança:
// o .gitignore é arquivo da pessoa e nunca muda sem que ela tenha visto a diferença.
public sealed class GitIgnoreService(
    WorkspaceAuthorizer workspace,
    IProjectFilesFactory filesFactory,
    IRunStore store,
    IClock clock,
    RunTracker tracker,
    IProcessRunner runner)
{
    private const string PlanPrefix = "gi-";
    private const int MaxTracked = 40;

    public async Task<GitIgnorePlan> PlanAsync(string projectId, CancellationToken ct)
    {
        var root = workspace.RequireRoot(projectId);
        var files = filesFactory.Open(root);
        var proposal = GitIgnorePlanner.Propose(files);
        var prepared = GitIgnorePlanner.Prepare(files, proposal);
        var (tracked, read) = await TrackedAsync(root, files, ct);
        return Build(proposal, prepared, tracked, read);
    }

    public RunHandle StartApply(string projectId, string planId)
    {
        var files = filesFactory.Open(workspace.RequireRoot(projectId));
        var proposal = GitIgnorePlanner.Propose(files);
        if (GitIgnorePlanner.Prepare(files, proposal) is not { } prepared)
            throw new EngineException("NOTHING_TO_APPLY", proposal.State == GitIgnoreStates.Blocked ? proposal.Message : "O .gitignore já está completo: não há o que gravar.");
        var id = PlanIdOf(prepared.Change);
        if (id != planId) throw EngineErrors.StalePlan("O projeto mudou desde a revisão. Revise as mudanças de novo antes de aprovar.");

        return new ReviewedWriteRun(tracker, store, clock).Start(projectId, RunKinds.Security, id, files, WriteScope.SecurityFix, OpSources.Security, [prepared.Write]);
    }

    internal static GitIgnorePlan Build(GitIgnoreProposal proposal, (ReviewedChange Change, ApprovedWrite Write)? prepared, IReadOnlyList<GitIgnoreTracked> tracked, bool trackedRead) =>
        new(prepared is null ? "" : PlanIdOf(prepared.Value.Change), GitIgnorePlanner.Path, proposal.State, proposal.Message, proposal.Stacks, proposal.Added,
            prepared?.Change, tracked, trackedRead,
            tracked.Count == 0 ? null : GeneratedFiles.RemoveFromIndexCommand(tracked.Select(item => item.Path)));

    private static string PlanIdOf(ReviewedChange change) => ReviewedChanges.PlanId(PlanPrefix, [change]);

    // O que o git versiona agora (não a pasta de trabalho): é ele que decide o que vai para o commit.
    private async Task<(IReadOnlyList<GitIgnoreTracked> Tracked, bool Read)> TrackedAsync(string root, IProjectFiles files, CancellationToken ct)
    {
        var listed = await GitExecutor.ForReading(runner).RunAsync(["ls-files", "-z"], root, ct);
        if (listed.NotFound || listed.TimedOut || listed.ExitCode != 0) return ([], false);
        var paths = listed.StandardOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // As pastas-irmãs que provam a stack podem estar no disco e fora do git (um projeto novo): as duas fontes valem.
        return ([.. GeneratedFiles.Find(paths, () => paths.Concat(files.EnumerateFiles("", 4))).Take(MaxTracked)], true);
    }
}
