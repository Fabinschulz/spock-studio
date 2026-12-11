using Mariliz.Application.TaskEnvironments;

namespace Mariliz.Application.Quality.Conformance;

public static class HarnessFollowStates
{
    /// <summary>O projeto não tem harness: não há o que seguir.</summary>
    public const string NoHarness = "no_harness";

    /// <summary>O projeto tem harness e o Spock não mediu se a entrega o seguiu. É o estado padrão: nada aqui prova "seguido".</summary>
    public const string NotMeasured = "not_measured";

    /// <summary>A entrega apagou uma peça do harness do projeto (instruções, skill, agente, regra, hook ou gate), ou o gate de lint do harness rodou e falhou.</summary>
    public const string NotFollowed = "not_followed";

    /// <summary>
    /// O gate de lint do harness do projeto rodou, com a autorização da pessoa, e passou. Mede só o que esse script verifica: os demais gates,
    /// o ciclo de especificação e o que o agente fez continuam sem medida, e a linha diz isso.
    /// </summary>
    public const string GatesPassed = "gates_passed";
}

/// <summary>
/// O que a revisão mediu sobre o harness do projeto, gravado com ela: o que o projeto tinha na hora e o que o diff fez com isso. Só fatos
/// lidos do disco e do diff; o Spock não rodou os gates do projeto nem leu a conversa do agente.
/// </summary>
/// <param name="Detected"><c>configured</c>, <c>minimal</c> ou <c>absent</c>, como em <see cref="ProjectHarness.State"/>.</param>
/// <param name="Gates">Os scripts de gate que o projeto tem (só o caminho).</param>
/// <param name="Touched">Peças do harness que o diff alterou, renomeou ou apagou.</param>
/// <param name="Removed">As que o diff apagou ou levou para outro nome.</param>
/// <param name="SpecCycleTouched">O diff alterou algo em <c>.specs/</c> (só tem sentido quando o projeto tem essa pasta).</param>
public sealed record ProjectHarnessReport(
    string Detected,
    int Instructions,
    int Skills,
    int Agents,
    int Rules,
    IReadOnlyList<string> Gates,
    bool SpecCycle,
    IReadOnlyList<string> Touched,
    IReadOnlyList<string> Removed,
    bool SpecCycleTouched)
{
    private const int MaxListed = 12;

    public static ProjectHarnessReport Measure(ProjectHarness harness, IReadOnlyList<ReviewFile> files)
    {
        var touched = new List<string>();
        var removed = new List<string>();
        foreach (var file in files)
        {
            var gone = file.Status == FileStatuses.Deleted;
            var movedAway = file.Status == FileStatuses.Renamed && file.OldPath is not null && ProjectHarnessDetector.IsHarnessFile(file.OldPath);
            var path = movedAway ? file.OldPath! : file.Path;
            if (!ProjectHarnessDetector.IsHarnessFile(path)) continue;
            touched.Add(path);
            if (gone || movedAway) removed.Add(path);
        }
        return new ProjectHarnessReport(
            harness.State, harness.Instructions.Count, harness.Skills.Count, harness.Agents.Count, harness.Rules.Count, harness.Gates,
            harness.SpecCycle, [.. touched.Take(MaxListed)], [.. removed.Take(MaxListed)],
            harness.SpecCycle && files.Any(file => file.Path.StartsWith(".specs/", StringComparison.Ordinal)));
    }
}

/// <summary>
/// A linha do harness do projeto no relatório da entrega, em texto: conferido só se foi medido, e só o gate de lint do harness, rodado com a
/// autorização da pessoa, mede alguma coisa; o resto vem do disco e do diff. Os juízes do Spock
/// (regras QR-*, arquitetura, critérios, verificações) não são o harness do projeto, e a linha diz isso em todo estado. Montada do
/// registro gravado, para a tela e a conferência da entrega dizerem a mesma coisa.
/// </summary>
public sealed record HarnessFollowLine(string State, string Headline, IReadOnlyList<string> Details, string Notice)
{
    public const string MeasuresNotice =
        "Passar pelos juízes do Spock (regras QR-*, arquitetura, critérios de aceite, verificações) não quer dizer que o harness do projeto foi " +
        "seguido: eles são do Spock, não do projeto. Esta linha diz o que o Spock leu do disco e do diff e, quando você autoriza, o resultado do lint " +
        "do harness e da validação da especificação (validate_spec) do projeto; ele não roda os demais gates nem lê a conversa do agente, então não sabe se o ciclo e esses gates foram cumpridos. " +
        "Quem o confirma é quem rodou os gates, e o PR deve dizer quais rodou.";

    public static HarnessFollowLine Of(ReviewRecord review) =>
        review.ProjectHarness is { } report ? Of(report, [.. (review.Gates ?? []).Where(gate => gate.Kind is GateKinds.Harness or GateKinds.Spec)]) : Unread();

    private static HarnessFollowLine Unread() =>
        new(HarnessFollowStates.NotMeasured, "Harness do projeto: não medido.",
            ["Esta revisão não leu o harness do projeto (é anterior a esta medição, ou a leitura falhou). Não há como dizer se a entrega o seguiu."], MeasuresNotice);

