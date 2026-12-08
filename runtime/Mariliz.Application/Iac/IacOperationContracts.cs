namespace Mariliz.Application.Iac;

public sealed record IacSnapshot(string Directory, string ConfigHash, int Files, bool LocalState);

public sealed record IacFormatResult(bool Succeeded, IReadOnlyList<string> Unformatted, string? Error);

public sealed record IacDiagnostic(string Severity, string Summary, string? Detail, string? File, int? Line);

public sealed record IacFolderValidation(string Folder, bool Valid, bool Formatted, IReadOnlyList<IacDiagnostic> Diagnostics, string? Error);

public sealed record IacPlanSpec(string Directory, string DataDirectory, string PlanFile, string? Workspace, IReadOnlyDictionary<string, string> Environment);

// Backend é o tipo declarado (s3, azurerm, gcs, local); ApplyBlocker diz por que o Spock não aplicaria este plano.
public sealed record IacPlanRun(
    bool Succeeded,
    bool HasChanges,
    IacPlanSummary? Summary,
    IReadOnlyList<IacFinding> Findings,
    string? Error,
    string? Backend = null,
    string? ApplyBlocker = null,
    IacStateMode? StateMode = null,
    string? LocalStatePath = null,
    IReadOnlyList<IacBillable>? Billables = null);

// Um recurso cobrado que o plano cria, muda ou destrói, com só os atributos que definem o preço (tipo, classe, tamanho,
// quantidade), de antes e de depois. "?" marca um valor que só se conhece depois do apply.
public sealed record IacBillable(
    string Address,
    string Type,
    string Action,
    IReadOnlyDictionary<string, string>? Before,
    IReadOnlyDictionary<string, string>? After);

public sealed record IacApplySpec(
    string Directory,
    string DataDirectory,
    string PlanFile,
    string? Workspace,
    IReadOnlyDictionary<string, string> Environment,
    string LogFile);

// Applied: o apply terminou sem erro. Verified: o plano seguinte não tem mudança. Remaining: o que o plano seguinte
// ainda mudaria (o que faltou numa falha parcial, ou a divergência). Outputs: só os não sensíveis.
public sealed record IacApplyRun(
    bool Applied,
    bool Verified,
    IacPlanSummary? Remaining,
    int? ManagedResources,
    IReadOnlyDictionary<string, string> Outputs,
    string? Error);

// O que a pessoa confirmou ao aprovar aquele plano.
public sealed record IacApproval(
    string PlanId,
    string ConfigHash,
    DateTimeOffset ApprovedAt,
    bool DestroyConfirmed,
    bool RisksAccepted,
    string? WorkspaceConfirmed);

public sealed record IacApplyRequest(
    string ProjectId,
    string OperationId,
    string PlanId,
    bool DestroyConfirmed,
    bool RisksAccepted,
    string? WorkspaceConfirmation);

public sealed record IacResourceChange(string Address, string Type, string Action);

// O que mudou fora do OpenTofu/Terraform desde o último apply. Change: changed (alterado) ou deleted (apagado). Attributes são
// só nomes de atributo; os valores, de antes e de agora, nunca saem do arquivo de plano.
public sealed record IacDriftedResource(string Address, string Type, string Change, IReadOnlyList<string> Attributes);

// StateIds: identificadores do state que o plano leu, só dos tipos que a comparação com a conta usa; ficam em memória.
public sealed record IacDriftRun(bool Succeeded, IReadOnlyList<IacDriftedResource> Drifted, string? Error, string? Backend = null,
    IReadOnlyDictionary<string, IReadOnlySet<string>>? StateIds = null);

// Só endereços, tipos e ações: valores de atributo nunca saem do arquivo de plano.
public sealed record IacPlanSummary(
    int Create,
    int Update,
    int Replace,
    int Delete,
    int Read,
    int Unchanged,
    IReadOnlyList<IacResourceChange> Changes,
    IReadOnlyList<string> OutputsChanged);

public sealed record IacFinding(IacFindingSeverity Severity, string Rule, string Address, string Message);

public sealed record IacPlanRequest(string ProjectId, string? Folder, string? Workspace, string? ConnectionId);

// Uma operação registrada: o que rodou, com qual ferramenta, sobre qual cópia da configuração e o resultado.
public sealed record IacOperation(
    string Id,
    string ProjectId,
    IacOperationKind Kind,
    IacOperationStatus Status,
    IacEngine Engine,
    string Version,
    string Root,
    string? Folder,
    string? Workspace,
    string? ConnectionId,
    string ConfigHash,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    string RequestedBy,
    IReadOnlyList<IacFolderValidation>? Validation,
    string? PlanId,
    bool? HasChanges,
    IacPlanSummary? Summary,
    IReadOnlyList<IacFinding>? Findings,
    string? Error,
    string? Backend = null,
    string? ApplyBlocker = null,
    string? AppliedBy = null,
    string? PlanOperationId = null,
    IacApproval? Approval = null,
    IacApplyRun? Apply = null,
    IacStateMode? StateMode = null,
    string? LocalStatePath = null,
    string? LocalStateHash = null,
    string? LockId = null,
    IReadOnlyList<IacDriftedResource>? Drift = null,
    IReadOnlyList<IacBillable>? Billables = null,
    IReadOnlyList<IacUnmanagedResource>? Unmanaged = null,
    IReadOnlyList<string>? UnmanagedNotes = null);

public sealed record IacProjectLayout(string ProjectId, string? Root, IReadOnlyList<string> Folders);
