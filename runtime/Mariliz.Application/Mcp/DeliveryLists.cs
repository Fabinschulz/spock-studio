using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Quality.Conformance;

namespace Mariliz.Application.Mcp;

internal static class DeliveryEntryKinds
{
    public const string Finding = "finding";
    public const string Judge = "judge";
    public const string Requirement = "requirement";
    public const string Gate = "gate";

    /// <summary>A linha de conformidade com o Harness: hipótese de modelo ou "não verificada", nunca prova.</summary>
    public const string Conformance = "conformance";

    /// <summary>O harness do projeto: nunca "conferido"; é o que o Spock não mediu, ou que a entrega quebrou.</summary>
    public const string Harness = "harness";

    /// <summary>Um limite que a própria revisão declarou: o que ela não olha.</summary>
    public const string Limitation = "limitation";
}

// Os valores moram em Quality.Delivery, que a avaliação final também lê; aqui só os nomes que o MCP já usava.
internal static class DeliveryFreshnessStates
{
    public const string Fresh = DeliveryFreshnessValues.Fresh;
    public const string Stale = DeliveryFreshnessValues.Stale;
    public const string Unknown = DeliveryFreshnessValues.Unknown;
    public const string NotApplicable = DeliveryFreshnessValues.NotApplicable;
}

internal static class DeliverySelections
{
    public const string Review = "review";
    public const string Item = "item";
    public const string Latest = "latest";
    public const string LatestUnlinked = "latest_unlinked";
    public const string None = "none";
}

internal static class DeliveryStates
{
    public const string NoReview = "no_review";
    public const string SignedApproved = "signed_approved";
    public const string SignedRejected = "signed_rejected";

    /// <summary>Achado bloqueante em aberto, ou revisão que não concluiu: a pessoa ainda não pode aprovar.</summary>
    public const string Blocked = "blocked";
    public const string PendingSignature = "pending_signature";

    public static string Of(ReviewStatus status) => status.Delivery?.Decision switch
    {
        DeliveryDecisions.Approved => SignedApproved,
        DeliveryDecisions.Rejected => SignedRejected,
        _ => status.ReadyForDelivery ? PendingSignature : Blocked
    };
}

internal sealed record DeliveryEntry(string Kind, string Id, string Title, string Detail, string? Path = null, int? Line = null);

/// <summary>
/// Os três grupos que a IDE lê: o que ainda falta, o que foi conferido e o que o Spock não consegue provar. Monta só a partir da
/// revisão gravada e das decisões da pessoa. O texto dos critérios de aceite só entra quando <c>criteriaText</c> é verdadeiro: ele pode
/// ter vindo da descrição de um item de terceiros, e quem decide isso é a política do vínculo.
/// </summary>
internal sealed class DeliveryLists(IReadOnlyList<DeliveryEntry> pending, IReadOnlyList<DeliveryEntry> verified, IReadOnlyList<DeliveryEntry> unverifiable)
{
    public const int MaxListed = 25;
    public const int MaxTitle = 160;
    public const int MaxDetail = 500;
    private const int MaxNote = 200;
    private const int MaxExcerpt = 120;

    public IReadOnlyList<DeliveryEntry> Pending { get; } = pending;
    public IReadOnlyList<DeliveryEntry> Verified { get; } = verified;
    public IReadOnlyList<DeliveryEntry> Unverifiable { get; } = unverifiable;

    public const string HiddenCriterion = "(texto não liberado pela política do vínculo)";

    // Juízes que dependem de algo que a pessoa escolhe pedir (critérios, modelo, verificações, consulta de vulnerabilidades) ou de um
    // mapa que o Spock ainda não tem: sem rodar, não é falha da entrega, é o que o Spock não provou.
    private static readonly HashSet<string> OptionalJudges = [JudgeIds.Requirements, JudgeIds.Dependency, JudgeIds.Model, JudgeIds.Execution, JudgeIds.Supply];

    public static DeliveryLists Build(ReviewView view, bool criteriaText)
    {
        var review = view.Review;
        var pending = new List<DeliveryEntry>();
        var verified = new List<DeliveryEntry>();
        var unverifiable = new List<DeliveryEntry>();

        pending.AddRange(OpenBlocking(view));
        foreach (var gate in review.Gates ?? [])
            (gate.State == GateStates.Passed ? verified : pending).Add(Gate(gate));
        foreach (var check in review.Requirements ?? [])
            Requirement(check, criteriaText, pending, verified, unverifiable);

        foreach (var judge in review.Judges.Where(judge => judge.Id != JudgeIds.Final || judge.Verdict is ReviewVerdicts.Inconclusive or ReviewVerdicts.NotRun))
            Judge(judge, pending, verified, unverifiable);

        Conformity(review, verified, unverifiable);
        ProjectHarness(review, pending, verified, unverifiable);

        var skipped = SkippedFiles(review);
        if (skipped is not null) unverifiable.Add(skipped);
        for (var i = 0; i < review.Limitations.Count; i++)
            unverifiable.Add(new DeliveryEntry(DeliveryEntryKinds.Limitation, $"limit-{i + 1}", "Limite da revisão", Clip(review.Limitations[i], MaxDetail)));

        return new DeliveryLists(pending, verified, unverifiable);
    }

