using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;

namespace Mariliz.Application.GitIgnore;

/// <summary>
/// Garante, na pasta isolada da tarefa, que o .gitignore ignora o que as stacks do projeto geram (bin, obj, node_modules, dist, .env):
/// sem isso o primeiro <c>git add -A</c> do agente leva saída de build para o PR. Só escreve na pasta da tarefa (a original nunca é
/// tocada), só acrescenta o bloco marcado do Spock e deixa o que mudou num commit só dele, que aparece no PR e na lista de passos.
/// </summary>
public sealed class GitIgnoreTaskService(GitExecutor git, IProjectFilesFactory files)
{
    public const string CommitSubject = "chore(spock): complementa o .gitignore com o que o projeto gera";

    /// <summary>
    /// Argumentos de <c>git rev-list</c>/<c>git log</c> que deixam de fora o commit deste serviço: ele é do Spock e se refaz sozinho,
    /// então não é "trabalho que se perderia" nem atividade da pessoa na tarefa.
    /// </summary>
    public static readonly string[] ExcludeFromWork = ["--fixed-strings", "--invert-grep", $"--grep={CommitSubject}"];

    private const string FallbackName = "Spock Studio";
    private static readonly TimeSpan CommitTimeout = TimeSpan.FromMinutes(1);

    /// <summary>Nulo quando a base não tem stack reconhecida (só documentos, por exemplo): não há saída de build a proteger, então nada é mexido.</summary>
    public async Task<PreparationStep?> EnsureAsync(string worktree, CancellationToken ct)
    {
        const string id = "gitignore";
        const string label = "Conferir o .gitignore da tarefa";
        var target = files.Open(worktree);
        var proposal = GitIgnorePlanner.Propose(target);
        if (proposal.Stacks.Count == 0) return null;
        switch (proposal.State)
        {
            case GitIgnoreStates.Ok:
                return new(id, label, StepStatuses.Done, proposal.Message);
            case GitIgnoreStates.Blocked:
                return new(id, label, StepStatuses.Warning, $"{proposal.Message} O agente trabalha sem essa proteção: confira o git status antes de commitar.");
        }

        if (GitIgnorePlanner.Prepare(target, proposal) is not { } prepared)
            return new(id, label, StepStatuses.Skipped, proposal.Message);
        try
        {
            target.WriteAtomic(GitIgnorePlanner.Path, System.Text.Encoding.UTF8.GetBytes(prepared.Write.Content), WriteScope.Intelligence);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(id, label, StepStatuses.Warning, $"Não consegui gravar o .gitignore na pasta da tarefa ({ex.Message}). Confira o git status antes de commitar.");
        }

        var rules = $"{proposal.Added.Count} regra(s): {string.Join(", ", proposal.Added.Take(8))}{(proposal.Added.Count > 8 ? $" e mais {proposal.Added.Count - 8}" : "")}";
        var error = await CommitAsync(worktree, rules, ct);
        return error is null
            ? new(id, label, StepStatuses.Done, $"O .gitignore da base não cobria o que as stacks geram. Acrescentei {rules}, num commit só dele na branch da tarefa; o que já estava no arquivo ficou como está.")
            : new(id, label, StepStatuses.Warning, $"Acrescentei {rules} ao .gitignore da tarefa, mas o git não commitou ({error}). A mudança entra no próximo commit de quem trabalhar nela.");
    }

    private async Task<string?> CommitAsync(string worktree, string rules, CancellationToken ct)
    {
        var added = await git.RunAsync(["--literal-pathspecs", "add", "--", GitIgnorePlanner.Path], worktree, ct, CommitTimeout);
        if (added.ExitCode != 0) return FirstLine(added.StandardError);
        if ((await git.RunAsync(["diff", "--cached", "--quiet"], worktree, ct)).ExitCode == 0) return "nenhuma mudança a commitar";

        List<string> identity = [];
        if (await git.TextAsync(["config", "user.name"], worktree, ct) is null) identity.AddRange(["-c", $"user.name={FallbackName}"]);
        if (await git.TextAsync(["config", "user.email"], worktree, ct) is null) identity.AddRange(["-c", $"user.email={Intelligence.HarnessCarryService.FallbackEmail}"]);
        var message = CommitSubject + "\n\n"
            + "Saída de build, dependências instaladas e arquivos locais ficam fora do repositório. O Spock só acrescentou o bloco marcado no fim; "
            + $"o que já estava no arquivo não mudou.\n\n- {rules}\n";
        // Só o .gitignore entra neste commit: o que a pessoa ou outro passo deixou no índice não vai junto.
        var commit = await git.RunAsync([.. identity, "-c", "commit.gpgsign=false", "commit", "-q", "--no-verify", "-m", message, "--", GitIgnorePlanner.Path], worktree, ct, CommitTimeout);
        return commit.ExitCode == 0 ? null : FirstLine(commit.StandardError);
    }

    private static string FirstLine(string error) =>
        error.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) is { } line ? (line.Length > 200 ? line[..200] : line) : "falha desconhecida";
}
