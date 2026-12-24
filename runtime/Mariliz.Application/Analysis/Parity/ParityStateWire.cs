using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Match = Mariliz.Application.Analysis.Parity.ParityMatchWire;
using Wire = Mariliz.Application.Analysis.Parity.ParitySpaceWire;

namespace Mariliz.Application.Analysis.Parity;

// Leitor estrito: campo fora do contrato recusa a resposta inteira, e cada invariante do estado é conferido aqui de novo. É o que impede um
// "validado" sem cenário observado, um candidato de sustentar presença e um percentual de chegar a quem chama por um campo a mais.
internal static partial class ParityStateWire
{
    public const string StartSchema = "ai.parity.state.start.v1";
    public const string AckSchema = "ai.parity.state.ack.v1";
    public const int MaxDeclarations = 2000;
    private const int MaxListed = 50;

    internal const string BehaviorNotObserved = "behavior_not_observed";
    internal const string BehaviorByScenario = "behavior_by_scenario";

    // O motor não lê dependência nem regra, e não manda nenhuma das duas: a resposta tem de dizer as duas como ponto cego. O comportamento tem o
    // seu ponto cego nos dois casos: sem cenário mandado, que nada foi observado; com cenário, que só o que os cenários exercitam foi.
    internal static readonly string[] FixedBlindSpots = [.. Match.FixedBlindSpots, "dependencies_not_read", "rules_not_read", "missing_by_calls"];

    private static readonly string[] Completed =
    [
        "schema", "parityId", "pairId", "action", "status", "generatedAt", "sides", "space", "matching", "rules", "summary", "items", "modernOnly", "declarations", "cut",
        "blindSpots", "limitations"
    ];

    private static readonly string[] Failed = ["schema", "parityId", "pairId", "action", "status", "failure", "generatedAt"];
    private static readonly string[] DependencyKinds = ["package", "service", "table", "queue"];
    private static readonly string[] Verdicts = [ParityVerdicts.Confirm, ParityVerdicts.Refuse];
    private static readonly string[] ByConfidence = [.. Match.Classes, "none"];
    private static readonly string[] DeclarationCounts = ["received", .. ParityDeclarationEffects.All];

    /// <summary>O pedido leva só o que decide: o motivo que a pessoa escreveu fica no motor.</summary>
    /// <param name="observed">Os cenários observados nos dois lados, por par de capacidades; nulo quando nenhum foi, e então o campo não vai.</param>
    public static JsonObject Request(string parityId, ModernizationPair pair, string knowledgeRoot, int limit, IReadOnlyList<ParityDeclaration> inForce,
        IReadOnlyList<ParityObservedFact>? observed = null)
    {
        var request = Wire.Request(parityId, pair, ParityMatchActions.Read, knowledgeRoot);
        request["schema"] = StartSchema;
        request["limit"] = limit;
        request["declarations"] = new JsonArray([.. inForce.Select(item => (JsonNode)new JsonObject
        {
            ["id"] = item.Id,
            ["verdict"] = item.Verdict,
            [ParityRoles.Legacy] = item.LegacyCapabilityId,
            [ParityRoles.Modern] = item.ModernCapabilityId
        })]);
        if (observed is not null)
        {
            request["observations"] = new JsonArray([.. observed.Select(item => (JsonNode)new JsonObject
            {
                [ParityRoles.Legacy] = item.Legacy,
                [ParityRoles.Modern] = item.Modern,
                ["passed"] = item.Passed,
                ["failed"] = item.Failed
            })]);
        }
        return request;
    }

