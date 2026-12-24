using System.Text.Json.Nodes;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Protocol;

internal sealed class ModernizationObservationRequestHandler(ParityObservationService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.ModernizationObservation;

    public Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(method switch
    {
        ProtocolMethods.ModernizationParityObservation => Body(service.Read(p.Str("pairId"))),
        ProtocolMethods.ModernizationParityObserve => Body(service.Observe(
            p.Str("pairId"), p.Str("scenariosHash"), p.Str("legacyAssessmentId"), p.Str("modernAssessmentId"), p.StringList("confirmedScenarios"))),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    });

    private static JsonObject Body(ParityObservationState state) => new()
    {
        ["scenarios"] = state.Scenarios is { } proposal ? Scenarios(proposal) : null,
        ["observation"] = state.Observation is { } observation ? IntegrationJson.Node(observation) : null,
        ["current"] = state.Current
    };

    // Só o que a pessoa precisa para decidir: os passos de cada lado são os do plano que a avaliação do sistema mostra.
    private static JsonObject Scenarios(ParityScenarioProposal proposal) => new()
    {
        ["path"] = proposal.Path,
        ["valid"] = proposal.Valid,
        ["hash"] = proposal.Hash,
        ["scenarios"] = new JsonArray([.. (proposal.Set?.Scenarios ?? []).Select(scenario => (JsonNode)new JsonObject
        {
            ["id"] = scenario.Id,
            ["title"] = scenario.Title,
            ["legacyCapabilityId"] = scenario.Legacy,
            ["modernCapabilityId"] = scenario.Modern,
            ["steps"] = scenario.Steps.Count,
            ["writes"] = scenario.Writes?.Count ?? 0
        })]),
        ["problems"] = IntegrationJson.Node(proposal.Problems)
    };
}
