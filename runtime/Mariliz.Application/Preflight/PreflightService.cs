using System.Collections.Concurrent;
using Mariliz.Application.AiTools;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Models;
using Mariliz.Application.Ports;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Preflight;

// Confere, antes de uma execução, o que ela vai precisar: só o que o propósito pede, só com leitura, cada conferência com o seu
// teto e a pré-checagem inteira com um orçamento. Passado do orçamento volta o que já foi conferido, e o resto como não verificado:
// a pergunta nunca fica pendurada. Nenhuma chamada escreve em provedor, e o que sai daqui não carrega segredo nem texto do provedor.
public sealed class PreflightService(
    WorkspaceAuthorizer workspace,
    ProjectIntegrationService projects,
    ConnectionService connections,
    ConnectorRegistry connectors,
    Func<ModelConnection> models,
    Func<string, IdeDiagnosticsReport> ide,
    Func<string, HarnessStatus> harness,
    Func<CancellationToken, Task<IReadOnlyList<AiToolStatus>>> tools,
    IClock clock,
    PreflightBudget? budget = null,
    Func<string, CancellationToken, Task<HarnessVersioning>>? versioning = null)
{
    private static readonly string[] BrokenStates = ["modified", "missing", "outOfScope"];

    private readonly PreflightBudget _budget = budget ?? PreflightBudget.Default;

    private sealed record Found(string Status, string? Reason, string? Note = null);

    public async Task<PreflightReport> CheckAsync(string projectId, IReadOnlyList<string> purposes, string? taskKey, CancellationToken ct)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        var chosen = Purposes(purposes);
        var requirements = PreflightCatalog.Requirements(chosen);
        // Sem quem leia a base, a capacidade não existe nesta montagem: melhor não aparecer do que aparecer como "não verificado".
        if (versioning is null) requirements.Remove(PreflightCapabilities.HarnessVersioned);

        using var total = CancellationTokenSource.CreateLinkedTokenSource(ct);
        total.CancelAfter(_budget.Total);
        var found = new ConcurrentDictionary<string, Found>(StringComparer.Ordinal);
        var integrations = projects.List(projectId);

        await Task.WhenAll(
            ProviderAsync(IntegrationProviders.Jira, integrations, requirements.Keys, taskKey, found, total.Token, ct),
            ProviderAsync(IntegrationProviders.GitHub, integrations, requirements.Keys, taskKey, found, total.Token, ct),
            LocalAsync(projectId, requirements.Keys, found, total.Token, ct));

        var expired = total.IsCancellationRequested && !ct.IsCancellationRequested;
        var capabilities = new List<PreflightCapability>();
        foreach (var info in PreflightCatalog.Capabilities.Where(info => requirements.ContainsKey(info.Id)))
        {
            var result = found.TryGetValue(info.Id, out var known)
                ? known
                : new Found(PreflightStatus.NotVerified, expired ? PreflightReasons.Timeout : PreflightReasons.Incomplete);
            capabilities.Add(Describe(info, requirements[info.Id], result));
        }

        var blocking = capabilities.Where(item => item.Required && item.Status == PreflightStatus.Missing).Select(item => item.Id).ToList();
        var partial = capabilities.Any(item => item.Reason?.Code is PreflightReasons.Timeout or PreflightReasons.Incomplete);
        var limitations = new List<string> { PreflightText.Writes };
        if (capabilities.Any(item => item.Group == "git")) limitations.AddRange([PreflightText.Deduced, PreflightText.AgentLogin]);
        if (partial) limitations.Add(PreflightText.Partial);

        return new PreflightReport(
            projectId, chosen, clock.UtcNow, partial, blocking.Count == 0,
            new PreflightSummary(
                capabilities.Count(item => item.Status == PreflightStatus.Ok), capabilities.Count(item => item.Status == PreflightStatus.Missing),
                capabilities.Count(item => item.Status == PreflightStatus.NotVerified), capabilities.Count(item => item.Status == PreflightStatus.NotApplicable)),
            blocking, capabilities, limitations);
    }

    private static List<string> Purposes(IReadOnlyList<string> purposes)
    {
        var chosen = purposes.Distinct(StringComparer.Ordinal).ToList();
        if (chosen.Count == 0) throw new EngineException(Protocol.ProtocolErrorCodes.InvalidParams, "Informe o propósito da execução.");
        if (chosen.FirstOrDefault(purpose => !PreflightPurposes.All.Contains(purpose)) is { } unknown)
            throw new EngineException(Protocol.ProtocolErrorCodes.InvalidParams, $"O propósito '{Clip(unknown)}' não existe. Use {string.Join(", ", PreflightPurposes.All)}.");
        return chosen;
    }

    private static string Clip(string text) => new(text.Where(c => !char.IsControl(c)).Take(40).ToArray());

    private static PreflightCapability Describe(CapabilityInfo info, bool required, Found result)
    {
        PreflightReason? reason = null;
        string? fix = null, target = null;
        if (result.Reason is { } code)
        {
            var text = PreflightText.Explain(info.Id, code);
            reason = new PreflightReason(code, text.Message);
            fix = text.Fix;
            target = text.Target;
        }
        return new PreflightCapability(info.Id, info.Group, info.Label, result.Status, required, reason, fix, target, result.Note);
    }

    // ---- Jira e GitHub ---------------------------------------------------------------------------------------------------

    private async Task ProviderAsync(
        string provider, IReadOnlyList<ProjectIntegration> integrations, IEnumerable<string> requested, string? taskKey,
        ConcurrentDictionary<string, Found> found, CancellationToken totalToken, CancellationToken caller)
    {
        var prefix = provider == IntegrationProviders.Jira ? "jira." : "git.";
        // A aprovação não tem como ser testada sem escrever: não há chamada, qualquer que seja a conexão.
        var wanted = requested.Where(capability => capability.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        if (wanted.Remove(PreflightCapabilities.GitApprovePullRequest))
            found[PreflightCapabilities.GitApprovePullRequest] = new Found(PreflightStatus.NotVerified, PreflightReasons.CannotVerifyWithoutWriting);
        if (wanted.Count == 0) return;

        var integration = integrations.FirstOrDefault(item => item.Provider == provider);
        if (integration is null)
        {
            var other = provider == IntegrationProviders.Jira
                && integrations.Any(item => item.Provider == IntegrationProviders.GitHub && item.Scope.DataKinds.Contains(DataKinds.Issues));
            var result = other
                ? new Found(PreflightStatus.NotApplicable, PreflightReasons.TasksFromGitHub)
                : new Found(PreflightStatus.Missing, PreflightReasons.NoIntegration);
            foreach (var capability in wanted) found[capability] = result;
            return;
        }

        IntegrationConnection? connection = null;
        try
        {
            connection = connections.List().FirstOrDefault(item => item.Id == integration.ConnectionId);
            if (connection is null || ConnectionHealth.Of(connection).State == ConnectionHealthStates.Disconnected)
            {
                foreach (var capability in wanted) found[capability] = new Found(PreflightStatus.Missing, PreflightReasons.NotConnected);
                return;
            }

            var access = await PreflightProbes.BoundedAsync(_budget.PerCall, totalToken,
                token => connections.AccessForAsync(connection, token));
            if (connectors.Require(provider) is not IPreflightConnector connector)
            {
                foreach (var capability in wanted) found[capability] = new Found(PreflightStatus.NotVerified, PreflightReasons.NotSupported);
                return;
            }

            var note = NoteFor(connection);
            var level = provider == IntegrationProviders.Jira ? integration.Policy.Ide : (IdeLevel?)null;
            var request = new PreflightRequest(wanted.ToHashSet(StringComparer.Ordinal), taskKey, _budget.PerCall);
            await connector.ProbeCapabilitiesAsync(access, integration.Scope, request,
                finding =>
                {
                    var gated = level is { } ide ? IdeGate(finding, ide) : finding;
                    found[gated.Capability] = new Found(gated.Status, gated.Reason, note is not null && IsWrite(gated.Capability) ? note : null);
                },
                totalToken);
        }
        catch (OperationCanceledException) when (!caller.IsCancellationRequested)
        {
            // O orçamento total acabou: o que o conector já entregou fica, o resto vira não verificado quando o relatório é montado.
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var finding = wanted.Select(capability => (capability, found: PreflightProbes.FindingOf(capability, ex))).ToList();
            foreach (var (capability, failure) in finding)
            {
                found.TryAdd(capability, failure is null
                    ? new Found(PreflightStatus.NotVerified, PreflightReasons.CheckFailed)
                    : new Found(failure.Status, failure.Reason));
            }
        }
    }

    // A leitura do provedor funcionar não basta: o agente lê o ticket pelo Spock, e o nível da IDE do vínculo decide o que sai. Item pede
    // «Items»; comentários e anexos só saem em «Full». Falta já provada (credencial, permissão) fica como está: é a causa mais funda.
    private static ProbeFinding IdeGate(ProbeFinding finding, IdeLevel level)
    {
        if (finding.Status == PreflightStatus.Missing) return finding;
        return finding.Capability switch
        {
            PreflightCapabilities.JiraReadItem or PreflightCapabilities.JiraReadComments or PreflightCapabilities.JiraReadAttachments
                when level < IdeLevel.Items => ProbeFinding.Missing(finding.Capability, PreflightReasons.IdeLevelTooLow),
            PreflightCapabilities.JiraReadComments or PreflightCapabilities.JiraReadAttachments when level < IdeLevel.Full
                => ProbeFinding.Missing(finding.Capability, PreflightReasons.IdeLevelNeedsFull),
            _ => finding
        };
    }

    private static bool IsWrite(string capability) => capability is PreflightCapabilities.GitPush or PreflightCapabilities.GitOpenPullRequest;

    private static string? NoteFor(IntegrationConnection connection) =>
        connection.Provider != IntegrationProviders.GitHub
            ? null
            : connection.CredentialSource == CredentialSources.Cli ? PreflightText.SameLogin : PreflightText.AgentLogin;

    // ---- Modelo, agente, Harness -----------------------------------------------------------------------------------------

    private async Task LocalAsync(
        string projectId, IEnumerable<string> requested, ConcurrentDictionary<string, Found> found, CancellationToken totalToken, CancellationToken caller)
    {
        var wanted = requested.ToHashSet(StringComparer.Ordinal);
        var checks = new List<Task>();
        void Add(string capability, Func<CancellationToken, Task<Found>> check)
        {
            if (wanted.Contains(capability)) checks.Add(GuardAsync(capability, check, found, totalToken, caller));
        }

        Add(PreflightCapabilities.ModelWorkflow, _ => Task.FromResult(ModelFound(ModelPurposes.Workflow)));
        Add(PreflightCapabilities.ModelJudge, _ => Task.FromResult(ModelFound(ModelPurposes.Judge)));
        Add(PreflightCapabilities.AgentMcp, _ => Task.FromResult(McpFound(projectId)));
        Add(PreflightCapabilities.AgentCli, AgentCliAsync);
        Add(PreflightCapabilities.HarnessPolicyHook, _ => Task.FromResult(HookFound(projectId)));
        Add(PreflightCapabilities.HarnessVersioned, VersionedAsync(projectId));
        await Task.WhenAll(checks);
    }

    // As leituras locais são síncronas e podem demorar (disco, programas): rodam fora desta linha e o teto vale por conferência.
    private async Task GuardAsync(
        string capability, Func<CancellationToken, Task<Found>> check, ConcurrentDictionary<string, Found> found,
        CancellationToken totalToken, CancellationToken caller)
    {
        try
        {
            found[capability] = await Task.Run(() => check(totalToken), totalToken).WaitAsync(_budget.PerCall, totalToken);
        }
        catch (TimeoutException)
        {
            found[capability] = new Found(PreflightStatus.NotVerified, PreflightReasons.Timeout);
        }
        catch (OperationCanceledException) when (!caller.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            found[capability] = new Found(PreflightStatus.NotVerified, PreflightReasons.CheckFailed);
        }
    }

    // Chave recusada no último teste é falta, como nos serviços; limite ou provedor fora do ar passam, porque podem já ter voltado.
    private Found ModelFound(string purpose)
    {
        var connection = models();
        var state = connection.Purposes.FirstOrDefault(item => item.Id == purpose);
        if (!connection.Configured || state is not { Model.Length: > 0 }) return new Found(PreflightStatus.Missing, PreflightReasons.NoModel);
        var provider = connection.Providers.FirstOrDefault(item => item.Id == state.Provider);
        return provider is not null && ConnectionHealth.Of(provider).Reason == PreflightReasons.CredentialRejected
            ? new Found(PreflightStatus.Missing, PreflightReasons.CredentialRejected)
            : new Found(PreflightStatus.Ok, null);
    }

    private Found McpFound(string projectId)
    {
        var report = ide(projectId);
        var prepared = report.Ides.Where(item => item.Configured).ToList();
        if (prepared.Count == 0) return new Found(PreflightStatus.Missing, PreflightReasons.NotPrepared);
        var withServer = prepared.Where(item => item.Divergences.All(divergence => divergence.Code != IdeDivergenceCodes.NoConnection)).ToList();
        return withServer.Count == 0
            ? new Found(PreflightStatus.Missing, PreflightReasons.McpNotRegistered)
            : new Found(PreflightStatus.Ok, null, $"Preparado em: {string.Join(", ", withServer.Select(item => item.Name))}.");
    }

    private async Task<Found> AgentCliAsync(CancellationToken ct)
    {
        var installed = (await tools(ct)).Where(tool => tool is { Installed: true, HarnessSupport: true }).ToList();
        if (installed.Count == 0) return new Found(PreflightStatus.Missing, PreflightReasons.NotInstalled);
        var names = string.Join(", ", installed.Select(tool => tool.Version is null ? tool.Name : $"{tool.Name} {tool.Version}"));
        return new Found(PreflightStatus.Ok, null, $"Encontrado: {names}. Se o agente já está logado, o Spock não tem como ver sem abri-lo.");
    }

    // O Harness aplicado na pasta do projeto precisa estar na base de onde a tarefa parte, senão a worktree nasce sem ele.
    private Func<CancellationToken, Task<Found>> VersionedAsync(string projectId) => async token =>
    {
        if (versioning is null) return new Found(PreflightStatus.NotVerified, PreflightReasons.CheckFailed);
        var result = await versioning(projectId, token);
        return result.State switch
        {
            HarnessVersioningStates.Versioned => new Found(PreflightStatus.Ok, null),
            HarnessVersioningStates.Missing => new Found(PreflightStatus.Missing, PreflightReasons.HarnessNotVersioned,
                $"Faltam na base: {string.Join(", ", result.MissingFiles.Take(6))}{(result.MissingFiles.Count > 6 ? $" e mais {result.MissingFiles.Count - 6}" : "")}."),
            HarnessVersioningStates.NotApplied => new Found(PreflightStatus.NotApplicable, null),
            _ => new Found(PreflightStatus.NotVerified, PreflightReasons.CheckFailed)
        };
    };

    private Found HookFound(string projectId)
    {
        var component = harness(projectId).Components.FirstOrDefault(item => item.Id == Catalog.HookPolicy);
        if (component is null) return new Found(PreflightStatus.Missing, PreflightReasons.HookMissing);
        return BrokenStates.Contains(component.State)
            ? new Found(PreflightStatus.Missing, PreflightReasons.HookModified)
            : new Found(PreflightStatus.Ok, null);
    }
}