    public static ParityStateReport Read(JsonObject ack, string parityId, ModernizationPair pair, int limit, IReadOnlyList<ParityDeclaration> inForce,
        IReadOnlyList<ParityObservedFact>? observed = null)
    {
        if (ack.Text("schema") != AckSchema || ack.Text("parityId") != parityId || ack.Text("pairId") != pair.Id) throw Match.Invalid();
        switch (ack.Text("status"))
        {
            case "rejected":
                throw new EngineException("PARITY_STATE_REJECTED", "O runtime de IA recusou o pedido dos estados de paridade do par.");
            case "failed":
                Match.Only(ack, Failed);
                if (ack.Text("action") != ParityMatchActions.Read || ack.Text("failure").Length == 0) throw Match.Invalid();
                return Unknown(pair, limit, answered: true, Wire.Code(ack.Text("failure")),
                    "O arquivo do espaço de comparação deste par não pôde ser lido. Calcular a paridade de novo o refaz.");
            case "completed" or "completed_with_limitations":
                break;
            default:
                throw Match.Invalid();
        }

        Match.Only(ack, Completed);
        if (ack.Text("action") != ParityMatchActions.Read) throw Match.Invalid();
        var sides = Wire.Section(ack, "sides");
        var matching = Match.Matching(Wire.Section(ack, "matching"));
        var space = Wire.Space(Wire.Section(ack, "space"));
        var rules = Wire.Count(ack["rules"]);
        var blindSpots = Match.List(ack, "blindSpots", Match.MaxSpots).Select(Wire.BlindSpot).ToList();
        var limitations = Match.List(ack, "limitations", Match.MaxLimitations).Select(Wire.Limitation).ToList();
        var sent = observed?.ToDictionary(item => (item.Legacy, item.Modern), item => new ParityObserved(item.Passed, item.Failed));
        var summary = Match.Nullable(ack["summary"]) is { } found ? Summary(found, sent is not null) : null;
        var items = Match.List(ack, "items", Match.MaxLimit).Select(item => Item(item, sent)).ToList();
        var modernOnly = Match.List(ack, "modernOnly", Match.MaxLimit).Select(Match.Capability).ToList();
        var declarations = Match.List(ack, "declarations", MaxDeclarations).Select(Effect).ToList();
        var cut = Cut(Wire.Section(ack, "cut"));

        if (rules < 1 || FixedBlindSpots.Any(kind => blindSpots.All(spot => spot.Kind != kind))) throw Match.Invalid();
        // Exatamente um dos dois: uma resposta que diz "nada foi observado" com cenário mandado, ou o contrário, é de outro pedido.
        if (blindSpots.Count(spot => spot.Kind == (sent is null ? BehaviorNotObserved : BehaviorByScenario)) != 1
            || blindSpots.Any(spot => spot.Kind == (sent is null ? BehaviorByScenario : BehaviorNotObserved))) throw Match.Invalid();
        // Este pedido só lê: um casamento calculado por ele é resposta fora do contrato.
        if (matching.Change != ParityMatchChanges.None) throw Match.Invalid();
        // "completed" quer dizer sem ressalva: com limitação o estado tem de dizer.
        if (ack.Text("status") == "completed" != (limitations.Count == 0)) throw Match.Invalid();
        if (cut.Limit != limit || items.Count > limit || modernOnly.Count > limit) throw Match.Invalid();
        if (matching.Valid)
        {
            if (summary is null || !space.Valid) throw Match.Invalid();
            // Cada declaração mandada volta com o que fez, na mesma ordem: uma a mais ou a menos é resposta de outro pedido.
            if (!declarations.Select(item => item.Id).SequenceEqual(inForce.Select(item => item.Id))) throw Match.Invalid();
            if (summary.Capabilities != items.Count + cut.Items || summary.ModernOnly != modernOnly.Count + cut.ModernOnly) throw Match.Invalid();
            if (summary.Declarations.Received != declarations.Count) throw Match.Invalid();
        }
        else if (summary is not null || items.Count + modernOnly.Count + declarations.Count > 0 || limitations.Count == 0)
        {
            throw Match.Invalid();
        }

        return new ParityStateReport(
            pair.Id, true, Wire.Clip(ack.Text("generatedAt"), 40),
            Wire.Side(Wire.Section(sides, ParityRoles.Legacy), pair.LegacyProjectId),
            Wire.Side(Wire.Section(sides, ParityRoles.Modern), pair.ModernProjectId),
            space, matching, rules, summary, items, modernOnly, declarations, cut, blindSpots, limitations);
    }

    /// <summary>O relatório de quando nada pôde ser lido: os estados ficam "unknown" e o motivo vai dito, nunca uma lista vazia que pareça "nada foi migrado".</summary>
    public static ParityStateReport Unknown(ModernizationPair pair, int limit, bool answered, string code, string message)
    {
        var space = Wire.Unknown(pair, ParityMatchActions.Read, answered, code, message);
        return new ParityStateReport(
            pair.Id, answered, null, space.Legacy, space.Modern, space.Space, new ParityMatching(ParityMatchStates.Unknown, ParityMatchChanges.None, null, 0), 0, null,
            [], [], [], new ParityStateCut(limit, 0, 0),
            [new ParityBlindSpot("nothing_read", "Nada foi lido dos dois índices nem do casamento guardado: esta resposta não diz nada sobre o par, nem que falta migrar, nem que já foi migrado.", null)],
            space.Limitations);
    }