    // Achado de verificação do projeto e de critério já aparece pela própria verificação e pelo próprio critério: repeti-lo aqui
    // contaria duas vezes o mesmo fato (e o de critério traz o texto do critério, que a política pode não liberar).
    private static IEnumerable<DeliveryEntry> OpenBlocking(ReviewView view)
    {
        var resolved = view.Decisions.Where(decision => FindingDecisions.Resolves(decision.Decision)).Select(decision => decision.FindingId).ToHashSet(StringComparer.Ordinal);
        return view.Review.Findings
            .Where(finding => ReviewJudges.IsBlocking(finding) && !resolved.Contains(finding.Id) && finding.RuleId is not (ReviewRules.GateFailed or ReviewRules.RequirementNotMet))
            .OrderByDescending(finding => QualitySeverities.Rank(finding.Severity)).ThenBy(finding => finding.Path, StringComparer.Ordinal)
            .Select(finding =>
            {
                var detail = Clip($"[{finding.Severity}, {finding.Confidence}] {finding.Description} Esperado: {finding.ExpectedBehavior}", MaxDetail - MaxExcerpt - 10);
                if (!string.IsNullOrWhiteSpace(finding.Evidence.Excerpt)) detail += $" Trecho: {Clip(finding.Evidence.Excerpt, MaxExcerpt)}";
                return new DeliveryEntry(DeliveryEntryKinds.Finding, finding.Id, Clip(finding.Title, MaxTitle), detail, finding.Path, finding.StartLine);
            });
    }

    private static DeliveryEntry Gate(GateResult gate)
    {
        var state = gate.State switch
        {
            GateStates.Passed => "passou",
            GateStates.Failed => "falhou",
            GateStates.TimedOut => "não terminou no prazo",
            GateStates.Cancelled => "foi cancelada",
            GateStates.Blocked => "não rodou (bloqueada)",
            _ => "não rodou"
        };
        var exit = gate.ExitCode is { } code ? $" (código {code})" : "";
        return new DeliveryEntry(DeliveryEntryKinds.Gate, gate.Id, Clip($"Verificação {gate.Kind} ({gate.Tool}) {state}", MaxTitle),
            Clip($"`{gate.Command}`{exit}: {gate.Summary}", MaxDetail));
    }

    private static void Requirement(RequirementCheck check, bool criteriaText, List<DeliveryEntry> pending, List<DeliveryEntry> verified, List<DeliveryEntry> unverifiable)
    {
        var title = criteriaText ? $"Critério {check.Index}: {Clip(check.Text, MaxTitle - 20)}" : $"Critério {check.Index} {HiddenCriterion}";
        var id = $"req-{check.Index}";
        var onLine = check.Path is not null && check.Line is not null;
        var evidence = onLine ? $"{check.Path}:{check.Line}" : null;
        // A observação é do modelo e costuma repetir o critério: sai junto com ele.
        var note = criteriaText && !string.IsNullOrWhiteSpace(check.Note) ? $" Observação do modelo (hipótese): {Clip(check.Note, MaxNote)}" : "";
        var excerpt = onLine && !string.IsNullOrWhiteSpace(check.Excerpt) ? $" Trecho: {Clip(check.Excerpt, MaxExcerpt)}" : "";

        switch (check.Status)
        {
            case RequirementStatuses.Met when onLine:
                verified.Add(new DeliveryEntry(DeliveryEntryKinds.Requirement, id, title, $"Atendido, com a linha do diff como evidência ({evidence}).{excerpt}", check.Path, check.Line));
                break;
            case RequirementStatuses.Met:
                pending.Add(new DeliveryEntry(DeliveryEntryKinds.Requirement, id, title,
                    "Marcado como atendido, mas sem linha do diff como evidência. Falta apontar a linha alterada que atende o critério."));
                break;
            case RequirementStatuses.Unknown:
                unverifiable.Add(new DeliveryEntry(DeliveryEntryKinds.Requirement, id, title,
                    $"O Spock não conseguiu provar nem refutar este critério: não achou linha do diff que o mostre.{note}"));
                break;
            default:
                var state = check.Status == RequirementStatuses.Partial ? "Atendido em parte" : "Não atendido";
                pending.Add(new DeliveryEntry(DeliveryEntryKinds.Requirement, id, title,
                    Clip($"{state}. Evidência que falta: uma linha alterada que mostre o critério atendido.{note}{excerpt}", MaxDetail), check.Path, check.Line));
                break;
        }
    }

