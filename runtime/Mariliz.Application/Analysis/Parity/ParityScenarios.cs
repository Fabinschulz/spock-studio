using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Analysis.Parity;

public static class ParityScenarioContract
{
    public const string Version = "parity.scenarios.v1";

    // O único ponto em que os dois lados diferem: o endereço de entrada da capacidade em cada aplicação. Todo o resto do cenário é o mesmo.
    public const string RouteMarker = "{{route}}";
}

public static class ParityScenarioProblems
{
    public const string Unreadable = "PARITY_SCENARIOS_UNREADABLE";
    public const string Empty = "PARITY_SCENARIOS_EMPTY";
    public const string Contract = "PARITY_SCENARIOS_CONTRACT";
    public const string Pair = "PARITY_SCENARIOS_PAIR";
    public const string Capability = "PARITY_SCENARIO_CAPABILITY";
    public const string Route = "PARITY_SCENARIO_ROUTE";
}

/// <summary>O endereço de entrada da capacidade em cada lado, a partir da raiz da aplicação. Entra no lugar de <see cref="ParityScenarioContract.RouteMarker"/>.</summary>
public sealed record ParityScenarioRoutes(string Legacy, string Modern);

/// <summary>
/// Um cenário de caixa-preta de um par de capacidades: os mesmos passos rodam no legado e no moderno. Os passos são os do plano de testes da
/// avaliação do sistema, com o mesmo vocabulário fechado.
/// </summary>
/// <param name="Legacy">O id da capacidade do legado, como a leitura da paridade o dá.</param>
/// <param name="Modern">O id da capacidade do moderno.</param>
public sealed record ParityScenario(string Id, string Title, string Legacy, string Modern, IReadOnlyList<PlanStep> Steps, IReadOnlyList<DeclaredWrite>? Writes = null,
    ParityScenarioRoutes? Routes = null);

public sealed record ParityScenarioSet(string Contract, string PairId, IReadOnlyList<ParityScenario> Scenarios);

/// <param name="Path">Relativo ao projeto moderno.</param>
/// <param name="Set">Os cenários conferidos; nulo quando o arquivo não é aceito.</param>
/// <param name="Hash">Dos dois planos normalizados e do par de capacidades de cada cenário; nulo junto com <paramref name="Set"/>.</param>
/// <param name="LegacyPlan">O plano que roda no legado: os mesmos cenários, com o endereço de entrada do legado.</param>
public sealed record ParityScenarioProposal(string Path, ParityScenarioSet? Set, string? Hash, AssessmentPlan? LegacyPlan, AssessmentPlan? ModernPlan,
    IReadOnlyList<PlanProblem> Problems)
{
    public bool Valid => Set is not null && Problems.Count == 0;
}

/// <summary>
/// Os cenários de caixa-preta que o agente da sessão gravou no projeto moderno do par. O motor não chamou modelo e não executa nada aqui: confere
/// o arquivo com o validador do plano de testes, uma vez para cada lado, e é esse par de planos que a pessoa manda executar.
/// </summary>
public static class ParityScenarioProposals
{
    private const int MaxCapabilityId = 700;

    public static string PathIn(IProjectFiles files) => HarnessNaming.Detect(files.FileExists, files.DirectoryExists).ParityScenarios;

    public static ParityScenarioProposal? Read(IProjectFiles files, string pairId)
    {
        var path = PathIn(files);
        var text = files.ReadText(path);
        if (text is null) return null;
        if (text.Length > AssessmentPlanProposals.MaxCharacters)
            return Rejected(path, ParityScenarioProblems.Unreadable, "scenarios", $"O arquivo passa de {AssessmentPlanProposals.MaxCharacters} caracteres.");

        ParityScenarioSet? set;
        try
        {
            set = JsonSerializer.Deserialize<ParityScenarioSet>(text, PlanJson.Strict);
        }
        catch (JsonException failure)
        {
            // Só o caminho do campo: o texto do erro pode trazer pedaços do arquivo.
            return Rejected(path, ParityScenarioProblems.Unreadable, failure.Path ?? "scenarios", "O arquivo não segue o formato dos cenários: JSON inválido, campo desconhecido, ausente ou de tipo errado.");
        }
        return Check(path, set, pairId);
    }

