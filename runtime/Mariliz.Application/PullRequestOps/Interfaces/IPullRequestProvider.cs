namespace Mariliz.Application.PullRequestOps;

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
