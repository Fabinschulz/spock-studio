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

/// <summary>
/// O que o Spock sabe fazer num provedor Git. Hoje só o GitHub implementa; outro provedor entra aqui sem tocar o serviço. Leituras e escritas
/// falham com <see cref="Mariliz.Application.Execution.EngineException"/> de código <see cref="PrErrors"/>, nunca com texto do provedor.
/// </summary>
public interface IPullRequestProvider
{
    string Provider { get; }

    Task<RepositoryFacts> ReadRepositoryAsync(Integrations.ConnectorAccess access, string repository, CancellationToken ct);

    Task<bool> BranchExistsAsync(Integrations.ConnectorAccess access, string repository, string branch, CancellationToken ct);

    Task<PullFacts?> FindOpenPullAsync(Integrations.ConnectorAccess access, string repository, string head, CancellationToken ct);

    Task<PullFacts> ReadPullAsync(Integrations.ConnectorAccess access, string repository, int number, CancellationToken ct);

    Task<PullGate> ReadGateAsync(Integrations.ConnectorAccess access, string repository, PullFacts pull, CancellationToken ct);

    Task<PullFacts> CreatePullAsync(Integrations.ConnectorAccess access, string repository, CreatePullInput input, CancellationToken ct);

    Task UpdatePullAsync(Integrations.ConnectorAccess access, string repository, int number, string title, string body, CancellationToken ct);

    Task CommentAsync(Integrations.ConnectorAccess access, string repository, int number, string body, CancellationToken ct);

    /// <param name="approve">Verdadeiro aprova; falso pede alterações (<paramref name="body"/> é o motivo).</param>
    Task ReviewAsync(Integrations.ConnectorAccess access, string repository, int number, bool approve, string body, string headSha, CancellationToken ct);

    Task<MergeOutcome> MergeAsync(Integrations.ConnectorAccess access, string repository, int number, string method, string headSha, CancellationToken ct);
}

public sealed class PullRequestProviders(IEnumerable<IPullRequestProvider> providers)
{
    private readonly Dictionary<string, IPullRequestProvider> _byProvider = providers.ToDictionary(provider => provider.Provider, StringComparer.Ordinal);

    public IPullRequestProvider? Find(string provider) => _byProvider.GetValueOrDefault(provider);
}
