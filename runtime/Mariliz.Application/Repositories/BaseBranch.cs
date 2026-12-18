using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Repositories;

public static class BaseChoiceStates
{
    public const string Chosen = "chosen";
    public const string NeedsChoice = "needs_choice";
    public const string Invalid = "invalid";
}

public static class BaseSources
{
    public const string Default = "default";
    public const string Explicit = "explicit";
}

/// <param name="Available">As branches que podem servir de base (locais e do <c>origin</c>), sem as de tarefa do Spock.</param>
public sealed record BaseBranchChoice(string State, string? Name, string Source, IReadOnlyList<string> Available);

/// <summary>
/// A regra da branch-base: <c>develop</c>, depois <c>master</c>, depois <c>main</c>. A branch aberta no momento não conta (não se
/// presume que ela é a base certa) e uma branch informada pela pessoa vale desde que exista.
/// </summary>
public static class BaseBranchPolicy
{
    public static readonly IReadOnlyList<string> Precedence = ["develop", "master", "main"];

    public static BaseBranchChoice Choose(IReadOnlyCollection<string> available, string? requested)
    {
        var branches = available.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (!string.IsNullOrWhiteSpace(requested))
        {
            var name = requested.Trim();
            return branches.Contains(name, StringComparer.Ordinal)
                ? new BaseBranchChoice(BaseChoiceStates.Chosen, name, BaseSources.Explicit, branches)
                : new BaseBranchChoice(BaseChoiceStates.Invalid, name, BaseSources.Explicit, branches);
        }

        foreach (var name in Precedence)
            if (branches.Contains(name, StringComparer.Ordinal))
                return new BaseBranchChoice(BaseChoiceStates.Chosen, name, BaseSources.Default, branches);
        return new BaseBranchChoice(BaseChoiceStates.NeedsChoice, null, BaseSources.Default, branches);
    }
}

/// <param name="Local">Existe neste computador.</param>
/// <param name="Remote">Existe no <c>origin</c> (é o caso de uma branch com PR aberto).</param>
/// <param name="Task">É a branch de outra tarefa do Spock (<c>spock/...</c>): a base de uma tarefa empilhada nela.</param>
public sealed record BaseBranchOption(string Name, bool Local, bool Remote, bool Task);

/// <param name="Default">A base que a regra (develop, depois master, depois main) escolheria; nulo se nenhuma das três existe.</param>
public sealed record BaseBranchOptions(string? Default, IReadOnlyList<BaseBranchOption> Branches);

/// <summary>Quais branches existem num repositório, só olhando as referências que ele já tem (sem rede).</summary>
public sealed class BaseBranchLister(GitExecutor git)
{
    private const string TaskPrefix = "spock/";

    /// <summary>
    /// As branches da regra padrão (as de tarefa do Spock ficam de fora). Com <paramref name="includeTasks"/>, entram também as de
    /// outras tarefas: só quando a pessoa pede uma delas de propósito, para empilhar a tarefa sobre um PR que ainda não foi mesclado.
    /// </summary>
    public async Task<IReadOnlyList<string>> ListAsync(string root, CancellationToken ct, bool includeTasks = false) =>
        [.. (await OptionsAsync(root, ct)).Where(option => includeTasks || !option.Task).Select(option => option.Name)];

    /// <summary>Tudo o que pode servir de base, com a marca de onde cada branch existe e a escolha padrão da regra.</summary>
    public async Task<BaseBranchOptions> ListOptionsAsync(string root, CancellationToken ct)
    {
        var all = await OptionsAsync(root, ct);
        var standard = all.Where(option => !option.Task).Select(option => option.Name).ToList();
        return new BaseBranchOptions(BaseBranchPolicy.Choose(standard, null).Name, all);
    }

    private async Task<IReadOnlyList<BaseBranchOption>> OptionsAsync(string root, CancellationToken ct)
    {
        var listed = await git.RunAsync(["for-each-ref", "--format=%(refname)", "refs/heads", "refs/remotes/origin"], root, ct);
        if (listed.ExitCode != 0) return [];

        var found = new Dictionary<string, (bool Local, bool Remote)>(StringComparer.Ordinal);
        foreach (var line in listed.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var local = line.StartsWith("refs/heads/", StringComparison.Ordinal);
            var name = local ? line["refs/heads/".Length..]
                : line.StartsWith("refs/remotes/origin/", StringComparison.Ordinal) ? line["refs/remotes/origin/".Length..]
                : null;
            if (name is null or "HEAD" || !GitChangeReader.IsSafeRef(name)) continue;
            var seen = found.GetValueOrDefault(name);
            found[name] = local ? (true, seen.Remote) : (seen.Local, true);
        }
        return [.. found.OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new BaseBranchOption(entry.Key, entry.Value.Local, entry.Value.Remote, entry.Key.StartsWith(TaskPrefix, StringComparison.Ordinal)))];
    }

    /// <summary>
    /// A regra manda na ordem, com uma exceção: se a escolhida está contida por inteiro numa candidata posterior que tem commits
    /// a mais, a escolhida está parada (um <c>develop</c> esquecido atrás do <c>master</c>) e a tarefa partiria de código velho.
    /// Com a escolhida à frente, igual ou divergente (git-flow normal), nada muda. Só olha as referências que o repositório já tem.
    /// </summary>
    public async Task<string> PreferContainingAsync(string root, string chosen, CancellationToken ct)
    {
        var chosenCommit = await CommitOfAsync(root, chosen, ct);
        if (chosenCommit is null) return chosen;
        foreach (var later in BaseBranchPolicy.Precedence.SkipWhile(name => name != chosen).Skip(1))
        {
            var laterCommit = await CommitOfAsync(root, later, ct);
            if (laterCommit is null || laterCommit == chosenCommit) continue;
            var contained = await git.RunAsync(["merge-base", "--is-ancestor", chosenCommit, laterCommit], root, ct);
            if (contained.ExitCode == 0) return later;
        }
        return chosen;
    }

    private async Task<string?> CommitOfAsync(string root, string branch, CancellationToken ct)
    {
        foreach (var reference in new[] { $"refs/remotes/origin/{branch}", $"refs/heads/{branch}" })
        {
            var found = await git.RunAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", $"{reference}^{{commit}}"], root, ct);
            if (found.ExitCode == 0 && found.StandardOutput.Trim() is { Length: > 0 } commit) return commit;
        }
        return null;
    }
}
