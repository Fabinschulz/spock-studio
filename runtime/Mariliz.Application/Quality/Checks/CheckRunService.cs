using Mariliz.Application.Execution;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Quality.Checks;

public static class CheckRefusals
{
    public const string NotDetected = "not_detected";
    public const string NotAuthorized = "not_authorized";
    public const string AuthorizationChanged = "authorization_changed";
    public const string LimitReached = "limit_reached";
    public const string GitUnreadable = "git_unreadable";
}

/// <summary>Uma verificação do tipo pedido: ou rodou (<see cref="Result"/>), ou foi recusada com o motivo (<see cref="Refusal"/>).</summary>
public sealed record CheckRunItem(GateCandidate Gate, string? Refusal, GateResult? Result);

public sealed record CheckRunOutcome(string Kind, IReadOnlyList<CheckRunItem> Items, int RunsLeft, string? NextStep);

/// <summary>
/// O <c>spock_run_checks</c>: o agente pede uma <b>categoria</b> (teste, lint, build, typecheck) e o Spock roda, na pasta do agente, só o que o catálogo descobriu
/// <b>e</b> a pessoa autorizou, com a mesma impressão de agora. O agente não manda comando, código de saída nem resumo: o resultado é o do processo que o Spock iniciou
/// e vira evidência gravada na pasta de dados, com a versão do código que foi executada. É a primeira ferramenta do MCP que executa código do projeto (DD-TO-2), sem
/// sandbox (DD-TO-3), com 5 minutos por verificação (o do <see cref="QualityGateRunner"/>) e <see cref="MaxRunsPerTask"/> chamadas por tarefa (DD-TO-4).
/// </summary>
public sealed class CheckRunService(WorkspaceAuthorizer workspace, ICheckStore store, QualityGateCatalog catalog, QualityGateRunner runner, GitChangeReader git, IClock clock, IAuditLog audit)
{
    public const int MaxRunsPerTask = 3;

    public async Task<CheckRunOutcome> RunAsync(string projectId, string folder, string kind, string? client, CancellationToken ct)
    {
        if (!CheckKinds.IsKnown(kind)) throw new EngineException("CHECK_KIND_UNKNOWN", "O tipo precisa ser test, lint, build, typecheck ou visual.");
        workspace.RequireRoot(projectId);

        var candidates = catalog.Discover(folder).Where(gate => gate.Kind == kind).ToList();
        if (candidates.Count == 0)
            return Refused(kind, [], null, $"O Spock não detectou uma verificação do tipo {kind} neste projeto. Relate no PR o que você rodou, como relato seu.");

        var authorizations = store.Authorizations(projectId);
        var states = candidates.Select(gate => (Gate: gate, State: CheckAuthorizationService.StateOf(gate, authorizations))).ToList();
        var runnable = states.Where(item => item.State == CheckAuthorizationStates.Authorized).Select(item => item.Gate).ToList();
        var key = Normalize(folder);
        // A conferência das telas tem a própria conta: corrigir um layout não gasta as execuções dos testes, e o contrário também não.
        var used = store.Evidence(projectId).Where(item => Normalize(item.Folder) == key && (item.Kind == GateKinds.Visual) == (kind == GateKinds.Visual))
            .Select(item => item.RunId).Distinct(StringComparer.Ordinal).Count();

        var items = new List<CheckRunItem>();
        foreach (var (gate, state) in states.Where(item => item.State != CheckAuthorizationStates.Authorized))
            items.Add(new CheckRunItem(gate, state == CheckAuthorizationStates.Changed ? CheckRefusals.AuthorizationChanged : CheckRefusals.NotAuthorized, null));
        if (runnable.Count == 0) return Refused(kind, items, Math.Max(0, MaxRunsPerTask - used), UnauthorizedStep(kind, states.Select(item => item.State)));

        if (used >= MaxRunsPerTask)
        {
            items.AddRange(runnable.Select(gate => new CheckRunItem(gate, CheckRefusals.LimitReached, null)));
            return Refused(kind, items, 0, $"O limite de {MaxRunsPerTask} execuções desta tarefa já foi usado. Quem libera mais é a pessoa: ela roda, na tela Qualidade, a revisão da branch da tarefa marcando a verificação.");
        }

        // Sem ler o git não há como dizer que versão do código foi executada, e uma execução sem versão não pode fechar o gate.
        ChangeSet before;
        try
        {
            before = await git.ReadWorkingTreeAsync(folder, ct);
        }
        catch (EngineException)
        {
            items.AddRange(runnable.Select(gate => new CheckRunItem(gate, CheckRefusals.GitUnreadable, null)));
            return Refused(kind, items, Math.Max(0, MaxRunsPerTask - used), "O Spock não conseguiu ler o git desta pasta e, sem isso, não sabe que versão do código a execução provaria. Nada foi executado.");
        }

        var results = await runner.RunChosenAsync(folder, runnable, ct);
        var after = await ReadAfterAsync(folder, before, ct);
        var changedTree = TreeIdentity.ContentOf(after) != TreeIdentity.ContentOf(before);
        var runId = "run-" + Guid.NewGuid().ToString("N")[..12];
        var now = clock.UtcNow;
        foreach (var (gate, result) in runnable.Zip(results))
        {
            var shown = changedTree ? result with { Summary = result.Summary + " A execução alterou arquivos da pasta (gerados ou rastreados): vale a versão que ficou depois dela." } : result;
            var evidence = new CheckEvidence("chk-" + Guid.NewGuid().ToString("N")[..12], runId, gate.Id, gate.Kind, shown.Command, shown.Directory, shown.Origin, shown.State, shown.ExitCode,
                shown.DurationMs, shown.Summary, shown.LogTail, shown.LogTail is null ? null : HashOf(shown.LogTail), key, after.HeadCommit, TreeIdentity.ContentOf(after), now, client);
            store.Append(projectId, evidence);
            items.Add(new CheckRunItem(gate, null, shown));
        }
        audit.Record(AuditActions.QualityCheckRun, new JsonObject
        {
            ["projectId"] = projectId, ["kind"] = kind, ["states"] = string.Join(", ", results.Select(result => $"{result.Command}: {result.State}")),
            ["client"] = client
        });
        var left = Math.Max(0, MaxRunsPerTask - used - 1);
        return new CheckRunOutcome(kind, items, left, NextStepAfter(kind, items.Where(item => item.Result is not null).Select(item => item.Result!), left));
    }

