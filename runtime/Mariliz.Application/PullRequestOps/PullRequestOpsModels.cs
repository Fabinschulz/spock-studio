namespace Mariliz.Application.PullRequestOps;

/// <param name="WriteAccess"><c>granted</c>, <c>denied</c>, <c>scope_missing</c> (o token clássico não tem <c>repo</c>) ou <c>unknown</c> (o provedor não informa).</param>
public sealed record RepositoryFacts(
    string FullName,
    string ViewerLogin,
    bool Archived,
    string DefaultBranch,
    IReadOnlyList<string> MergeMethods,
    string WriteAccess);

/// <param name="State"><c>open</c>, <c>closed</c> ou <c>merged</c>.</param>
public sealed record PullFacts(
    int Number,
    string Url,
    string State,
    bool Draft,
    string Title,
    string Body,
    string Head,
    string HeadSha,
    string Base,
    string Author,
    string MergeableState);

/// <param name="State"><c>passed</c>, <c>failed</c> ou <c>pending</c>.</param>
public sealed record CheckFact(string Name, string State);

public sealed record ReviewFact(string Reviewer, string State);

/// <param name="ChecksRead">Falso quando o provedor negou a leitura dos checks: o merge não é liberado sem saber.</param>
public sealed record PullGate(bool ChecksRead, IReadOnlyList<CheckFact> Checks, IReadOnlyList<ReviewFact> Reviews);

public sealed record CreatePullInput(string Title, string Body, string Head, string Base, bool Draft);

public sealed record MergeOutcome(string? Sha);

public sealed class PullRequestProviders(IEnumerable<IPullRequestProvider> providers)
{
    private readonly Dictionary<string, IPullRequestProvider> _byProvider = providers.ToDictionary(provider => provider.Provider, StringComparer.Ordinal);

    public IPullRequestProvider? Find(string provider) => _byProvider.GetValueOrDefault(provider);
}