    private static HarnessFollowLine Of(ProjectHarnessReport report, IReadOnlyList<GateResult> ran)
    {
        if (report.Detected == "absent")
            return new(HarnessFollowStates.NoHarness, "Harness do projeto: o projeto não tem harness, não há o que seguir.",
                ["O Spock não achou instruções para o agente, skills, agentes, regras nem gates neste projeto."], MeasuresNotice);

        var details = new List<string> { Inventory(report) };
        if (report.Removed.Count > 0)
            details.Add($"O diff apagou ou renomeou {Count(report.Removed.Count, "peça do harness", "peças do harness")}: {string.Join(", ", report.Removed)}.");
        var edited = report.Touched.Except(report.Removed, StringComparer.Ordinal).ToList();
        if (edited.Count > 0)
            details.Add($"O diff alterou {Count(edited.Count, "peça do harness", "peças do harness")}: {string.Join(", ", edited)}. Se foi um gate ou um hook, o resultado dele não vale como medida.");
        else if (report.Removed.Count == 0)
            details.Add("O diff não alterou nenhuma peça do harness.");
        details.AddRange(ran.Select(GateDetail));
        // O lint tem o nome do script em Id ("harness:scripts/harness_lint.py") e a validação da especificação o traz no comando; o resto dos gates o Spock só leu do disco.
        var notRun = report.Gates.Where(path => ran.All(gate => gate.Id != $"{GateKinds.Harness}:{path}"
            && !(gate.Kind == GateKinds.Spec && gate.Command.Contains(path, StringComparison.Ordinal)))).ToList();
        if (notRun.Count > 0)
            details.Add($"O Spock não rodou {Count(notRun.Count, "gate do projeto", "gates do projeto")} ({string.Join(", ", notRun)}): não sabe se passaram.");
        else if (report.Gates.Count == 0)
            details.Add("O projeto não tem script de gate que o Spock reconheça; as verificações que as instruções pedem não foram medidas.");
        if (report.SpecCycle)
            details.Add(report.SpecCycleTouched
                ? "O diff deixou rastro em .specs/ (o ciclo de especificação do projeto), mas o Spock não confere o conteúdo."
                : "O projeto tem .specs/ e o diff não a alterou: não há rastro do ciclo de especificação nesta entrega.");

        var lint = ran.Where(gate => gate.Kind == GateKinds.Harness).ToList();
        var spec = ran.Where(gate => gate.Kind == GateKinds.Spec).ToList();
        if (report.Removed.Count > 0)
            return new(HarnessFollowStates.NotFollowed, "Harness do projeto: não seguido, a entrega apagou parte dele.", details, MeasuresNotice);
        if (Failed(lint))
            return new(HarnessFollowStates.NotFollowed, "Harness do projeto: não seguido, o gate de lint do harness falhou.", details, MeasuresNotice);
        if (Failed(spec))
            return new(HarnessFollowStates.NotFollowed, "Harness do projeto: não seguido, a especificação não passou no validate_spec.", details, MeasuresNotice);
        var passed = new[] { Passed(lint) ? "o gate de lint do harness" : null, Passed(spec) ? "a validação da especificação (validate_spec)" : null }.Where(name => name is not null).ToList();
        if (passed.Count > 0)
            return new(HarnessFollowStates.GatesPassed, $"Harness do projeto: {string.Join(" e ", passed)} {(passed.Count == 1 ? "passou" : "passaram")}. O resto não foi medido.", details, MeasuresNotice);
        return new(HarnessFollowStates.NotMeasured, "Harness do projeto: seguimento não medido.", details, MeasuresNotice);
    }

    private static bool Failed(IReadOnlyList<GateResult> gates) => gates.Any(gate => gate.State is GateStates.Failed or GateStates.TimedOut);

    private static bool Passed(IReadOnlyList<GateResult> gates) => gates.Any(gate => gate.State == GateStates.Passed);

    // Quem rodou e o que deu, sem inventar: "não rodou" (falta de ferramenta, de autorização ou prazo) nunca é aprovação.
    private static string GateDetail(GateResult gate)
    {
        var what = gate.Kind == GateKinds.Spec ? "A validação da especificação" : "O gate do harness";
        return gate.State switch
        {
            GateStates.Passed => $"{what} `{gate.Command}` rodou com a sua autorização e passou ({gate.Summary.TrimEnd('.')}).",
            GateStates.Failed => $"{what} `{gate.Command}` falhou: {gate.Summary}",
            GateStates.TimedOut => $"{what} `{gate.Command}` não terminou no prazo: {gate.Summary}",
            _ => $"{what} `{gate.Command}` não rodou: {gate.Summary}"
        };
    }

    private static string Inventory(ProjectHarnessReport report)
    {
        var parts = new[]
        {
            report.Instructions > 0 ? Count(report.Instructions, "arquivo de instruções", "arquivos de instruções") : null,
            report.Skills > 0 ? Count(report.Skills, "skill", "skills") : null,
            report.Agents > 0 ? Count(report.Agents, "agente", "agentes") : null,
            report.Rules > 0 ? Count(report.Rules, "regra", "regras") : null,
            report.Gates.Count > 0 ? Count(report.Gates.Count, "gate", "gates") : null
        }.Where(part => part is not null);
        var text = string.Join(", ", parts);
        return text.Length == 0 ? "O projeto tem peças soltas do harness." : $"O projeto tem harness: {text}.";
    }

    private static string Count(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";
}
