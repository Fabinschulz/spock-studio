using System.Text.Json.Nodes;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Assessment.Data;

namespace Mariliz.Application.Protocol;

internal sealed class ModernizationObservationRequestHandler(ParityObservationService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.ModernizationObservation;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.ModernizationParityObservation => Body(service.Read(p.Str("pairId"))),
        ProtocolMethods.ModernizationParityScenarios => Review(await service.ReviewAsync(p.Str("pairId"), ct)),
        ProtocolMethods.ModernizationParityObserve => Body(service.Observe(
            p.Str("pairId"), p.Str("scenariosHash"), p.Str("legacyAssessmentId"), p.Str("modernAssessmentId"), p.StringList("confirmedScenarios"),
            new ParityDataApprovals(Data(p, ParityRoles.Legacy), Data(p, ParityRoles.Modern)))),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    // A aprovação do plano de dados de teste de cada lado vem separada, como em quality.assessment.run: outra impressão, outra decisão da pessoa.
    private static DataApproval? Data(RequestParams p, string role) =>
        p.OptionalStr($"{role}DataPlanHash") is { } hash ? new DataApproval(hash, p.Flag($"{role}AcceptSharedData")) : null;

    private static JsonObject Body(ParityObservationState state) => new()
    {
        ["scenarios"] = state.Scenarios is { } proposal ? Scenarios(proposal) : null,
        ["observation"] = state.Observation is { } observation ? IntegrationJson.Node(observation) : null,
        ["current"] = state.Current
    };

    // Só o que a pessoa precisa para acompanhar: os passos de cada lado vêm na leitura dos cenários, que é a que ela aprova.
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

    private static JsonObject Review(ParityScenarioReview review)
    {
        if (review.Proposal is not { } proposal) return new JsonObject { ["scenarios"] = null };
        JsonNode? Known(string id) => review.Capabilities.TryGetValue(id, out var capability) ? IntegrationJson.Node(capability) : null;
        return new JsonObject
        {
            ["scenarios"] = new JsonObject
            {
                ["path"] = proposal.Path,
                ["contract"] = proposal.Set?.Contract,
                ["valid"] = proposal.Valid,
                ["hash"] = proposal.Hash,
                ["capabilities"] = review.Notes.Capabilities,
                ["scenarios"] = new JsonArray([.. (proposal.Set?.Scenarios ?? []).Select((scenario, index) => (JsonNode)new JsonObject
                {
                    ["id"] = scenario.Id,
                    ["title"] = scenario.Title,
                    ["legacyCapabilityId"] = scenario.Legacy,
                    ["modernCapabilityId"] = scenario.Modern,
                    ["legacyCapability"] = Known(scenario.Legacy),
                    ["modernCapability"] = Known(scenario.Modern),
                    [ParityRoles.Legacy] = Side(scenario, proposal.LegacyPlan!.Scenarios[index], ParityRoles.Legacy),
                    [ParityRoles.Modern] = Side(scenario, proposal.ModernPlan!.Scenarios[index], ParityRoles.Modern),
                    ["writes"] = IntegrationJson.Node(proposal.LegacyPlan.Scenarios[index].Writes ?? []),
                    ["notes"] = new JsonArray([.. review.Notes.Notes.Where(note => note.Scenario == scenario.Id).Select(note => (JsonNode)new JsonObject
                    {
                        ["code"] = note.Code, ["message"] = note.Message
                    })])
                })]),
                ["problems"] = IntegrationJson.Node(proposal.Problems)
            }
        };
    }

    /// <summary>O que roda num lado: os passos do plano daquele lado, com quantos dos primeiros são só dele.</summary>
    private static JsonObject Side(ParityScenario scenario, PlanScenario planned, string role) => new()
    {
        ["ownSteps"] = scenario.OwnSteps(role),
        ["steps"] = IntegrationJson.Node(planned.Steps)
    };
}
