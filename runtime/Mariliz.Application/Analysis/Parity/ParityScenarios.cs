using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Analysis.Parity;

public static class ParityScenarioContract
{
    public const string Version = "parity.scenarios.v2";

    // A versão anterior não tem sideSteps: os dois lados rodam os mesmos passos. Um arquivo dela continua lido como está, com o mesmo hash.
    public const string Previous = "parity.scenarios.v1";

    // O endereço de entrada da capacidade em cada aplicação. Vale como o campo path inteiro de um passo, comum ou de um lado só.
    public const string RouteMarker = "{{route}}";

    public static bool Known(string? contract) => contract is Version or Previous;
}

public static class ParityScenarioProblems
{
    public const string Unreadable = "PARITY_SCENARIOS_UNREADABLE";
    public const string Empty = "PARITY_SCENARIOS_EMPTY";
    public const string Contract = "PARITY_SCENARIOS_CONTRACT";
    public const string Pair = "PARITY_SCENARIOS_PAIR";
    public const string Capability = "PARITY_SCENARIO_CAPABILITY";
    public const string Route = "PARITY_SCENARIO_ROUTE";
    public const string SideSteps = "PARITY_SCENARIO_SIDE_STEPS";
}

/// <summary>O endereço de entrada da capacidade em cada lado, a partir da raiz da aplicação. Entra no lugar de <see cref="ParityScenarioContract.RouteMarker"/>.</summary>
public sealed record ParityScenarioRoutes(string Legacy, string Modern);

/// <summary>
/// O caminho até a capacidade em cada lado, quando ele não é o mesmo: passos de ação que rodam antes dos passos comuns, só naquele lado. Nenhum
/// deles é expectativa: o que o cenário afirma fica nos passos comuns, iguais nos dois lados, e é isso que faz dele o mesmo cenário.
/// </summary>
public sealed record ParityScenarioSideSteps(IReadOnlyList<PlanStep>? Legacy = null, IReadOnlyList<PlanStep>? Modern = null);

/// <summary>
/// Um cenário de caixa-preta de um par de capacidades. Os passos comuns rodam iguais no legado e no moderno e trazem todas as expectativas; o
/// caminho até elas pode ser de cada lado. Os passos são os do plano de testes da avaliação do sistema, com o mesmo vocabulário fechado.
/// </summary>
/// <param name="Legacy">O id da capacidade do legado, como a leitura da paridade o dá.</param>
/// <param name="Modern">O id da capacidade do moderno.</param>
public sealed record ParityScenario(string Id, string Title, string Legacy, string Modern, IReadOnlyList<PlanStep> Steps, IReadOnlyList<DeclaredWrite>? Writes = null,
    ParityScenarioRoutes? Routes = null, ParityScenarioSideSteps? SideSteps = null)
{
    /// <summary>Quantos passos do plano de um lado são só dele: os primeiros, antes dos comuns.</summary>
    public int OwnSteps(string role) => (role == ParityRoles.Legacy ? SideSteps?.Legacy : SideSteps?.Modern)?.Count ?? 0;
}

public sealed record ParityScenarioSet(string Contract, string PairId, IReadOnlyList<ParityScenario> Scenarios);

/// <param name="Path">Relativo ao projeto moderno.</param>
/// <param name="Set">Os cenários conferidos; nulo quando o arquivo não é aceito.</param>
/// <param name="Hash">Dos dois planos normalizados e do par de capacidades de cada cenário; nulo junto com <paramref name="Set"/>.</param>
/// <param name="LegacyPlan">O plano que roda no legado: os mesmos cenários, com o caminho e o endereço de entrada do legado.</param>
public sealed record ParityScenarioProposal(string Path, ParityScenarioSet? Set, string? Hash, AssessmentPlan? LegacyPlan, AssessmentPlan? ModernPlan,
    IReadOnlyList<PlanProblem> Problems)
{
    public bool Valid => Set is not null && Problems.Count == 0;
}