    internal static ParityScenarioProposal Check(string path, ParityScenarioSet? set, string pairId)
    {
        if (set?.Scenarios is not { Count: > 0 } declared)
            return Rejected(path, ParityScenarioProblems.Empty, "scenarios", "O arquivo precisa ter ao menos um cenário.");

        var problems = new List<PlanProblem>();
        if (set.Contract != ParityScenarioContract.Version)
            problems.Add(new PlanProblem(ParityScenarioProblems.Contract, "contract", $"O contrato dos cenários precisa ser {ParityScenarioContract.Version}."));
        if (set.PairId != pairId)
            problems.Add(new PlanProblem(ParityScenarioProblems.Pair, "pairId", "O arquivo é de outro par de modernização: pairId precisa ser o id deste par."));

        var scenarios = new List<ParityScenario>();
        for (var index = 0; index < declared.Count && index < PlanValidator.MaxScenarios; index++)
        {
            var at = $"scenarios[{index}]";
            if (declared[index] is not { } scenario)
            {
                problems.Add(new PlanProblem(PlanProblems.ScenarioInvalid, at, "Cenário vazio."));
                continue;
            }
            var legacy = CapabilityId(scenario.Legacy);
            var modern = CapabilityId(scenario.Modern);
            if (legacy is null || modern is null)
                problems.Add(new PlanProblem(ParityScenarioProblems.Capability, at, "legacy e modern são os ids das duas capacidades do par, como a leitura da paridade os dá."));
            problems.AddRange(RouteProblems(scenario, at));
            scenarios.Add(scenario with { Legacy = legacy ?? "", Modern = modern ?? "" });
        }

        // O mesmo validador do plano de testes confere o que vai rodar em cada lado: um problema que os dois lados têm igual é dito uma vez.
        var legacyCheck = PlanValidator.Check(Materialize(declared, scenario => scenario.Routes?.Legacy));
        var modernCheck = PlanValidator.Check(Materialize(declared, scenario => scenario.Routes?.Modern));
        problems.AddRange(legacyCheck.Problems);
        problems.AddRange(modernCheck.Problems.Except(legacyCheck.Problems));
        if (problems.Count > 0 || !legacyCheck.Accepted || !modernCheck.Accepted)
            return new ParityScenarioProposal(path, null, null, null, null, [.. problems.Take(PlanValidator.MaxProblems)]);

        var digest = new Digest(ParityScenarioContract.Version, pairId, legacyCheck.Hash!, modernCheck.Hash!, [.. scenarios.Select(scenario => new DigestScenario(scenario.Id, scenario.Legacy, scenario.Modern))]);
        return new ParityScenarioProposal(
            path, new ParityScenarioSet(ParityScenarioContract.Version, pairId, scenarios), Hashing.Sha256(JsonSerializer.Serialize(digest, IntegrationJson.Options)),
            legacyCheck.Plan, modernCheck.Plan, []);
    }

    private static IEnumerable<PlanProblem> RouteProblems(ParityScenario scenario, string at)
    {
        var steps = (scenario.Steps ?? []).Where(step => step is not null).ToList();
        var uses = steps.Any(step => step.Path == ParityScenarioContract.RouteMarker);
        var stray = steps.Any(step => (step.Path != ParityScenarioContract.RouteMarker && Marked(step.Path)) || Marked(step.Text) || Marked(step.Body) || Marked(step.Target?.Value))
            || (scenario.Writes ?? []).Any(write => Marked(write?.Path));
        if (stray)
            yield return new PlanProblem(ParityScenarioProblems.Route, at, $"O marcador {ParityScenarioContract.RouteMarker} só vale como o campo path inteiro de um passo.");
        var declared = !string.IsNullOrWhiteSpace(scenario.Routes?.Legacy) && !string.IsNullOrWhiteSpace(scenario.Routes?.Modern);
        if (uses && !declared)
            yield return new PlanProblem(ParityScenarioProblems.Route, $"{at}.routes", $"O cenário usa {ParityScenarioContract.RouteMarker} e não declara em routes o endereço de entrada no legado e no moderno.");
        if (!uses && scenario.Routes is not null)
            yield return new PlanProblem(ParityScenarioProblems.Route, $"{at}.routes", $"O cenário declara routes e nenhum passo usa {ParityScenarioContract.RouteMarker}: os dois lados rodariam o mesmo endereço.");
    }

    private static bool Marked(string? text) => text is not null && text.Contains(ParityScenarioContract.RouteMarker, StringComparison.Ordinal);

    private static AssessmentPlan Materialize(IReadOnlyList<ParityScenario> scenarios, Func<ParityScenario, string?> route) => new(
        PlanContract.Version,
        [
            .. scenarios.Where(scenario => scenario is not null).Select(scenario => new PlanScenario(
                scenario.Id, scenario.Title,
                [.. (scenario.Steps ?? []).Select(step => step?.Path == ParityScenarioContract.RouteMarker && !string.IsNullOrWhiteSpace(route(scenario)) ? step with { Path = route(scenario)!.Trim() } : step!)],
                scenario.Writes))
        ]);

    private static string? CapabilityId(string? value)
    {
        var id = value?.Trim() ?? "";
        return id.Length is > 0 and <= MaxCapabilityId && !id.Any(char.IsControl) ? id : null;
    }

    private static ParityScenarioProposal Rejected(string path, string code, string where, string message) =>
        new(path, null, null, null, null, [new PlanProblem(code, where, message)]);

    private sealed record Digest(string Contract, string PairId, string LegacyPlan, string ModernPlan, IReadOnlyList<DigestScenario> Scenarios);

    private sealed record DigestScenario(string Id, string Legacy, string Modern);
}

/// <summary>Lê os cenários gravados no projeto moderno de um par. Só lê.</summary>
public sealed class ParityScenarioReader(WorkspaceAuthorizer workspace, IProjectFilesFactory files)
{
    public ParityScenarioProposal? Read(ModernizationPair pair) => ParityScenarioProposals.Read(files.Open(workspace.RequireRoot(pair.ModernProjectId)), pair.Id);
}