    private static ParityStateItem Item(JsonObject item, IReadOnlyDictionary<(string Legacy, string Modern), ParityObserved>? sent)
    {
        Match.Only(item,
        [
            "capability", "state", "validation", "reason", "confidence", "sustainedBy", "contested", "declaration", "observed", "counterparts", "missing", "dependencies",
            "rules"
        ]);
        var capability = Match.Capability(Wire.Section(item, "capability"));
        var state = Wire.Closed(item.Text("state"), ParityStates.All);
        var validation = Match.Optional(item["validation"], 20);
        var reason = Wire.Closed(item.Text("reason"), ParityStateReasons.All);
        var confidence = Match.Optional(item["confidence"], 20);
        var sustainedBy = Wire.Closed(item.Text("sustainedBy"), ParitySustainedBy.All);
        var declaration = Match.Optional(item["declaration"], 20);
        var observed = Observed(Wire.Section(item, "observed"));
        var counterparts = Match.List(item, "counterparts", Match.MaxLimit).Select(Counterpart).ToList();
        var missing = Match.Exact(Wire.Section(item, "missing"), ["calls", "truncated"]);
        var calls = Match.List(missing, "calls", Match.MaxListed).Select(Match.Call).ToList();
        var dependencies = Match.List(item, "dependencies", MaxListed).Select(Dependency).ToList();
        var rules = Wire.Strings(item["rules"]).Take(MaxListed).Select(rule => Wire.Clip(rule, 80)).ToList();

        // O motor não manda dependência nem regra: um estado que só existe com esses fatos é resposta fora do contrato deste pedido.
        if (ParityStates.NotRead.Contains(state) || dependencies.Count + rules.Count > 0) throw Match.Invalid();
        // Cada par volta com o cenário que o motor mandou para ele, e só com esse: sem cenário mandado, nenhum par traz cenário. A capacidade soma
        // os cenários dos pares que a sustentam.
        if (!counterparts.Select(pair => pair.Observed).SequenceEqual(counterparts.Select(pair => sent?.GetValueOrDefault((capability.Id, pair.Modern.Id))))) throw Match.Invalid();
        var sustaining = counterparts.Where(pair => pair.Role == ParityCounterpartRoles.Sustains && pair.Observed is not null).Select(pair => pair.Observed!).ToList();
        if (observed != new ParityObserved(sustaining.Sum(found => found.Passed), sustaining.Sum(found => found.Failed))) throw Match.Invalid();
        // Verde num lado e vermelho no outro tira a presença, e só isso dá "comportamento diferente". Só cenário verde nos dois lados valida, e
        // só onde nenhum diverge: sem cenário observado nada sai validado.
        var diverged = sustaining.Any(found => found.Failed > 0);
        if (state == ParityStates.DifferentBehavior != (diverged && reason == ParityStateReasons.ScenarioFailed)) throw Match.Invalid();
        if (state is ParityStates.Implemented or ParityStates.Partial && (diverged || validation == ParityValidations.Validated != (observed.Passed > 0))) throw Match.Invalid();
        if (state == ParityStates.Replaced && validation != ParityValidations.NotValidated) throw Match.Invalid();
        if (sustainedBy == ParitySustainedBy.Behavior != (state == ParityStates.DifferentBehavior || validation == ParityValidations.Validated)) throw Match.Invalid();
        if (validation is not null && !ParityValidations.All.Contains(validation)) throw Match.Invalid();
        // A validação anda junto com o estado que afirma presença, e só com ele.
        if (ParityStates.Present.Contains(state) != (validation is not null)) throw Match.Invalid();
        if (confidence is not null && !Match.Classes.Contains(confidence)) throw Match.Invalid();
        if (confidence is null != (reason == ParityStateReasons.NoCounterpart)) throw Match.Invalid();
        if (declaration is not null && !DeclarationPattern().IsMatch(declaration)) throw Match.Invalid();
        // Substituído e não aplicável só saem de declaração da pessoa sobre a capacidade.
        if (state is ParityStates.Replaced or ParityStates.NotApplicable != (declaration is not null)) throw Match.Invalid();
        if (declaration is not null && sustainedBy != ParitySustainedBy.Declaration) throw Match.Invalid();
        // Presença no destino exige um par que sustente: classe ambígua e par recusado nunca sustentam.
        if (state is ParityStates.Implemented or ParityStates.Partial && counterparts.All(pair => pair.Role != ParityCounterpartRoles.Sustains)) throw Match.Invalid();
        if (state == ParityStates.Partial != (calls.Count > 0) || state == ParityStates.Partial != (reason == ParityStateReasons.CallsUncovered)) throw Match.Invalid();
        if (state == ParityStates.NotImplemented && counterparts.Any(pair => pair.Role != ParityCounterpartRoles.Refused)) throw Match.Invalid();
        if (state == ParityStates.NotImplemented && sustainedBy == ParitySustainedBy.None != (counterparts.Count == 0)) throw Match.Invalid();
        if (state == ParityStates.NeedsHumanValidation && counterparts.Count == 0) throw Match.Invalid();

        return new ParityStateItem(
            capability, state, validation, reason, confidence, sustainedBy, Flag(item["contested"]), declaration, observed,
            counterparts, new ParityMissing(calls, Flag(missing["truncated"])), dependencies, rules);
    }

