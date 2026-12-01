using System.Globalization;
using System.Text;

namespace Mariliz.Application.Quality.Evaluation;

/// <summary>Uma linha que a história mostra ter sido corrigida depois: o defeito, no commit que o introduziu.</summary>
public sealed record DefectLocation(string Path, int Line);

/// <summary>Um achado da revisão, reduzido ao que a medição compara. <paramref name="Source"/> é "model" para o do modelo; o resto é determinístico.</summary>
/// <param name="Title">Título, explicação e trecho do achado: ficam no relatório em JSON para uma pessoa classificar uma amostra à mão.</param>
public sealed record MeasuredFinding(string RuleId, string Path, int? Line, string Mode, string Source, string? Title = null, string? Explanation = null, string? Excerpt = null)
{
    /// <summary>Só pesa na entrega o que não é apenas informativo: é o que a pessoa lê como apontamento.</summary>
    public bool IsPointed => Mode != "informative";

    public bool FromModel => Source == "model";
}

/// <summary>Uma revisão medida: um commit com defeitos conhecidos (<paramref name="Defects"/>) ou um commit de controle (sem defeito conhecido).</summary>
public sealed record MeasuredCase(
    string Id,
    bool IsControl,
    IReadOnlyList<DefectLocation> Defects,
    IReadOnlyList<MeasuredFinding> Findings,
    string? Verdict,
    int InputTokens,
    int OutputTokens,
    string? Error,
    // O que o modelo fez nesta revisão: nulo quando não foi pedido, "used" quando respondeu, ou o código da falha. Sem isto uma medição
    // "com modelo" em que o modelo não rodou pareceria um modelo que não achou nada.
    string? ModelOutcome = null);

public sealed record RecallRow(string Label, int Cases, int LineHits, int NearHits, int FileHits, int Defects, int DefectsHit);

public sealed record RuleRow(string RuleId, int Pointed, int OnDefectLine);

public sealed record ControlRow(string Label, int Controls, int Flagged, int Rejected);

public sealed record MeasurementReport(
    int DefectCases,
    int Controls,
    int NotRun,
    IReadOnlyList<RecallRow> Recall,
    int PointedInDefectCases,
    int PointedOnDefectLine,
    int DefectCasesRejected,
    IReadOnlyList<ControlRow> ControlFlags,
    IReadOnlyList<RuleRow> Rules,
    int InputTokens,
    int OutputTokens,
    int ModelRequested = 0,
    int ModelUsed = 0,
    IReadOnlyList<ModelFailureRow>? ModelFailures = null);

public sealed record ModelFailureRow(string Code, int Cases);

/// <summary>
/// A medição da revisão sobre alterações reais, pelo método do SZZ: o defeito é uma linha que um commit de correção removeu
/// depois, e a revisão roda sobre o commit que a introduziu. Funções puras, sem git, sem modelo e sem relógio.
/// </summary>
/// <remarks>
/// O que isto mede, e o que não: o <b>recall</b> é a fração dos commits com defeito em que a revisão apontou a linha (ou o arquivo)
/// que depois foi corrigida. A <b>precisão histórica</b> é a fração dos apontamentos que caíram numa linha corrigida depois; é um
/// piso, porque um apontamento fora delas pode ser um defeito real que ninguém corrigiu ainda. A <b>taxa de alarme em controles</b> é a
/// fração de commits sem defeito conhecido em que a revisão apontou algo; é um teto de falso positivo pela mesma razão. Nenhum dos
/// números substitui uma pessoa classificando os achados.
/// </remarks>
public static class ReviewScoring
{
    /// <summary>O quanto uma linha apontada pode estar longe da corrigida e ainda contar como "próxima".</summary>
    public const int NearLines = 3;

    public static MeasurementReport Score(IReadOnlyList<MeasuredCase> cases)
    {
        var ran = cases.Where(item => item.Error is null).ToList();
        var defects = ran.Where(item => !item.IsControl).ToList();
        var controls = ran.Where(item => item.IsControl).ToList();

        var recall = new List<RecallRow>
        {
            Recall("todos os achados", defects, _ => true),
            Recall("só determinísticos", defects, finding => !finding.FromModel),
            Recall("só modelo", defects, finding => finding.FromModel)
        };

        var pointedInDefects = defects.SelectMany(item => item.Findings.Where(finding => finding.IsPointed).Select(finding => (Case: item, Finding: finding))).ToList();
        var onDefectLine = pointedInDefects.Count(pair => HitsLine(pair.Case.Defects, pair.Finding, 0));

        var flags = new List<ControlRow>
        {
            ControlFlag("todos os achados", controls, _ => true),
            ControlFlag("só determinísticos", controls, finding => !finding.FromModel),
            ControlFlag("só modelo", controls, finding => finding.FromModel)
        };

        var rules = ran.SelectMany(item => item.Findings.Where(finding => finding.IsPointed).Select(finding => (Case: item, Finding: finding)))
            .GroupBy(pair => pair.Finding.RuleId)
            .Select(group => new RuleRow(group.Key, group.Count(), group.Count(pair => !pair.Case.IsControl && HitsLine(pair.Case.Defects, pair.Finding, 0))))
            .OrderByDescending(row => row.Pointed).ThenBy(row => row.RuleId, StringComparer.Ordinal).ToList();

        return new MeasurementReport(
            defects.Count, controls.Count, cases.Count - ran.Count, recall,
            pointedInDefects.Count, onDefectLine,
            defects.Count(item => item.Verdict == ReviewVerdicts.Rejected), flags, rules,
            cases.Sum(item => item.InputTokens), cases.Sum(item => item.OutputTokens),
            ran.Count(item => item.ModelOutcome is not null), ran.Count(item => item.ModelOutcome == "used"),
            [.. ran.Where(item => item.ModelOutcome is not null and not "used").GroupBy(item => item.ModelOutcome!).Select(group => new ModelFailureRow(group.Key, group.Count())).OrderByDescending(row => row.Cases).ThenBy(row => row.Code, StringComparer.Ordinal)]);
    }

