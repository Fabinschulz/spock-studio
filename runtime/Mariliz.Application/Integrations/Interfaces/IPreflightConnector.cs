namespace Mariliz.Application.Integrations;

/// <summary>Resultado de uma capacidade conferida na pré-checagem. É a única coisa que um conector entrega: nunca texto do provedor.</summary>
public static class PreflightStatus
{
    public const string Ok = "ok";
    public const string Missing = "missing";
    public const string NotVerified = "not_verified";
    public const string NotApplicable = "not_applicable";
}

/// <summary>Os motivos são códigos estáveis; o texto para a pessoa sai de <c>PreflightText</c>, nunca do provedor.</summary>
public static class PreflightReasons
{
    public const string CredentialRejected = "credential_rejected";
    public const string CredentialExpired = "credential_expired";
    public const string SettingsInvalid = "settings_invalid";
    public const string Untested = "untested";
    public const string PermissionDenied = "permission_denied";
    public const string SsoRequired = "sso_required";
    public const string NotFound = "not_found";
    public const string RateLimited = "rate_limited";
    public const string ProviderUnavailable = "provider_unavailable";
    public const string InvalidResponse = "invalid_response";
    public const string Timeout = "timeout";
    public const string ScopeMissing = "scope_missing";
    public const string TokenUnscoped = "token_unscoped";
    public const string PermissionsNotReported = "permissions_not_reported";
    public const string Archived = "archived";
    public const string NoSample = "no_sample";
    public const string NotSupported = "not_supported";
    public const string RedirectRefused = "redirect_refused";
    public const string NotConnected = "not_connected";
    public const string NoIntegration = "no_integration";
    public const string TasksFromGitHub = "tasks_from_github";
    public const string CannotVerifyWithoutWriting = "cannot_verify_without_writing";
    public const string Incomplete = "incomplete";
    public const string NoModel = "no_model";
    public const string NotPrepared = "not_prepared";
    public const string McpNotRegistered = "mcp_not_registered";
    public const string NotInstalled = "not_installed";
    public const string HookMissing = "hook_missing";
    public const string HookModified = "hook_modified";
    public const string HarnessNotVersioned = "harness_not_versioned";
    public const string CheckFailed = "check_failed";
    public const string IdeLevelTooLow = "ide_level_too_low";
    public const string IdeLevelNeedsFull = "ide_level_needs_full";
}

public static class PreflightCapabilities
{
    public const string JiraConnected = "jira.connected";
    public const string JiraReadItem = "jira.read_item";
    public const string JiraReadComments = "jira.read_comments";
    public const string JiraReadAttachments = "jira.read_attachments";
    public const string GitConnected = "git.connected";
    public const string GitRepositoryAccess = "git.repository_access";
    public const string GitPush = "git.push";
    public const string GitOpenPullRequest = "git.open_pull_request";
    public const string GitApprovePullRequest = "git.approve_pull_request";
    public const string ModelWorkflow = "model.workflow";
    public const string ModelJudge = "model.judge";
    public const string AgentMcp = "agent.mcp";
    public const string AgentCli = "agent.cli";
    public const string HarnessPolicyHook = "harness.policy_hook";
    public const string HarnessVersioned = "harness.versioned";
}

/// <param name="Capabilities">Só as capacidades do provedor que o propósito pede: o conector não confere o resto.</param>
/// <param name="SampleKey">A tarefa que vai ser executada, quando a pessoa já a escolheu; sem ela, o conector usa um item do projeto como amostra.</param>
/// <param name="PerCall">O teto de cada chamada ao provedor.</param>
public sealed record PreflightRequest(IReadOnlySet<string> Capabilities, string? SampleKey, TimeSpan PerCall);

/// <param name="Reason">Um de <see cref="PreflightReasons"/>; nulo quando está tudo certo.</param>
public sealed record ProbeFinding(string Capability, string Status, string? Reason = null)
{
    public static ProbeFinding Ok(string capability) => new(capability, PreflightStatus.Ok);

    public static ProbeFinding Missing(string capability, string reason) => new(capability, PreflightStatus.Missing, reason);

