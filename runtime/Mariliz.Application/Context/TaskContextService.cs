using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Context;

/// <summary>O trecho do índice que o pacote da tarefa trouxe: de onde começar a ler, não o arquivo.</summary>
public sealed record TaskEvidence(string Path, int Line, string? Heading, string Excerpt, bool Stale);

/// <param name="TicketFound">Algum item da integração entrou no foco (a chave existe numa fonte liberada à IDE e já sincronizada).</param>
/// <param name="Dependents">Quem usa os arquivos da evidência, do mais perto e firme ao mais longe e fraco (sem os testes).</param>
/// <param name="Tests">Os testes a rodar: os dos arquivos da evidência e os dos dependentes, à parte dos <paramref name="Dependents"/>.</param>
/// <param name="ImpactChecked">O mapa de dependentes respondeu para ao menos um arquivo da evidência.</param>
/// <param name="ImpactDepth">Os saltos que a travessia seguiu; zero quando o mapa não foi consultado.</param>
/// <param name="Cut">O que ficou fora das listas de dependentes e testes.</param>
/// <param name="Stale">O que mudou depois da indexação; <c>Checked</c> falso é "não conferido", não "nada mudou".</param>
/// <param name="BlindSpots">O que o mapa não enxerga. Nunca vem vazio: sem resposta do mapa, o ponto cego é o próprio motivo.</param>
/// <param name="OmittedCount">Quantos itens ficaram de fora ao todo; <paramref name="Omitted"/> traz os primeiros.</param>
public sealed record TaskContext(
    string ProjectId, string? TaskKey, string? RunId, string Role, string ContextVersion, int BudgetTokens, int UsedTokens, bool TicketFound,
    IReadOnlyList<TaskEvidence> Evidence, IReadOnlyList<TaskDependent> Dependents, IReadOnlyList<TaskDependent> Tests, bool ImpactChecked,
    int OmittedCount, IReadOnlyList<ContextDeliveryOmission> Omitted, IReadOnlyList<string> Limitations, int ImpactDepth, TaskImpactCut Cut, ReachStale Stale,
    IReadOnlyList<ReachBlindSpot> BlindSpots);

/// <summary>
/// O recorte do projeto para uma tarefa, para ir dentro do pedido ao agente: o pacote de desenvolvimento do ContextEngine com a chave do ticket como foco
/// (a mesma entrega que a IDE recebe de spock_context_bootstrap, registrada com a execução e a tarefa) e, para os arquivos que a evidência aponta,
/// o que o mapa estrutural diz de quem os usa, até dois saltos, e dos testes a rodar (o que spock_impact devolveria com depth e include tests), com a força de cada
/// caminho, o corte e os pontos cegos. Sem modelo: o mesmo índice e o mesmo orçamento dão o mesmo recorte.
/// </summary>
public sealed partial class TaskContextService(WorkspaceAuthorizer workspace, ContextEngine engine, ProjectImpact? impact = null)
{
    private readonly TaskImpactReader _impact = new(workspace, impact);

    public const string Client = "agent-handoff";

    // O pedido ao agente é um texto que a pessoa cola: o pacote entra por extração, então o orçamento é o do canal, não o de um prompt de modelo.
    public const int BudgetTokens = 3_000;
    public const int MaxEvidence = 5;
    public const int MaxImpactFiles = TaskImpactReader.MaxFiles;
    public const int MaxDependents = TaskImpactReader.MaxDependents;
    public const int MaxTests = TaskImpactReader.MaxTests;
    public const int MaxOmitted = 12;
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
        var mapped = await _impact.ReadAsync(projectId, evidence, limitations, ct);

        var omitted = package.Omitted.Concat(package.Skipped ?? []).Select(item => new ContextDeliveryOmission(item.Section, item.Ref, item.Code, item.Reason)).ToList();
        return new TaskContext(projectId, task?.TaskKey, task?.RunId, ContextRoles.NameOf(role), package.ContextVersion, package.BudgetTokens, package.UsedTokens,
            package.Items.Any(item => item.Section == "focus" && item.Source != "spock"), evidence, mapped.Dependents, mapped.Tests, mapped.Checked,
            omitted.Count, [.. omitted.Take(MaxOmitted)], limitations, mapped.Depth, mapped.Cut, mapped.Stale, mapped.BlindSpots);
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
        ["impactDepth"] = context.ImpactDepth,
        ["cut"] = new JsonObject { ["omitted"] = context.Cut.Omitted, ["dependents"] = context.Cut.Dependents, ["tests"] = context.Cut.Tests },
        ["stale"] = new JsonObject { ["checked"] = context.Stale.Checked, ["files"] = new JsonArray(context.Stale.Files.Select(file => (JsonNode)file).ToArray()) },
        ["blindSpots"] = new JsonArray(context.BlindSpots.Select(spot => (JsonNode)new JsonObject { ["kind"] = spot.Kind, ["detail"] = spot.Detail, ["where"] = spot.Where }).ToArray()),
        ["omittedCount"] = context.OmittedCount,
        ["omitted"] = new JsonArray(context.Omitted.Select(item => (JsonNode)new JsonObject
        {
            ["section"] = item.Section, ["ref"] = item.Ref, ["code"] = item.Code, ["reason"] = item.Reason
        }).ToArray()),
        ["limitations"] = new JsonArray(context.Limitations.Select(text => (JsonNode)text).ToArray())
    };

    private static JsonArray Dependents(IReadOnlyList<TaskDependent> items) => new(items.Select(item => (JsonNode)new JsonObject
    {
        ["path"] = item.Path, ["kind"] = item.Kind, ["line"] = item.Line, ["of"] = item.Of, ["distance"] = item.Distance, ["strength"] = item.Strength
    }).ToArray());
}