    private static RecallRow Recall(string label, IReadOnlyList<MeasuredCase> defects, Func<MeasuredFinding, bool> keep)
    {
        var lineHits = 0;
        var nearHits = 0;
        var fileHits = 0;
        var defectsHit = 0;
        foreach (var item in defects)
        {
            var pointed = item.Findings.Where(finding => finding.IsPointed && keep(finding)).ToList();
            if (pointed.Any(finding => HitsLine(item.Defects, finding, 0))) lineHits++;
            if (pointed.Any(finding => HitsLine(item.Defects, finding, NearLines))) nearHits++;
            if (pointed.Any(finding => item.Defects.Any(defect => SamePath(defect.Path, finding.Path)))) fileHits++;
            defectsHit += item.Defects.Count(defect => pointed.Any(finding => HitsLine([defect], finding, 0)));
        }
        return new RecallRow(label, defects.Count, lineHits, nearHits, fileHits, defects.Sum(item => item.Defects.Count), defectsHit);
    }

    private static ControlRow ControlFlag(string label, IReadOnlyList<MeasuredCase> controls, Func<MeasuredFinding, bool> keep) =>
        new(label, controls.Count,
            controls.Count(item => item.Findings.Any(finding => finding.IsPointed && keep(finding))),
            controls.Count(item => item.Verdict == ReviewVerdicts.Rejected));

    private static bool HitsLine(IReadOnlyList<DefectLocation> defects, MeasuredFinding finding, int tolerance) =>
        finding.Line is { } line && defects.Any(defect => SamePath(defect.Path, finding.Path) && Math.Abs(defect.Line - line) <= tolerance);

    private static bool SamePath(string left, string right) =>
        string.Equals(left.Replace('\\', '/'), right.Replace('\\', '/'), StringComparison.Ordinal);

    public static string Percent(int part, int whole) =>
        whole == 0 ? "n/d" : (100.0 * part / whole).ToString("0.#", CultureInfo.GetCultureInfo("pt-BR")) + "%";

    public static string ToMarkdown(MeasurementReport report, string title)
    {
        var text = new StringBuilder();
        text.AppendLine($"# {title}").AppendLine();
        text.AppendLine($"Commits com defeito: {report.DefectCases}. Commits de controle: {report.Controls}. Revisões que não rodaram: {report.NotRun}.");
        if (report.ModelRequested > 0)
        {
            text.AppendLine($"**O modelo rodou em {report.ModelUsed} de {report.ModelRequested} revisões.**{(report.ModelUsed == report.ModelRequested ? "" : " Onde não rodou, o resultado é só o dos detectores: " + string.Join(", ", (report.ModelFailures ?? []).Select(row => $"{row.Code} em {row.Cases}")) + ".")}");
            if (report.ModelUsed == 0) text.AppendLine().AppendLine("> Nenhuma revisão usou o modelo: os números abaixo não dizem nada sobre ele.");
        }
        text.AppendLine();

        text.AppendLine("## Recall (o defeito corrigido depois foi apontado?)").AppendLine();
        text.AppendLine("| Quem apontou | Commits | Linha exata | Até 3 linhas | Mesmo arquivo | Defeitos apontados |").AppendLine("| --- | --- | --- | --- | --- | --- |");
        foreach (var row in report.Recall)
            text.AppendLine($"| {row.Label} | {row.Cases} | {row.LineHits} ({Percent(row.LineHits, row.Cases)}) | {row.NearHits} ({Percent(row.NearHits, row.Cases)}) | {row.FileHits} ({Percent(row.FileHits, row.Cases)}) | {row.DefectsHit} de {row.Defects} ({Percent(row.DefectsHit, row.Defects)}) |");

        text.AppendLine().AppendLine("## Precisão histórica (piso)").AppendLine();
        text.AppendLine($"Dos {report.PointedInDefectCases} apontamentos nos commits com defeito, {report.PointedOnDefectLine} caíram numa linha corrigida depois ({Percent(report.PointedOnDefectLine, report.PointedInDefectCases)}). Um apontamento fora delas não é necessariamente falso: pode ser um defeito que ninguém corrigiu ainda.");
        text.AppendLine($"A revisão reprovou {report.DefectCasesRejected} de {report.DefectCases} commits com defeito ({Percent(report.DefectCasesRejected, report.DefectCases)}).");

        text.AppendLine().AppendLine("## Alarme em controles (teto de falso positivo)").AppendLine();
        text.AppendLine("| Quem apontou | Controles | Com algum apontamento | Reprovados |").AppendLine("| --- | --- | --- | --- |");
        foreach (var row in report.ControlFlags)
            text.AppendLine($"| {row.Label} | {row.Controls} | {row.Flagged} ({Percent(row.Flagged, row.Controls)}) | {row.Rejected} ({Percent(row.Rejected, row.Controls)}) |");

        text.AppendLine().AppendLine("## Por regra").AppendLine();
        text.AppendLine("| Regra | Apontamentos | Em linha corrigida depois |").AppendLine("| --- | --- | --- |");
        foreach (var row in report.Rules)
            text.AppendLine($"| {row.RuleId} | {row.Pointed} | {row.OnDefectLine} |");

        text.AppendLine().AppendLine($"Uso do modelo: {report.InputTokens} tokens de entrada e {report.OutputTokens} de saída.");
        return text.ToString();
    }
}