    public static ProbeFinding NotVerified(string capability, string reason) => new(capability, PreflightStatus.NotVerified, reason);
}

// Capacidade opcional de um conector: conferir, só com leitura, o que a credencial alcança antes de uma execução. Nenhuma chamada
// escreve no provedor (o transporte só tem GET): o que só se prova escrevendo (criar branch, abrir ou aprovar um PR) é deduzido do que
// o provedor diz da credencial, e quando nem isso basta o achado é `not_verified`.
public interface IPreflightConnector
{
    // Cada achado vai a `report` assim que sai, para que um prazo estourado não perca o que já foi conferido. Falha de uma conferência
    // vira achado (credencial recusada, sem permissão, limite, rede); só o cancelamento sobe como exceção.
    Task ProbeCapabilitiesAsync(ConnectorAccess access, DataScope scope, PreflightRequest request, Action<ProbeFinding> report, CancellationToken ct);
}

/// <summary>Uma conferência passou do teto por chamada; o conector a converte em achado <c>timeout</c>.</summary>
internal sealed class PreflightTimeoutException : Exception;

internal static class PreflightProbes
{
    // O cancelamento do chamador (prazo total) segue como cancelamento; só o teto desta chamada vira PreflightTimeoutException.
    public static async Task<T> BoundedAsync<T>(TimeSpan limit, CancellationToken ct, Func<CancellationToken, Task<T>> call)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        source.CancelAfter(limit);
        try
        {
            return await call(source.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new PreflightTimeoutException();
        }
    }

    /// <summary>Uma falha tipada de integração como achado. Devolve nulo para o que não é uma falha esperada (a exceção deve subir).</summary>
    public static ProbeFinding? FindingOf(string capability, Exception error) => error switch
    {
        PreflightTimeoutException => ProbeFinding.NotVerified(capability, PreflightReasons.Timeout),
        Mariliz.Application.Execution.EngineException ex when ReasonOf(ex.Code) is { } found => new ProbeFinding(capability, found.Status, found.Reason),
        _ => null
    };

    /// <summary>
    /// O motivo de uma falha de integração pelo código dela. É a mesma regra para a pré-checagem e para o estado que a conexão mostra
    /// (<c>ConnectionHealth</c>): uma credencial recusada se chama igual nos dois lugares. Nulo para código que não é de integração.
    /// </summary>
    public static (string Status, string Reason)? ReasonOf(string code) => code switch
    {
        IntegrationErrors.AuthFailedCode or IntegrationErrors.ReauthRequiredCode or IntegrationErrors.CliNotSignedInCode
            or "INTEGRATION_CLI_NOT_INSTALLED" or "INTEGRATION_CLI_FAILED"
            => (PreflightStatus.Missing, PreflightReasons.CredentialRejected),
        "INTEGRATION_FORBIDDEN" => (PreflightStatus.Missing, PreflightReasons.PermissionDenied),
        "INTEGRATION_RESOURCE_NOT_FOUND" => (PreflightStatus.Missing, PreflightReasons.NotFound),
        "CONNECTION_DISCONNECTED" => (PreflightStatus.Missing, PreflightReasons.NotConnected),
        "INTEGRATION_RATE_LIMITED" => (PreflightStatus.NotVerified, PreflightReasons.RateLimited),
        "INTEGRATION_UNAVAILABLE" => (PreflightStatus.NotVerified, PreflightReasons.ProviderUnavailable),
        _ when code.StartsWith(IntegrationErrors.Prefix, StringComparison.Ordinal) => (PreflightStatus.NotVerified, PreflightReasons.InvalidResponse),
        _ => null
    };

    /// <summary>Roda uma conferência e entrega o achado dela; a exceção que não é uma falha esperada sobe.</summary>
    public static async Task RunAsync(string capability, Action<ProbeFinding> report, Func<Task<ProbeFinding>> check)
    {
        try
        {
            report(await check());
        }
        catch (Exception ex) when (ex is not OperationCanceledException && FindingOf(capability, ex) is { } finding)
        {
            report(finding);
        }
    }
}
