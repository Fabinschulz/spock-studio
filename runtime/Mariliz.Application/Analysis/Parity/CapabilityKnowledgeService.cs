using Mariliz.Application.Context;
using Mariliz.Application.Registry;

namespace Mariliz.Application.Analysis.Parity;

/// <param name="Path">A âncora como o Registro a guarda: um arquivo ou uma pasta.</param>
/// <param name="Files">Quantos arquivos do fecho a âncora toca.</param>
/// <param name="Sample">Os primeiros deles, na ordem do fecho (até <see cref="CapabilityKnowledgeService.MaxAnchorFiles"/>).</param>
/// <param name="Band">A faixa mais própria entre os arquivos tocados (<see cref="ClosureBands"/>).</param>
public sealed record CapabilityRuleAnchor(string Path, int Files, IReadOnlyList<string> Sample, string Band);

/// <summary>Uma regra de negócio aprovada que ancora no fecho da capacidade. O texto continua no Registro: aqui vai o id para buscá-lo.</summary>
/// <param name="Band">
/// A faixa mais própria entre as âncoras: <see cref="ClosureBands.Exclusive"/> é regra ancorada no que só esta capacidade alcança;
/// <see cref="ClosureBands.Core"/> é regra ancorada só no que quase toda capacidade alcança.
/// </param>
/// <param name="Anchors">Só as âncoras que tocam o fecho: é a evidência de que a regra pertence a ele.</param>
public sealed record CapabilityRule(string Id, string Title, DateTimeOffset? DecidedAt, string Band, IReadOnlyList<CapabilityRuleAnchor> Anchors);

/// <summary>
/// Uma capacidade candidata com as regras de negócio aprovadas que ancoram no fecho dela. A capacidade continua candidata: a regra é que foi aprovada.
/// Lista de regras vazia não é "capacidade sem regra": <see cref="BlindSpots"/> diz o que não entra e nunca vem vazio.
/// </summary>
/// <param name="Capability">Nulo quando o índice não tem capacidade para o ponto de entrada pedido (o ponto cego diz por quê).</param>
/// <param name="RulesCut">Quantas regras o teto deixou de fora.</param>
public sealed record CapabilityKnowledge(
    int? GraphRevision, CapabilityCandidate? Capability, IReadOnlyList<CapabilityRule> Rules, CapabilityCut RulesCut,
    IReadOnlyList<ReachBlindSpot> BlindSpots, ReachStale Stale);

/// <summary>
/// Junta à capacidade de um ponto de entrada as regras <c>business-rule</c> aprovadas (<c>valid</c>) do Registro que ancoram em arquivo do fecho ou em pasta
/// que contém arquivo do fecho. O motor é o dono do Registro, e por isso a junção é daqui e não do índice. Só lê: não aprova, não cria nem muda regra.
/// </summary>
public sealed class CapabilityKnowledgeService(ProjectStructureMap map, IKnowledgeStore registry)
{
    public const int MaxRules = 100;
    public const int MaxAnchorFiles = 10;

    public const string ApprovedRulesOnly = "approved_rules_only";
    public const string ClosureIncomplete = "closure_incomplete";
    public const string RulesUnavailable = "rules_unavailable";

    /// <summary>Nulo sem mapa (sem índice, sem runtime, fora do ar ou resposta fora do contrato), como as perguntas ao mapa.</summary>
    /// <param name="projectRoot">A pasta do projeto, para o mapa conferir o fecho com o arquivo de hoje.</param>
    public async Task<CapabilityKnowledge?> ReadAsync(string projectId, string entryPointId, CancellationToken ct, string? projectRoot = null)
    {
        // O fecho inteiro: uma regra ancorada num arquivo fora da lista não seria juntada.
        if (await map.CapabilityAsync(projectId, entryPointId, ct, CapabilityLimits.MaxFiles, projectRoot) is not { } found) return null;
        if (found.Items is not [var capability])
            return new CapabilityKnowledge(found.GraphRevision, null, [], new CapabilityCut(0, MaxRules), found.BlindSpots, found.Stale);
        if (capability.Detail is not { } detail) return null;

        var spots = new List<ReachBlindSpot>(found.BlindSpots)
        {
            new(ApprovedRulesOnly,
                "Só entram as regras de negócio aprovadas do Registro com âncora em arquivo do fecho ou em pasta que contém arquivo do fecho. Regra candidata, regra "
                + "sem âncora no fecho e regra que ninguém escreveu não aparecem: lista vazia não quer dizer capacidade sem regra. A âncora não é conferida com o "
                + "arquivo de hoje aqui; quem diz se a regra envelheceu é o Registro.",
                null)
        };
        var outside = detail.MembersCut.Omitted + capability.Closure.Cut.Omitted;
        if (outside > 0)
            spots.Add(new(ClosureIncomplete, $"O fecho não veio inteiro: {outside} arquivo(s) ficaram fora da lista, e regra ancorada só neles não aparece.", capability.Origin.File));

        var rules = Approved(projectId) is { } approved ? Anchored(approved, detail.Members) : null;
        if (rules is null)
            spots.Add(new(RulesUnavailable, "O Registro não pôde ser lido agora: nenhuma regra foi juntada, e isso não quer dizer capacidade sem regra.", null));
        IReadOnlyList<CapabilityRule> kept = [.. (rules ?? []).Take(MaxRules)];
        return new CapabilityKnowledge(found.GraphRevision, capability, kept, new CapabilityCut((rules?.Count ?? 0) - kept.Count, MaxRules), spots, found.Stale);
    }

    // Um arquivo do Registro travado agora não derruba a pergunta: a capacidade sai sem as regras e diz isso.
    private List<KnowledgeEntry>? Approved(string projectId)
    {
        try
        {
            return [.. registry.List(projectId).Where(entry => entry is { Kind: KnowledgeKinds.BusinessRule, State: KnowledgeStates.Valid })];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static List<CapabilityRule> Anchored(IReadOnlyList<KnowledgeEntry> approved, IReadOnlyList<ClosureMember> members) =>
    [
        .. approved.Select(entry => Rule(entry, members)).OfType<CapabilityRule>()
            .OrderBy(rule => ClosureBands.Order(rule.Band)).ThenByDescending(rule => rule.DecidedAt).ThenBy(rule => rule.Id, StringComparer.Ordinal)
    ];

    private static CapabilityRule? Rule(KnowledgeEntry entry, IReadOnlyList<ClosureMember> members)
    {
        var anchors = entry.Anchors.Select(anchor => Anchor(anchor, members)).OfType<CapabilityRuleAnchor>().ToList();
        return anchors.Count == 0 ? null : new CapabilityRule(entry.Id, entry.Title, entry.DecidedAt, Firmest(anchors.Select(anchor => anchor.Band)), anchors);
    }

    private static CapabilityRuleAnchor? Anchor(KnowledgeAnchor anchor, IReadOnlyList<ClosureMember> members)
    {
        var touched = members.Where(member => anchor.Touches(member.File)).ToList();
        return touched.Count == 0
            ? null
            : new CapabilityRuleAnchor(anchor.Path, touched.Count, [.. touched.Take(MaxAnchorFiles).Select(member => member.File)], Firmest(touched.Select(member => member.Band)));
    }

    private static string Firmest(IEnumerable<string> bands) => bands.MinBy(ClosureBands.Order)!;
}
