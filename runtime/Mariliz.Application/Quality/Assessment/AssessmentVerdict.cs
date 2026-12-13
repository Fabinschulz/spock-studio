namespace Mariliz.Application.Quality.Assessment;

public static class VerdictCodes
{
    public const string Approved = "approved";
    public const string ApprovedWithCaveats = "approved_with_caveats";
    public const string Inconclusive = "inconclusive";
    public const string Rejected = "rejected";

    public static string Label(string code) => code switch
    {
        Approved => "Aprovado",
        ApprovedWithCaveats => "Aprovado com ressalvas",
        Inconclusive => "Não conclusivo",
        Rejected => "Reprovado",
        _ => code
    };
}

/// <summary>Um cenário que pesou no veredito: o que ele deu, a criticidade que valeu e de que tipo foi o problema.</summary>
/// <param name="Criticality">A do plano; sem ela vale <see cref="Criticalities.Medium"/>.</param>
/// <param name="Declared">A criticidade veio do plano. Falso quando o plano não a diz ou já mudou desde a execução.</param>
public sealed record VerdictFinding(string ScenarioId, string Title, string State, string Criticality, bool Declared, string? FailureClass);

/// <param name="Rule">A regra que decidiu, em uma frase.</param>
/// <param name="Findings">Os cenários que não passaram, com o peso de cada um.</param>
public sealed record AssessmentVerdict(string Code, string Label, string Rule, IReadOnlyList<VerdictFinding> Findings);

/// <summary>
/// A taxa de aprovação de uma execução. <c>blocked</c> e <c>not_run</c> ficam em colunas próprias e nunca entram na conta: o que
/// não rodou não é aprovado nem reprovado. Sem nenhum cenário que passou, falhou ou ficou sem conclusão, não há taxa (nulo), e não zero.
/// </summary>
public sealed record PassRate(int Passed, int Failed, int Inconclusive, int Blocked, int NotRun, double? Rate)
{
    public const string Formula = "taxa de aprovação = passaram ÷ (passaram + falharam + sem conclusão). Bloqueados e não rodados não entram na conta: têm coluna própria.";

    public int Base => Passed + Failed + Inconclusive;

    public static PassRate Of(ExecutionTotals totals)
    {
        var rated = totals.Passed + totals.Failed + totals.Inconclusive;
        return new PassRate(totals.Passed, totals.Failed, totals.Inconclusive, totals.Blocked, totals.NotRun, rated == 0 ? null : (double)totals.Passed / rated);
    }
}

/// <summary>
/// O veredito de uma execução, decidido por uma tabela de regras sobre o estado de cada cenário e a criticidade que o plano deu a
/// ele. Nenhum modelo opina, e a mesma execução dá sempre o mesmo veredito. As regras valem na ordem:
/// 1. a execução não chegou ao fim (cancelada, interrompida ou que não rodou): não conclusivo;
/// 2. o plano não tinha cenário: não conclusivo;
/// 3. cenário crítico ou alto que falhou por comportamento da aplicação: reprovado;
/// 4. cenário crítico bloqueado, sem conclusão, não rodado ou que falhou por problema que não é da aplicação: não conclusivo;
/// 5. qualquer outro cenário que não passou: aprovado com ressalvas;
/// 6. nenhum deixou de passar: aprovado.
/// Por isso um cenário crítico que não rodou nunca deixa o veredito em "aprovado".
/// </summary>
public static class VerdictRules
{
    public static readonly IReadOnlyList<string> Statements =
    [
        "A execução não chegou ao fim (cancelada, interrompida ou não rodou): não conclusivo.",
        "O plano não tinha cenário: não conclusivo.",
        "Cenário crítico ou de criticidade alta que falhou por comportamento da aplicação: reprovado.",
        "Cenário crítico bloqueado, sem conclusão, não rodado ou que falhou por problema que não é da aplicação (infraestrutura, tempo, autenticação, dados, plano): não conclusivo.",
        "Qualquer outro cenário que não passou: aprovado com ressalvas.",
        "Nenhum cenário deixou de passar: aprovado."
    ];

    public const string CriticalityNote = "Cenário sem criticidade no plano vale média. A criticidade só vale se o plano de agora é o que rodou.";

    /// <param name="plan">O plano gravado; só lê a criticidade quando a impressão dele é a da execução.</param>
    /// <returns>Nulo enquanto a execução está em andamento: não há veredito de algo que não acabou.</returns>
    public static AssessmentVerdict? Decide(ExecutionRecord execution, StoredPlan? plan)
    {
        if (execution.State == ExecutionStates.Running) return null;
        var criticalities = plan is not null && string.Equals(plan.Hash, execution.PlanHash, StringComparison.Ordinal)
            ? plan.Plan.Scenarios.ToDictionary(scenario => scenario.Id, scenario => scenario.Criticality, StringComparer.Ordinal)
            : [];
        var findings = execution.Scenarios
            .Where(scenario => scenario.State != ScenarioStates.Passed)
            .Select(scenario =>
            {
                var declared = criticalities.TryGetValue(scenario.ScenarioId, out var value) && value is not null;
                return new VerdictFinding(scenario.ScenarioId, scenario.Title, scenario.State, declared ? value! : Criticalities.Medium, declared, scenario.FailureClass);
            })
            .ToList();

        if (execution.State is ExecutionStates.Failed or ExecutionStates.Cancelled or ExecutionStates.Interrupted)
            return Result(VerdictCodes.Inconclusive, Statements[0], findings);
        if (execution.Scenarios.Count == 0) return Result(VerdictCodes.Inconclusive, Statements[1], findings);
        if (findings.Any(item => IsApplicationFailure(item) && item.Criticality is Criticalities.Critical or Criticalities.High))
            return Result(VerdictCodes.Rejected, Statements[2], findings);
        if (findings.Any(item => item.Criticality == Criticalities.Critical)) return Result(VerdictCodes.Inconclusive, Statements[3], findings);
        if (findings.Count > 0) return Result(VerdictCodes.ApprovedWithCaveats, Statements[4], findings);
        return Result(VerdictCodes.Approved, Statements[5], findings);
    }

    // Só um cenário que falhou e cujo problema é da aplicação reprova: o que falhou por outro motivo não disse nada sobre ela.
    // Sem classe (código desconhecido) o motor não tem como afirmar que não foi a aplicação: conta como dela.
    private static bool IsApplicationFailure(VerdictFinding item) =>
        item.State == ScenarioStates.Failed && item.FailureClass is null or FailureClasses.Functional;

    private static AssessmentVerdict Result(string code, string rule, IReadOnlyList<VerdictFinding> findings) => new(code, VerdictCodes.Label(code), rule, findings);
}
