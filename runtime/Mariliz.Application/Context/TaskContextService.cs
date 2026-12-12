using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Context;

/// <summary>O trecho do índice que o pacote da tarefa trouxe: de onde começar a ler, não o arquivo.</summary>
public sealed record TaskEvidence(string Path, int Line, string? Heading, string Excerpt, bool Stale);

/// <param name="Kind"><c>uses</c>, <c>imports</c>, <c>tests</c> ou <c>mention</c> (<see cref="ProjectImpact"/>).</param>
public sealed record TaskDependent(string Path, string Kind, int? Line, string Of);

/// <param name="TicketFound">Algum item da integração entrou no foco (a chave existe numa fonte liberada à IDE e já sincronizada).</param>
/// <param name="ImpactChecked">O mapa de dependentes respondeu para ao menos um arquivo da evidência.</param>
/// <param name="OmittedCount">Quantos itens ficaram de fora ao todo; <paramref name="Omitted"/> traz os primeiros.</param>
public sealed record TaskContext(
    string ProjectId, string? TaskKey, string? RunId, string Role, string ContextVersion, int BudgetTokens, int UsedTokens, bool TicketFound,
    IReadOnlyList<TaskEvidence> Evidence, IReadOnlyList<TaskDependent> Dependents, IReadOnlyList<TaskDependent> Tests, bool ImpactChecked,
    int OmittedCount, IReadOnlyList<ContextDeliveryOmission> Omitted, IReadOnlyList<string> Limitations);

/// <summary>
/// O recorte do projeto para uma tarefa, para ir dentro do pedido ao agente: o pacote de desenvolvimento do ContextEngine com a chave do ticket como foco
/// (a mesma entrega que a IDE recebe de spock_context_bootstrap, registrada com a execução e a tarefa) e, para os arquivos que a evidência aponta,
/// o que o mapa estrutural diz de quem os usa e dos testes deles (o que spock_impact devolveria). Sem modelo: o mesmo índice e o mesmo orçamento dão o mesmo recorte.
/// </summary>
public sealed partial class TaskContextService(WorkspaceAuthorizer workspace, ContextEngine engine, ProjectImpact? impact = null)
{
    public const string Client = "agent-handoff";

    // O pedido ao agente é um texto que a pessoa cola: o pacote entra por extração, então o orçamento é o do canal, não o de um prompt de modelo.
    public const int BudgetTokens = 3_000;
    public const int MaxEvidence = 5;
    public const int MaxImpactFiles = 3;
    public const int MaxDependents = 8;
    public const int MaxTests = 5;
    public const int MaxOmitted = 12;
    private const int ImpactPerFile = 8;
    private const int MaxExcerpt = 180;

    public async Task<TaskContext> ComposeAsync(string projectId, string? runId, string? taskKey, string goal, ContextRole role, CancellationToken ct)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        var task = ContextTaskRef.Of(runId, taskKey);
        var question = ContextPackageFacts.Question(goal);
        var focus = task?.TaskKey;
        if (focus is null && question is null) throw new ParamException("Informe a chave da tarefa ou o texto do pedido.");

        // A entrega vai a um agente de fora: vale a política da IDE (fonte fechada a ela não entra), não a da tela.
        var package = await engine.ComposeAsync(projectId, ContextIntents.Development, BudgetTokens, focus, ct, ContextConsumer.Ide,
            new ContextDestination(ContextChannels.Handoff, Client), question, role, task);

        var limitations = package.Limitations.ToList();
        var evidence = package.Items.Where(item => item.Section == "evidence").Select(Evidence).OfType<TaskEvidence>().Take(MaxEvidence).ToList();
        var (dependents, tests, impactChecked) = await ImpactAsync(projectId, evidence, limitations, ct);