    private static ParityCounterpart Counterpart(JsonObject pair)
    {
        Match.Only(pair, ["modern", "correspondence", "kind", "role", "confidence", "basis", "declaration", "verdict", "observed", "evidence", "notCompared"]);
        var correspondence = Match.Optional(pair["correspondence"], 20);
        var kind = Wire.Closed(pair.Text("kind"), ParityCounterpartKinds.All);
        var role = Wire.Closed(pair.Text("role"), ParityCounterpartRoles.All);
        var declaration = Match.Optional(pair["declaration"], 20);
        var verdict = Match.Optional(pair["verdict"], 20);
        var evidence = Match.Exact(Wire.Section(pair, "evidence"), ["for", "against"]);
        var pro = Match.List(evidence, "for", Match.MaxEvidence).Select(Match.Evidence).ToList();
        var declared = kind == ParityCounterpartKinds.Declared;

        if (verdict is not null && !Verdicts.Contains(verdict)) throw Match.Invalid();
        if (declaration is null != (verdict is null) || (declaration is not null && !DeclarationPattern().IsMatch(declaration))) throw Match.Invalid();
        if (correspondence is null != declared || (correspondence is not null && !CorrespondencePattern().IsMatch(correspondence))) throw Match.Invalid();
        // O par que só a pessoa apontou existe pela confirmação dela e não traz evidência do casamento; o do casamento sempre traz.
        if (declared ? verdict != ParityVerdicts.Confirm || pro.Count > 0 : pro.Count == 0) throw Match.Invalid();
        if (role == ParityCounterpartRoles.Refused != (verdict == ParityVerdicts.Refuse)) throw Match.Invalid();
        // Só sustenta o que o contrato casou ou o que a pessoa confirmou: conflito, grupo e candidato sem confirmação ficam abertos.
        if (role == ParityCounterpartRoles.Sustains != (verdict == ParityVerdicts.Confirm || (verdict is null && kind == ParityCorrespondenceKinds.Matched))) throw Match.Invalid();

        return new ParityCounterpart(
            Match.Capability(Wire.Section(pair, ParityRoles.Modern)), correspondence, kind, role, Wire.Closed(pair.Text("confidence"), Match.Classes),
            Match.Distinct(pair["basis"], ParityEvidenceKinds.All), declaration, verdict,
            Match.Nullable(pair["observed"]) is { } observed ? Observed(observed) : null,
            pro, Match.List(evidence, "against", Match.MaxEvidence).Select(Match.Evidence).ToList(), Match.Distinct(pair["notCompared"], Match.NotComparedReasons));
    }

    private static ParityObserved Observed(JsonObject observed)
    {
        Match.Only(observed, ["passed", "failed"]);
        return new ParityObserved(Wire.Count(observed["passed"]), Wire.Count(observed["failed"]));
    }

    private static ParityDependency Dependency(JsonObject dependency)
    {
        Match.Only(dependency, ["kind", "name", "confidence"]);
        return new ParityDependency(Wire.Closed(dependency.Text("kind"), DependencyKinds), Wire.Clip(dependency.Text("name"), 200), Wire.Closed(dependency.Text("confidence"), Match.Classes));
    }

