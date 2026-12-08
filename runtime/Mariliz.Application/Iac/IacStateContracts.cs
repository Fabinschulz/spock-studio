namespace Mariliz.Application.Iac;

// Só o que é seguro mostrar do bloco backend: nomes de bucket, chave, região, flags. Credenciais nunca são lidas.
public sealed record IacBackend(string Folder, string Type, IReadOnlyDictionary<string, string> Settings);

public sealed record IacStateRisk(IacStateRiskLevel Level, string Rule, string Message);

public sealed record IacStateRoot(
    string Folder,
    string Backend,
    IacStateMode Mode,
    IReadOnlyDictionary<string, string> Settings,
    string Identity,
    bool Locking,
    bool Encrypted,
    IReadOnlyList<string> LocalStateFiles,
    IReadOnlyList<string> SharedWith,
    IReadOnlyList<IacStateRisk> Risks);

public sealed record IacStateRecommendation(string Provider, string Backend, string Reason);

public sealed record IacStateReport(
    string ProjectId,
    string? Root,
    IReadOnlyList<IacStateRoot> Roots,
    IacStateRecommendation? Recommendation);

// O que `state list` e `workspace list` devolvem: endereços e nomes, nunca atributos.
public sealed record IacStateRead(
    bool Succeeded,
    string? Workspace,
    IReadOnlyList<string> Workspaces,
    IReadOnlyList<string> Addresses,
    string? Error);

public sealed record IacStateSpec(string Directory, string DataDirectory, string? Workspace, IReadOnlyDictionary<string, string> Environment);

// Os nomes do bucket de state que o bootstrap cria, no modelo do projeto (infra/bootstrap/ com state local).
public sealed record IacBootstrapRequest(
    string ProjectId,
    string Provider,
    string? ConnectionId,
    IReadOnlyDictionary<string, string> Values);

public sealed record IacBootstrapPlan(
    string PlanId,
    string ProjectId,
    string Provider,
    string Folder,
    IReadOnlyList<Execution.ReviewedChange> Changes,
    string BackendBlock,
    IReadOnlyList<string> Notes);