/// <summary>
/// Os cenários de caixa-preta que o agente da sessão gravou no projeto moderno do par. O motor não chamou modelo e não executa nada aqui: confere
/// o arquivo com o validador do plano de testes, uma vez para cada lado, e é esse par de planos que a pessoa manda executar.
/// </summary>
public static partial class ParityScenarioProposals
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
        if (!ParityScenarioContract.Known(set.Contract))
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
            problems.AddRange(SideStepProblems(scenario, at, set.Contract));
            scenarios.Add(scenario with { Legacy = legacy ?? "", Modern = modern ?? "" });
        }

        // O mesmo validador do plano de testes confere o que vai rodar em cada lado: um problema que os dois lados têm igual é dito uma vez.
        var legacyCheck = PlanValidator.Check(Materialize(declared, ParityRoles.Legacy));
        var modernCheck = PlanValidator.Check(Materialize(declared, ParityRoles.Modern));
        var legacyProblems = legacyCheck.Problems.Select(problem => Located(problem, declared, ParityRoles.Legacy)).ToList();
        problems.AddRange(legacyProblems);
        problems.AddRange(modernCheck.Problems.Select(problem => Located(problem, declared, ParityRoles.Modern)).Except(legacyProblems));
        if (problems.Count > 0 || !legacyCheck.Accepted || !modernCheck.Accepted)
            return new ParityScenarioProposal(path, null, null, null, null, [.. problems.Take(PlanValidator.MaxProblems)]);

        // O contrato do arquivo entra no hash como veio: o arquivo da versão anterior continua com o hash que a pessoa já aprovou.
        var digest = new Digest(set.Contract, pairId, legacyCheck.Hash!, modernCheck.Hash!, [.. scenarios.Select(scenario => new DigestScenario(scenario.Id, scenario.Legacy, scenario.Modern))]);
        return new ParityScenarioProposal(
            path, new ParityScenarioSet(set.Contract, pairId, scenarios), Hashing.Sha256(JsonSerializer.Serialize(digest, IntegrationJson.Options)),
            legacyCheck.Plan, modernCheck.Plan, []);
    }

    private static IReadOnlyList<PlanStep> Own(ParityScenario scenario, string role) => (role == ParityRoles.Legacy ? scenario.SideSteps?.Legacy : scenario.SideSteps?.Modern) ?? [];

    // O que só um lado tem é o caminho até a capacidade. Se um passo de um lado pudesse afirmar algo, os dois lados deixariam de ser julgados pela mesma coisa.
    private static IEnumerable<PlanProblem> SideStepProblems(ParityScenario scenario, string at, string contract)
    {
        if (scenario.SideSteps is null) yield break;
        if (contract == ParityScenarioContract.Previous)
        {
            yield return new PlanProblem(ParityScenarioProblems.SideSteps, $"{at}.sideSteps", $"sideSteps existe a partir de {ParityScenarioContract.Version}: troque o contrato do arquivo.");
            yield break;
        }
        if (Own(scenario, ParityRoles.Legacy).Count + Own(scenario, ParityRoles.Modern).Count == 0)
            yield return new PlanProblem(ParityScenarioProblems.SideSteps, $"{at}.sideSteps", "O cenário declara sideSteps sem passo em nenhum dos lados.");
        foreach (var role in new[] { ParityRoles.Legacy, ParityRoles.Modern })
        {
            var own = Own(scenario, role);
            for (var index = 0; index < own.Count; index++)
            {
                if (own[index] is { Kind: { } kind } && StepKinds.IsExpectation(kind))
                    yield return new PlanProblem(ParityScenarioProblems.SideSteps, $"{at}.sideSteps.{role}[{index}]",
                        $"O passo {kind} é uma expectativa: o que o cenário afirma fica em steps, igual nos dois lados. Em sideSteps só cabem passos de caminho (open, click, fill, select, check, press).");
            }
        }
    }

    // O validador vê o plano de um lado já montado, com os passos daquele lado na frente: o lugar do problema volta para o campo do arquivo.
    private static PlanProblem Located(PlanProblem problem, IReadOnlyList<ParityScenario> declared, string role)
    {
        var match = StepPlace().Match(problem.Where);
        if (!match.Success) return problem;
        var scenario = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var step = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        if (scenario >= declared.Count || declared[scenario] is not { } item) return problem;
        var own = Own(item, role).Count;
        return problem with
        {
            Where = step < own
                ? $"scenarios[{scenario}].sideSteps.{role}[{step}]{match.Groups[3].Value}"
                : $"scenarios[{scenario}].steps[{step - own}]{match.Groups[3].Value}"
        };
    }

    [GeneratedRegex(@"\Ascenarios\[(\d+)\]\.steps\[(\d+)\](.*)\z", RegexOptions.Singleline)]
    private static partial Regex StepPlace();

    private static IEnumerable<PlanProblem> RouteProblems(ParityScenario scenario, string at)
    {
        var steps = (scenario.Steps ?? []).Concat(Own(scenario, ParityRoles.Legacy)).Concat(Own(scenario, ParityRoles.Modern)).Where(step => step is not null).ToList();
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

    // O plano de um lado: o caminho daquele lado e depois os passos comuns, com o endereço de entrada dele no lugar do marcador.
    private static AssessmentPlan Materialize(IReadOnlyList<ParityScenario> scenarios, string role) => new(
        PlanContract.Version,
        [
            .. scenarios.Where(scenario => scenario is not null).Select(scenario =>
            {
                var route = role == ParityRoles.Legacy ? scenario.Routes?.Legacy : scenario.Routes?.Modern;
                return new PlanScenario(
                    scenario.Id, scenario.Title,
                    [.. Own(scenario, role).Concat(scenario.Steps ?? []).Select(step => step?.Path == ParityScenarioContract.RouteMarker && !string.IsNullOrWhiteSpace(route) ? step with { Path = route.Trim() } : step!)],
                    scenario.Writes);
            })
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
