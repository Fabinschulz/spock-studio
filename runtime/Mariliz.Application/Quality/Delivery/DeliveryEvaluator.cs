namespace Mariliz.Application.Quality.Delivery;

/// <summary>
/// A avaliação final da entrega: indicadores separados e gates, calculados só dos insumos recebidos. Sem modelo, sem relógio, sem disco e
/// sem rede: os mesmos insumos dão o mesmo resultado, qualquer que seja a ordem das listas de entrada. Não há nota única, de propósito.
/// É estimativa derivada de regras escritas, sem precisão estatística e sem calibração contra tarefas reais.
/// </summary>
public static class DeliveryEvaluator
{
    private static readonly string[] Limitations =
    [
        "Estimativa derivada de regras escritas (cada indicador diz o método): não tem precisão estatística e não foi calibrada contra tarefas reais.",
        "Não há nota única: os indicadores são separados, e o que o Spock não consegue medir aparece como não mensurável, nunca como zero.",
        "Os gates bloqueiam a conclusão automática da tarefa pelo Spock; impedir o merge ou o PR no provedor Git é outra entrega (EP-5 e EP-12), não esta.",
        "Nenhum juiz de modelo participa: só regras determinísticas e a execução real contam como independentes (docs/engineering-pipeline/judge-evaluation-strategy.md)."
    ];

    public static DeliveryEvaluation Evaluate(DeliveryInputs inputs, GatePolicy? policy = null, IReadOnlyList<IDeliveryJudge>? judges = null)
    {
        var coverage = RequirementCoverage.Evaluate(inputs);
        var plan = PlanAdherence.Evaluate(inputs);
        var tests = TestQuality.Evaluate(inputs);
        var code = CodeQualityCounts.Evaluate(inputs);
        var risk = ResidualRisk.Evaluate(inputs, coverage, plan, tests);
        var confidence = EvaluationConfidence.Evaluate(inputs, coverage, plan, tests, code);
        var indicators = new DeliveryIndicators(coverage, plan, tests, code, risk, confidence, SemanticSimilarity.Evaluate());

        var gates = DeliveryGates.Evaluate(policy ?? GatePolicy.Default, inputs, indicators);
        // O que um juiz extra opina só se registra: nenhum gate nem indicador lê a opinião, até o dono decidir a independência.
        var opinions = (judges ?? []).OrderBy(judge => judge.Id, StringComparer.Ordinal).Select(judge => judge.Opine(inputs)).ToList();
        return new DeliveryEvaluation(DeliveryContract.Version, DeliveryContract.MethodVersion, inputs.View.Review.Id, inputs.Freshness, InputsHash(inputs), indicators, gates, opinions, Limitations);
    }

    // Identifica os insumos, para duas avaliações se compararem: mesmo hash e mesma versão de método, mesmo resultado.
    private static string InputsHash(DeliveryInputs inputs)
    {
        var review = inputs.View.Review;
        var parts = new List<string>
        {
            review.Id, review.TreeId ?? "", inputs.Freshness,
            "criteria:" + (inputs.Criteria is null ? "" : inputs.Criteria.Origin + "|" + string.Join('\n', inputs.Criteria.Items.Select(DeliveryHash.Normalize).Order(StringComparer.Ordinal))),
            // A posição do critério na história muda o que um teste cita, mesmo com o mesmo texto.
            "marks:" + string.Join('\n', (inputs.Criteria?.Marks ?? []).Select(mark => $"{mark.Label}|{DeliveryHash.Normalize(mark.Text)}").Order(StringComparer.Ordinal)),
            "plan:" + (inputs.Plan is null ? "" : string.Join('\n', inputs.Plan.Steps.Select(step => $"{step.Id}|{step.Title}|{string.Join(',', step.Paths.Order(StringComparer.Ordinal))}").Order(StringComparer.Ordinal))),
            "diff:" + (inputs.Changes is null ? "" : DeliveryHash.OfChanges(inputs.Changes)),
            "extra-gates:" + string.Join('\n', (inputs.ExtraGates ?? []).Select(gate => $"{gate.Id}|{gate.Kind}|{gate.State}|{gate.ExitCode}").Order(StringComparer.Ordinal)),
            "decisions:" + string.Join('\n', inputs.View.Decisions.Select(decision => $"{decision.FindingId}|{decision.Decision}").Order(StringComparer.Ordinal))
        };
        return "dlv-" + DeliveryHash.Of(string.Join('\u001f', parts));
    }
}