    // O que a execução deixou na pasta; se o git falhar agora, vale o retrato de antes (a execução fica marcada como de outra versão se algo mudou).
    private async Task<ChangeSet> ReadAfterAsync(string folder, ChangeSet before, CancellationToken ct)
    {
        try
        {
            return await git.ReadWorkingTreeAsync(folder, ct);
        }
        catch (EngineException)
        {
            return before;
        }
    }

    private static CheckRunOutcome Refused(string kind, IReadOnlyList<CheckRunItem> items, int? runsLeft, string nextStep) => new(kind, items, runsLeft ?? CheckRunService.MaxRunsPerTask, nextStep);

    private static string UnauthorizedStep(string kind, IEnumerable<string> states) => states.Any(state => state == CheckAuthorizationStates.Changed)
        ? $"A verificação de {kind} mudou no manifesto do projeto depois que a pessoa a autorizou: a autorização caiu. Peça à pessoa que a confirme de novo na tela Qualidade (Verificações). Nada foi executado. Relate no PR o que você rodou, como relato seu."
        : $"A pessoa ainda não autorizou o Spock a rodar a verificação de {kind} para você. Peça que ela autorize na tela Qualidade (Verificações); depois chame esta ferramenta de novo. Nada foi executado. Relate no PR o que você rodou, como relato seu.";

    private static string? NextStepAfter(string kind, IEnumerable<GateResult> results, int left)
    {
        var list = results.ToList();
        if (list.Any(result => result.State == GateStates.Failed))
            return $"A verificação de {kind} falhou: corrija o código e chame de novo. Restam {left} execuções nesta tarefa.";
        if (list.Any(result => result.State != GateStates.Passed))
            return $"A verificação de {kind} não concluiu (ferramenta ausente, prazo ou cancelamento) e isso não é aprovação. Restam {left} execuções nesta tarefa.";
        return kind switch
        {
            GateKinds.Test => "Testes executados pelo Spock e aprovados. Se você mudar código depois, a execução deixa de valer: chame de novo antes de spock_delivery_check.",
            GateKinds.Visual => "Telas conferidas pelo Spock num navegador e aprovadas. Se você mudar tela depois, a execução deixa de valer: chame de novo antes de spock_delivery_check.",
            _ => null
        };
    }

    private static string HashOf(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();

    internal static string Normalize(string folder)
    {
        var full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return OperatingSystem.IsWindows() ? full.ToLowerInvariant() : full;
    }
}