        var omitted = package.Omitted.Concat(package.Skipped ?? []).Select(item => new ContextDeliveryOmission(item.Section, item.Ref, item.Code, item.Reason)).ToList();
        return new TaskContext(projectId, task?.TaskKey, task?.RunId, ContextRoles.NameOf(role), package.ContextVersion, package.BudgetTokens, package.UsedTokens,
            package.Items.Any(item => item.Section == "focus" && item.Source != "spock"), evidence, dependents, tests, impactChecked,
            omitted.Count, [.. omitted.Take(MaxOmitted)], limitations);
    }

    // Dos primeiros arquivos que a evidência aponta: quem os usa, quem os importa e os testes. Cada arquivo conta uma vez, na primeira vez que aparece.
    private async Task<(IReadOnlyList<TaskDependent> Dependents, IReadOnlyList<TaskDependent> Tests, bool Checked)> ImpactAsync(
        string projectId, IReadOnlyList<TaskEvidence> evidence, List<string> limitations, CancellationToken ct)
    {
        if (evidence.Count == 0) return ([], [], false);
        if (impact is null)
        {
            limitations.Add("O mapa de dependentes não está disponível nesta montagem do motor: antes de editar, chame spock_impact para os arquivos da evidência.");
            return ([], [], false);
        }

        var targets = evidence.Select(item => item.Path).Distinct(StringComparer.Ordinal).Where(path => ProjectImpact.Check(path) is null).Take(MaxImpactFiles).ToList();
        var dependents = new List<TaskDependent>();
        var tests = new List<TaskDependent>();
        var seen = new HashSet<string>(targets, StringComparer.Ordinal);
        var answered = false;
        foreach (var target in targets)
        {
            ImpactReport report;
            try
            {
                report = await impact.AnalyzeAsync(workspace, projectId, target, ImpactPerFile, ct);
            }
            catch (Exception ex) when (ex is EngineException or IOException or HttpRequestException)
            {
                limitations.Add($"Não foi possível ler o mapa de dependentes de {target} agora: chame spock_impact antes de editá-lo.");
                continue;
            }
            if (!report.Indexed || report.Mode == ImpactModes.None) continue;
            answered = true;
            foreach (var dependent in report.Dependents)
            {
                if (!seen.Add(dependent.Path + "|" + dependent.Kind)) continue;
                var line = dependent.Lines.Count > 0 ? dependent.Lines[0].Line : (int?)null;
                var entry = new TaskDependent(dependent.Path, dependent.Kind, line, target);
                if (dependent.Kind == MapKinds.Tests) { if (tests.Count < MaxTests) tests.Add(entry); }
                else if (dependents.Count < MaxDependents) dependents.Add(entry);
            }
            limitations.AddRange(report.Limitations.Take(1));
        }
        if (targets.Count > 0 && !answered && limitations.All(text => !text.StartsWith("Não foi possível ler o mapa", StringComparison.Ordinal)))
            limitations.Add("O índice não tem o mapa dos arquivos da evidência: chame spock_impact antes de editá-los.");
        return (dependents, tests, answered);
    }

    // O texto do item é "<arquivo>:<linha> (<título>)[, no foco]: "<trecho>"[ (aviso)]" e a referência é "<arquivo>#L<linha>": a ordem do índice fica.
    [GeneratedRegex("""^(?<path>.+?):(?<line>\d+)(?: \((?<heading>[^)]*)\))?(?:, no foco)?: "(?<excerpt>[^"]*)""", RegexOptions.Singleline)]
    private static partial Regex EvidenceText();

    private static TaskEvidence? Evidence(ContextItem item)
    {
        var match = EvidenceText().Match(item.Text);
        var cut = item.Ref.LastIndexOf("#L", StringComparison.Ordinal);
        if (!match.Success || cut < 0 || !int.TryParse(match.Groups["line"].Value, out var line)) return null;
        var heading = match.Groups["heading"].Success && match.Groups["heading"].Value.Length > 0 ? match.Groups["heading"].Value : null;
        var excerpt = match.Groups["excerpt"].Value;
        return new TaskEvidence(item.Ref[..cut], line, heading, excerpt.Length > MaxExcerpt ? excerpt[..(MaxExcerpt - 1)].TrimEnd() + "…" : excerpt,
            item.Freshness == ContextFreshness.Stale);
    }

    public static JsonObject ToJson(TaskContext context) => new()
    {
        ["projectId"] = context.ProjectId,
        ["taskKey"] = context.TaskKey,
        ["runId"] = context.RunId,
        ["role"] = context.Role,
        ["contextVersion"] = context.ContextVersion,
        ["budgetTokens"] = context.BudgetTokens,
        ["usedTokens"] = context.UsedTokens,
        ["ticketFound"] = context.TicketFound,
        ["evidence"] = new JsonArray(context.Evidence.Select(item => (JsonNode)new JsonObject
        {
            ["path"] = item.Path, ["line"] = item.Line, ["heading"] = item.Heading, ["excerpt"] = item.Excerpt, ["stale"] = item.Stale
        }).ToArray()),
        ["dependents"] = Dependents(context.Dependents),
        ["tests"] = Dependents(context.Tests),
        ["impactChecked"] = context.ImpactChecked,
        ["omittedCount"] = context.OmittedCount,
        ["omitted"] = new JsonArray(context.Omitted.Select(item => (JsonNode)new JsonObject
        {
            ["section"] = item.Section, ["ref"] = item.Ref, ["code"] = item.Code, ["reason"] = item.Reason
        }).ToArray()),
        ["limitations"] = new JsonArray(context.Limitations.Select(text => (JsonNode)text).ToArray())
    };

    private static JsonArray Dependents(IReadOnlyList<TaskDependent> items) => new(items.Select(item => (JsonNode)new JsonObject
    {
        ["path"] = item.Path, ["kind"] = item.Kind, ["line"] = item.Line, ["of"] = item.Of
    }).ToArray());
}