    private static ParityStateSummary Summary(JsonObject summary, bool observed)
    {
        Match.Only(summary, ["capabilities", "byState", "byEvidence", "byConfidence", "contested", "declarations", "modernOnly"]);
        var states = Match.Exact(Wire.Section(summary, "byState"), ParityStates.All);
        var byState = ParityStates.All.Select(state => StateCount(state, Wire.Section(states, state), observed)).ToList();
        var declarations = Match.Exact(Wire.Section(summary, "declarations"), DeclarationCounts);
        var capabilities = Wire.Count(summary["capabilities"]);
        var byEvidence = Counts(Wire.Section(summary, "byEvidence"), ParitySustainedBy.All);
        var byConfidence = Counts(Wire.Section(summary, "byConfidence"), ByConfidence);
        var counts = new ParityDeclarationCounts(
            Wire.Count(declarations["received"]), Wire.Count(declarations[ParityDeclarationEffects.Applied]), Wire.Count(declarations[ParityDeclarationEffects.Idle]),
            Wire.Count(declarations[ParityDeclarationEffects.Overridden]), Wire.Count(declarations[ParityDeclarationEffects.Orphaned]));

        // As três distribuições contam as mesmas capacidades: uma soma diferente é contagem inventada.
        if (byState.Sum(item => item.Total) != capabilities || byEvidence.Sum(item => item.Count) != capabilities || byConfidence.Sum(item => item.Count) != capabilities)
            throw Match.Invalid();
        if (counts.Applied + counts.Idle + counts.Overridden + counts.Orphaned != counts.Received) throw Match.Invalid();
        return new ParityStateSummary(capabilities, byState, byEvidence, byConfidence, Wire.Count(summary["contested"]), counts, Wire.Count(summary["modernOnly"]));
    }

    private static ParityStateCount StateCount(string state, JsonObject count, bool observed)
    {
        Match.Only(count, ["total", "validated", "notValidated"]);
        var found = new ParityStateCount(state, Wire.Count(count["total"]), Wire.Count(count["validated"]), Wire.Count(count["notValidated"]));
        var present = ParityStates.Present.Contains(state);
        // A validação só é contada onde o estado afirma presença, e toda capacidade presente é contada num dos dois lados dela.
        if (found.Validated + found.NotValidated != (present ? found.Total : 0)) throw Match.Invalid();
        // Sem cenário mandado nada sai validado nem como comportamento diferente; o substituído vem só da declaração, e ela não valida.
        if (found.Validated > 0 && (!observed || state == ParityStates.Replaced)) throw Match.Invalid();
        if (found.Total > 0 && (ParityStates.NotRead.Contains(state) || (state == ParityStates.DifferentBehavior && !observed))) throw Match.Invalid();
        return found;
    }

    private static List<ParityCount> Counts(JsonObject counts, string[] names)
    {
        var exact = Match.Exact(counts, names);
        return [.. names.Select(name => new ParityCount(name, Wire.Count(exact[name])))];
    }

    private static ParityDeclarationEffect Effect(JsonObject item)
    {
        Match.Only(item, ["id", "effect", "missing"]);
        var effect = Wire.Closed(item.Text("effect"), ParityDeclarationEffects.All);
        var missing = Match.Distinct(item["missing"], Wire.Roles);
        if (!DeclarationPattern().IsMatch(item.Text("id")) || effect == ParityDeclarationEffects.Orphaned != (missing.Count > 0)) throw Match.Invalid();
        return new ParityDeclarationEffect(item.Text("id"), effect, missing);
    }

    private static ParityStateCut Cut(JsonObject cut)
    {
        Match.Only(cut, ["limit", "items", "modernOnly"]);
        return new ParityStateCut(Wire.Count(cut["limit"]), Wire.Count(cut["items"]), Wire.Count(cut["modernOnly"]));
    }

    private static bool Flag(JsonNode? node) => node is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : throw Match.Invalid();

    [GeneratedRegex(@"^pdc-[0-9a-f]{12}\z")]
    private static partial Regex DeclarationPattern();

    [GeneratedRegex(@"^cor-[0-9a-f]{12}\z")]
    private static partial Regex CorrespondencePattern();
}