    private static void Judge(JudgeResult judge, List<DeliveryEntry> pending, List<DeliveryEntry> verified, List<DeliveryEntry> unverifiable)
    {
        var entry = new DeliveryEntry(DeliveryEntryKinds.Judge, judge.Id, judge.Name, Clip(judge.Reason, MaxDetail));
        switch (judge.Verdict)
        {
            case ReviewVerdicts.Approved or ReviewVerdicts.ApprovedWithWarnings:
                // O modelo propõe hipóteses: um "aprovado" dele não é prova.
                var tail = judge.Deterministic ? "" : " (opinião de modelo, não prova)";
                var label = judge.Verdict == ReviewVerdicts.Approved ? "Aprovado" : "Aprovado com pontos a conferir";
                verified.Add(entry with { Detail = Clip($"{label}: {judge.Reason}{tail}", MaxDetail) });
                break;
            case ReviewVerdicts.NotRun when OptionalJudges.Contains(judge.Id):
                unverifiable.Add(entry);
                break;
            default:
                pending.Add(entry with { Detail = Clip($"{VerdictLabel(judge.Verdict)}: {judge.Reason}", MaxDetail) });
                break;
        }
    }

    // Só "rodou sem achado" é conferido (e é opinião de modelo). Com achado é hipótese a confirmar; sem rodar, é o que o Spock não provou.
    private static void Conformity(ReviewRecord review, List<DeliveryEntry> verified, List<DeliveryEntry> unverifiable)
    {
        var line = ConformanceLine.Of(review);
        var detail = string.Join(' ', line.Details);
        var clean = line.State == ConformanceStates.Ran && review.Conformance!.Findings.Count == 0;
        var entry = new DeliveryEntry(DeliveryEntryKinds.Conformance, "conformance", Clip(line.Headline, MaxTitle),
            Clip(clean ? $"{detail} (opinião de modelo, não prova)" : detail, MaxDetail));
        (clean ? verified : unverifiable).Add(entry);
        // O aviso é longo e cortá-lo esconderia o "nunca bloqueia": vai como entrada própria, ao lado da linha.
        unverifiable.Add(new DeliveryEntry(DeliveryEntryKinds.Conformance, "conformance-notice", "O que a conformidade com o Harness mede", Clip(line.Notice, MaxDetail)));
    }

    // O harness do projeto só entra em "conferido" pelo gate de lint que a pessoa autorizou e que passou. Apagar parte dele ou falhar o gate é pendência; o resto é o que não se provou.
    private static void ProjectHarness(ReviewRecord review, List<DeliveryEntry> pending, List<DeliveryEntry> verified, List<DeliveryEntry> unverifiable)
    {
        var line = HarnessFollowLine.Of(review);
        var entry = new DeliveryEntry(DeliveryEntryKinds.Harness, "project-harness", Clip(line.Headline, MaxTitle), Clip(string.Join(' ', line.Details), MaxDetail));
        // Conferido só o que o gate de lint mediu: a linha continua dizendo, no aviso logo abaixo, tudo o que ficou sem medida.
        (line.State switch { HarnessFollowStates.NotFollowed => pending, HarnessFollowStates.GatesPassed => verified, _ => unverifiable }).Add(entry);
        // O aviso é longo e cortá-lo esconderia que passar pelos juízes do Spock não é seguir o harness do projeto: vai como entrada própria.
        unverifiable.Add(new DeliveryEntry(DeliveryEntryKinds.Harness, "project-harness-notice", "O que a linha do harness do projeto mede", Clip(line.Notice, MaxDetail)));
    }

    private static string VerdictLabel(string verdict) => verdict switch
    {
        ReviewVerdicts.Rejected => "Reprovado",
        ReviewVerdicts.Inconclusive => "Inconclusivo",
        _ => "Não rodou"
    };

    private static DeliveryEntry? SkippedFiles(ReviewRecord review)
    {
        var skipped = review.Files.Where(file => !file.Analyzed).ToList();
        if (skipped.Count == 0) return null;
        var reasons = skipped.GroupBy(file => file.SkippedReason ?? "").OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => $"{group.Count()} {ReasonLabel(group.Key)}");
        return new DeliveryEntry(DeliveryEntryKinds.Limitation, "files-skipped", "Arquivos alterados que não foram lidos linha a linha",
            Clip($"{skipped.Count} de {review.Files.Count}: {string.Join(", ", reasons)}.", MaxDetail));
    }

    private static string ReasonLabel(string reason) => reason switch
    {
        SkipReasons.Binary => "binário(s)",
        SkipReasons.Generated => "gerado(s)",
        SkipReasons.ThirdParty => "de terceiros",
        SkipReasons.TooLarge => "grande(s) demais",
        SkipReasons.Conflict => "com conflito",
        SkipReasons.Unreadable => "ilegível(is)",
        _ => "por outro motivo"
    };

    public static string Clip(string text, int max)
    {
        var flat = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return flat.Length <= max ? flat : flat[..(max - 1)].TrimEnd() + "…";
    }
}
