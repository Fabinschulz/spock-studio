using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality.Delivery;

/// <summary>
/// Sinais objetivos sobre os testes da entrega, sem nenhum juízo de qualidade: quantos arquivos de produção alterados têm um arquivo de
/// teste correspondente (pelo nome) também alterado, testes apagados ou desligados e o resultado de uma execução de testes quando houve
/// uma. Sem execução, o estado é <c>tests_not_observed</c>: o Spock não infere que os testes passam nem que são bons.
/// </summary>
internal static class TestQuality
{
    public const string Method =
        "test-quality/1: sinais, não nota. (a) execução = 'failed' se alguma verificação de teste concluída falhou, 'passed' se alguma passou e nenhuma falhou, "
        + "'tests_not_observed' se nenhuma verificação de teste concluiu; (b) arquivos de produção alterados com arquivo de teste correspondente (nome sem os marcadores de teste) também alterado ÷ arquivos de produção alterados; "
        + "(c) arquivos de teste apagados e achados QR-REG-001/002/003 da revisão (teste apagado, casos removidos, teste desligado).";

    private static readonly string[] Limitations =
    [
        "Um arquivo de teste com o nome certo pode não exercitar o arquivo de produção: o par é uma regra de nome, não de cobertura de código.",
        "Sem execução de testes observada, nada se infere sobre a qualidade dos testes; testes que passam também não provam que são bons.",
        "Só contam como execução observada as verificações do projeto que a pessoa autorizou, rodadas pelo Spock na revisão ou por spock_run_checks para o código desta pasta; o resultado que o agente relata não conta."
    ];

    private static readonly HashSet<string> RegressionRules = [ReviewRules.TestFileDeleted, ReviewRules.TestsRemoved, ReviewRules.TestSkipped];

    public static TestIndicator Evaluate(DeliveryInputs inputs)
    {
        var review = inputs.View.Review;
        var testGates = (review.Gates ?? []).Concat(inputs.ExtraGates ?? []).Where(gate => gate.Kind == GateKinds.Test)
            .OrderBy(gate => gate.Id, StringComparer.Ordinal).ThenBy(gate => gate.State, StringComparer.Ordinal).ToList();
        var completed = testGates.Where(gate => gate.State is GateStates.Passed or GateStates.Failed).ToList();
        var execution = completed.Any(gate => gate.State == GateStates.Failed) ? TestExecutionStates.Failed
            : completed.Count > 0 ? TestExecutionStates.Passed : TestExecutionStates.NotObserved;
        var runs = testGates.Select(gate => new TestRun(gate.Id, gate.Kind, gate.State)).ToList();
        var regression = review.Findings.Where(finding => RegressionRules.Contains(finding.RuleId)).Select(finding => finding.Id).Order(StringComparer.Ordinal).ToList();

        var sources = new List<IndicatorSource> { new("review", review.Id, review.TreeId) };
        foreach (var gate in testGates) sources.Add(new("gate", gate.Id, DeliveryHash.Of($"{gate.State}|{gate.ExitCode}|{gate.Command}")));
        var limitations = new List<string>(Limitations);
        if (execution == TestExecutionStates.NotObserved)
            limitations.Add("tests_not_observed: nenhuma execução de testes foi observada nesta avaliação.");

        if (inputs.Changes is null && completed.Count == 0)
            return new(IndicatorIds.Tests, "Qualidade dos testes", IndicatorStates.NotMeasurable,
                "O diff não está disponível e nenhuma execução de testes foi observada: não há sinal objetivo sobre os testes. Os achados de regressão da revisão aparecem abaixo.",
                Method, sources, [], limitations, execution, runs, 0, 0, null, [], 0, [], regression);

        var evidence = new List<IndicatorEvidence>();
        var production = new List<string>();
        var withoutTest = new List<string>();
        var tests = 0;
        var deleted = new List<string>();
        if (inputs.Changes is { } changes)
        {
            sources.Add(new("diff", review.Mode, DeliveryHash.OfChanges(changes)));
            var ordered = changes.OrderBy(file => file.Path, StringComparer.Ordinal).ToList();
            var testFiles = ordered.Where(file => TestPairing.IsTest(file) && file.Status != FileStatuses.Deleted).ToList();
            tests = testFiles.Count;
            deleted = [.. ordered.Where(file => FileClassifier.IsTestPath(file.Path) && file.Status == FileStatuses.Deleted).Select(file => file.Path)];
            foreach (var file in ordered.Where(TestPairing.IsProduction))
            {
                production.Add(file.Path);
                if (!testFiles.Any(test => TestPairing.Pairs(file, test))) withoutTest.Add(file.Path);
            }
            evidence.AddRange(withoutTest.Select(path => new IndicatorEvidence("production-without-test", path, path, null, "Arquivo de produção alterado sem arquivo de teste correspondente alterado.")));
            evidence.AddRange(deleted.Select(path => new IndicatorEvidence("deleted-test", path, path, null, "Arquivo de teste apagado.")));
        }
        evidence.AddRange(regression.Select(id => new IndicatorEvidence("regression-finding", id, null, null, "Achado da revisão sobre teste apagado, removido ou desligado.")));
        evidence.AddRange(runs.Select(run => new IndicatorEvidence("test-run", run.Id, null, null, $"Verificação de teste: {run.State}.")));

        var withTest = production.Count - withoutTest.Count;
        return new(IndicatorIds.Tests, "Qualidade dos testes", IndicatorStates.Measured, null, Method, sources, evidence, limitations, execution, runs,
            production.Count, withTest, production.Count == 0 ? null : Math.Round(withTest / (double)production.Count, 4), withoutTest, tests, deleted, regression);
    }
}
