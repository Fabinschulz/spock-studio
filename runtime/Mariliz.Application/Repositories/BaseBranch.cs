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

/// <summary>Quais branches existem num repositório, só olhando as referências que ele já tem (sem rede).</summary>
public sealed class BaseBranchLister(GitExecutor git)
{
    private const string TaskPrefix = "spock/";

    public async Task<IReadOnlyList<string>> ListAsync(string root, CancellationToken ct)
    {
        var listed = await git.RunAsync(["for-each-ref", "--format=%(refname)", "refs/heads", "refs/remotes/origin"], root, ct);
        if (listed.ExitCode != 0) return [];

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in listed.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var name = line.StartsWith("refs/heads/", StringComparison.Ordinal) ? line["refs/heads/".Length..]
                : line.StartsWith("refs/remotes/origin/", StringComparison.Ordinal) ? line["refs/remotes/origin/".Length..]
                : null;
            if (name is null or "HEAD" || name.StartsWith(TaskPrefix, StringComparison.Ordinal) || !GitChangeReader.IsSafeRef(name)) continue;
            names.Add(name);
        }
        return [.. names.Order(StringComparer.Ordinal)];
    }
}
