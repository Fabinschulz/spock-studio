using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality;

/// <summary>
/// O que a pessoa pede além da revisão determinística. Nada disso roda sozinho: o Boot e o MCP só chamam a revisão simples.
/// </summary>
/// <param name="UseModel">Envia o diff e o código ao redor de cada alteração, sem as linhas com cara de segredo, ao provedor de IA configurado.</param>
/// <param name="Requirements">Critérios de aceite, um por linha; só são conferidos com a revisão por modelo.</param>
/// <param name="GateIds">Ids de <see cref="QualityGateCatalog"/>; só rodam com <paramref name="GatesApproved"/>.</param>
/// <param name="Origin">O item sincronizado de onde vieram os critérios; só grava a origem no relatório, não muda o que a revisão confere.</param>
/// <param name="ScanDependencies">Envia a lista de pacotes e versões que a alteração acrescentou ou mudou a uma base pública de vulnerabilidades.</param>
/// <param name="CheckConformance">Envia ao provedor de IA configurado o texto das regras e skills do Harness que valem para a alteração, junto com o diff, para conferir se ela as seguiu. É uma chamada a mais, escolhida à parte e independente da revisão por modelo.</param>
public sealed record ReviewOptions(bool UseModel = false, string? Requirements = null, IReadOnlyList<string>? GateIds = null, bool GatesApproved = false, bool ScanDependencies = false, ReviewOrigin? Origin = null, bool CheckConformance = false)
{
    public static ReviewOptions Default { get; } = new();

    public IReadOnlyList<string> Gates => GateIds ?? [];

    public string? RequirementsText => string.IsNullOrWhiteSpace(Requirements) ? null : Requirements.Trim();
}

internal sealed record Extras(
    IReadOnlyList<ModelRun>? ModelRuns,
    IReadOnlyList<RequirementCheck>? Requirements,
    IReadOnlyList<GateResult>? Gates,
    IReadOnlyDictionary<string, JudgeResult>? Judges,
    bool GatesRequestedNotRun,
    bool OptionalRequestedNotRun,
    bool ModelRan,
    bool RequirementsRan,
    DependencyScan? DependencyScan,
    bool DependencyScanRan,
    Conformance.ConformanceReport? Conformance,
    bool ConformanceRan);

public sealed partial class CodeReviewService
{
    private async Task<Extras> RunExtrasAsync(string projectId, string root, ChangeSet changes, ReviewOptions options, List<FindingDraft> drafts, List<string> limitations, string? gatesRoot, CancellationToken ct)
    {
        if (options.RequirementsText is { Length: > ModelReviewer.MaxRequirementChars })
            throw new EngineException("REVIEW_REQUIREMENTS_TOO_LONG", $"Os critérios de aceite passam de {ModelReviewer.MaxRequirementChars} caracteres.");

        var judges = new Dictionary<string, JudgeResult>();
        var modelRuns = new List<ModelRun>();
        List<RequirementCheck>? checks = null;
        var optionalNotRun = false;
        var modelRan = false;
        var requirementsRan = false;
        Conformance.ConformanceReport? conformance = null;
        var conformanceRan = false;

        var wantsRequirements = options.RequirementsText is not null;
        if ((options.UseModel || wantsRequirements || options.CheckConformance) && modelReviewer is { Available: true })
        {
            limitations.Add("O modelo que revisa é o provedor configurado no Spock. O Spock não sabe qual modelo escreveu a alteração, então a independência entre quem escreveu e quem revisou não é verificada; e o que o modelo aponta é hipótese, nunca bloqueia.");
        }

        if (options.UseModel)
        {
            var outcome = modelReviewer is null ? new ModelReviewOutcome(new ModelRun("review", ModelRunStates.Skipped, null, null, null, 0, 0, 0, 0, "MODEL_NOT_CONFIGURED"), [])
                                               : await modelReviewer.ReviewAsync(changes, await LoadFileContextAsync(root, changes, ct), await LoadCallersAsync(projectId, root, changes, limitations, ct), ct);
            modelRuns.Add(outcome.Run);
            foreach (var found in outcome.Findings)
                drafts.Add(new FindingDraft(ReviewRules.ModelFinding, found.Path, found.Line, found.Excerpt, EvidenceRelations.AddedLine, null, found.Explanation,
                    "model-review", found.Severity, null, null, found.Category, found.Title, null, "model"));
            modelRan = outcome.Run.State == ModelRunStates.Used;
            optionalNotRun |= !modelRan;
            judges[JudgeIds.Model] = ModelJudge(outcome);
            if (outcome.Run.Discarded > 0) limitations.Add($"{outcome.Run.Discarded} resposta(s) do modelo foram descartadas por não citarem uma linha adicionada do diff.");
        }

        if (options.CheckConformance)
        {
            conformance = await CheckConformanceAsync(projectId, root, changes, drafts, limitations, ct);
            if (conformance.Run.State != ModelRunStates.Skipped) modelRuns.Add(conformance.Run);
            conformanceRan = conformance.Run.State == ModelRunStates.Used;
            // Pedida e sem resposta, ou sem provedor: a revisão não passa limpa. Rubrica vazia ou que não se aplica não é falha.
            optionalNotRun |= !conformanceRan && conformance.Run.FailureCode is not (Conformance.ConformanceFailureCodes.RubricEmpty or Conformance.ConformanceFailureCodes.RubricNotApplicable);
        }

        if (wantsRequirements)
        {
            var outcome = modelReviewer is null ? new RequirementsOutcome(new ModelRun("requirements", ModelRunStates.Skipped, null, null, null, 0, 0, 0, 0, "MODEL_NOT_CONFIGURED"), [])
                                                : await modelReviewer.CheckRequirementsAsync(changes, options.RequirementsText!, ct);
            modelRuns.Add(outcome.Run);
            requirementsRan = outcome.Run.State == ModelRunStates.Used;
            optionalNotRun |= !requirementsRan;
            checks = [.. outcome.Checks];
            foreach (var check in checks.Where(check => check.Status != RequirementStatuses.Met))
                drafts.Add(RequirementDraft(check));
            judges[JudgeIds.Requirements] = RequirementsJudge(outcome);
            if (outcome.Run.Discarded > 0) limitations.Add($"{outcome.Run.Discarded} resposta(s) do modelo sobre os critérios foram rebaixadas para \"sem evidência\" por não apontarem uma linha do diff.");
        }

        IReadOnlyList<GateResult>? gates = null;
        var gatesNotRun = false;
        if (options.Gates.Count > 0)
        {
            if (gateRunner is null) throw new EngineException("REVIEW_GATES_UNAVAILABLE", "Esta sessão do motor não executa verificações do projeto.");
            gates = await gateRunner.RunAsync(gatesRoot ?? root, options.Gates, options.GatesApproved, ct);
            foreach (var gate in gates.Where(gate => gate.State is GateStates.Failed or GateStates.TimedOut)) drafts.Add(GateDraft(gate));
            gatesNotRun = gates.Any(gate => gate.State is GateStates.Blocked or GateStates.NotRun or GateStates.TimedOut or GateStates.Cancelled);
            judges[JudgeIds.Execution] = ExecutionJudge(gates);
            limitations.Add(gatesRoot is null
                ? "As verificações rodaram como processos filhos do Spock, sem sandbox, na pasta do projeto, sem as variáveis de ambiente com cara de segredo. Rodam código do próprio projeto: só rodaram porque você autorizou."
                : "As verificações rodaram como processos filhos do Spock, sem sandbox, no ambiente da tarefa (a worktree do projeto, limpa e na ponta da branch revisada), sem as variáveis de ambiente com cara de segredo. Rodam código do próprio projeto: só rodaram porque você autorizou.");
        }

        DependencyScan? scan = null;
        var scanRan = false;
        if (options.ScanDependencies)
        {
            var result = dependencyScanner is null ? await new DependencyScanner(null).ScanAsync(changes, ct) : await dependencyScanner.ScanAsync(changes, ct);
            scan = result.Run;
            foreach (var finding in result.Findings) drafts.Add(DependencyDraft(finding, result.Run.Source));
            scanRan = scan.State is DependencyScanStates.Used or DependencyScanStates.Nothing;
            // Consulta pedida e sem resposta: a revisão não passa limpa. Nada para consultar não é falha.
            optionalNotRun |= scan.State is DependencyScanStates.Failed or DependencyScanStates.Unavailable;
            judges[JudgeIds.Supply] = DependencyJudge(scan);
            if (scan.State == DependencyScanStates.Used || scan.State == DependencyScanStates.Failed)
                limitations.Add($"A lista de {scan.Packages} pacote(s) com versão (sem caminho, nome do projeto nem código) foi enviada a {scan.Source}, a seu pedido.");
            limitations.Add("A consulta de vulnerabilidades olha a versão declarada nos manifestos (package.json, *.csproj, requirements, pyproject, go.mod, Cargo.toml); o arquivo de bloqueio, Maven e Gradle não são lidos, e a base não diz se o código chama o trecho afetado.");
            if (scan.Truncated) limitations.Add($"Só os primeiros {DependencyScanner.MaxPackages} pacotes foram consultados.");
        }

        // Leitura local do índice, sem enviar nada a ninguém: roda sempre que há o que julgar.
        judges[JudgeIds.Dependency] = await DependencyImpactJudgeAsync(projectId, changes, limitations, ct);

        return new Extras(modelRuns.Count == 0 ? null : modelRuns, checks, gates, judges.Count == 0 ? null : judges, gatesNotRun, optionalNotRun, modelRan, requirementsRan, scan, scanRan, conformance, conformanceRan);
    }

    private async Task<JudgeResult> DependencyImpactJudgeAsync(string projectId, ChangeSet changes, List<string> limitations, CancellationToken ct)
    {
        if (changes.Mode == ReviewModes.Commit) return DependencyImpact.NotRun(DependencyImpact.NotRunReasons.CommitReview);
        if (structure is null) return DependencyImpact.NotRun(DependencyImpact.NotRunReasons.NoMapInSession);
        // Arquivo apagado entra: quem o usava é o que mais quebra.
        var changed = changes.Files.Where(file => file.SkippedReason != SkipReasons.Generated && file.SkippedReason != SkipReasons.ThirdParty)
            .Select(file => file.Path).Distinct(StringComparer.Ordinal).Take(MaxDependencyFiles).ToList();
        if (changed.Count == 0) return DependencyImpact.NotRun(DependencyImpact.NotRunReasons.NothingToLook);
        if (await structure.DependentsAsync(projectId, changed, ct) is not { } map)
        {
            limitations.Add("O mapa de dependências do índice não estava disponível: o juiz de dependências não rodou.");
            return DependencyImpact.NotRun(DependencyImpact.NotRunReasons.MapUnavailable);
        }
        limitations.Add("O juiz de dependências lê o mapa do que foi indexado (quem importa, usa ou testa cada arquivo): um dependente novo ainda não indexado não aparece, e contratos, eventos e serviços entre repositórios não estão no mapa.");
        return DependencyImpact.Judge(changed, map, changes.Files.Select(file => file.Path).ToHashSet(StringComparer.Ordinal));
    }

    public const int MaxDependencyFiles = 100;

    // O que a base diz vale como fato sobre a versão; a gravidade é a dela, limitada a "alta" para o risco ainda poder ser aceito por uma pessoa.
    // Só é confirmado e bloqueia quando a versão é a que o projeto instala (pin exato) e a base a classifica como alta ou crítica.
    private static FindingDraft DependencyDraft(DependencyFinding finding, string source)
    {
        var package = finding.Dependency.Package;
        var severity = finding.Advisories.Select(advisory => advisory.Severity?.ToUpperInvariant() switch
        {
            "CRITICAL" or "HIGH" => QualitySeverities.High,
            "LOW" => QualitySeverities.Low,
            _ => QualitySeverities.Medium
        }).MaxBy(QualitySeverities.Rank)!;
        var confirmed = finding.Dependency.Exact && severity == QualitySeverities.High;
        var shown = finding.Advisories.Take(3).Select(advisory => advisory.Severity is null ? advisory.Id : $"{advisory.Id} ({advisory.Severity.ToLowerInvariant()})");
        var fixedIn = finding.Advisories.Select(advisory => advisory.FixedIn).FirstOrDefault(version => version is not null);
        var first = finding.Advisories[0];
        var actual = $"{package.Name}@{package.Version} ({package.Ecosystem}) tem {finding.Advisories.Count} vulnerabilidade(s) conhecida(s) em {source}: {string.Join(", ", shown)}"
            + $"{(finding.Advisories.Count > 3 ? " e mais" : "")}.{(fixedIn is null ? "" : $" Corrigida a partir da versão {fixedIn}.")}"
            // O resumo que a base escreve não entra: é texto de terceiros, e o achado pode chegar a um agente no pedido de correção.
            + $"{(finding.Dependency.Exact ? "" : " A versão declarada é um piso (^ ou ~): o gerenciador pode instalar outra, então confira a resolvida.")}";
        return new FindingDraft(ReviewRules.VulnerableDependency, finding.Dependency.Path, finding.Dependency.Line, finding.Dependency.Excerpt, EvidenceRelations.AddedLine, null, actual,
            "dependency-vulnerabilities", severity, confirmed ? FindingConfidences.Confirmed : FindingConfidences.Heuristic, null, null,
            $"Dependência com vulnerabilidade conhecida: {package.Name}@{package.Version}",
            $"Atualize {package.Name} para uma versão sem a vulnerabilidade{(fixedIn is null ? "" : $" ({fixedIn} ou mais nova)")}; detalhes em https://osv.dev/vulnerability/{Uri.EscapeDataString(first.Id)}. O Spock não sabe se o código chama o trecho afetado: se não chama, aceite o risco com a justificativa.",
            "dependency-source");
    }

    private static JudgeResult DependencyJudge(DependencyScan scan)
    {
        string[] criteria = ["As dependências acrescentadas ou alteradas não têm vulnerabilidade conhecida na versão declarada (consulta a uma base pública, feita só a seu pedido)."];
        const string name = "Vulnerabilidades das dependências";
        return scan.State switch
        {
            DependencyScanStates.Unavailable => new JudgeResult(JudgeIds.Supply, name, ReviewVerdicts.NotRun, "Nenhuma fonte de vulnerabilidades está disponível nesta instalação: a consulta não rodou.", criteria, [], true),
            DependencyScanStates.Failed => new JudgeResult(JudgeIds.Supply, name, ReviewVerdicts.NotRun, $"A consulta a {scan.Source} não respondeu ({scan.FailureCode}): ela não rodou, e isso não é aprovação.", criteria, [], true),
            DependencyScanStates.Nothing => new JudgeResult(JudgeIds.Supply, name, ReviewVerdicts.NotRun, "A alteração não acrescentou nem mudou nenhuma dependência com versão que o Spock leia: não havia o que consultar.", criteria, [], true),
            _ when scan.Affected > 0 => new JudgeResult(JudgeIds.Supply, name, ReviewVerdicts.ApprovedWithWarnings,
                $"{scan.Affected} pacote(s) de {scan.Packages} consultado(s) têm vulnerabilidade conhecida; só bloqueia o pin exato com gravidade alta (confirmado).", criteria, [], true),
            _ => new JudgeResult(JudgeIds.Supply, name, ReviewVerdicts.Approved, $"{scan.Packages} pacote(s) consultado(s) em {scan.Source}, nenhum com vulnerabilidade conhecida na versão declarada.", criteria, [], true)
        };
    }

    // O arquivo como foi revisado: o da pasta de trabalho na revisão das alterações locais, e o do commit nas revisões de branch e de commit.
    // Só dos arquivos que a revisão analisa, e nunca dos que guardam credencial. Falha ao ler um arquivo só tira o contexto dele.
    private async Task<IReadOnlyDictionary<string, string>> LoadFileContextAsync(string root, ChangeSet changes, CancellationToken ct)
    {
        var contents = new Dictionary<string, string>(StringComparer.Ordinal);
        var project = filesFactory.Open(root);
        foreach (var file in changes.Files.Where(file => file.Analyzable && file.Hunks.Count > 0 && Mariliz.Application.Security.SensitiveFiles.Severity(file.Path) is null).Take(ModelReviewer.MaxContextFiles))
        {
            var text = changes.Mode == ReviewModes.WorkingTree ? project.ReadText(file.Path)
                : changes.HeadCommit is { } commit ? await git.ReadFileAtAsync(root, commit, file.Path, ct) : null;
            if (text is { Length: > 0 and <= GitChangeReader.MaxFileAtBytes }) contents[file.Path] = text;
        }
        return contents;
    }

    public const int MaxCallerFiles = 8;
    public const int MaxCallersPerFile = 4;

    // Quem usa o arquivo alterado, para o caso em que o defeito está no chamador. Vem do mapa do índice (o que já foi indexado) e o texto
    // do chamador é o da pasta de trabalho de hoje; o que não existe mais ou guarda credencial fica de fora. Sem mapa, a revisão segue como era.
    private async Task<IReadOnlyList<CallerContext>> LoadCallersAsync(string projectId, string root, ChangeSet changes, List<string> limitations, CancellationToken ct)
    {
        if (structure is null) return [];
        var changed = changes.Files.Where(file => file.Analyzable && file.Hunks.Count > 0 && file.Status != FileStatuses.Deleted).Select(file => file.Path).Take(MaxCallerFiles).ToList();
        if (changed.Count == 0) return [];
        if (await structure.NeighborsAsync(projectId, changed, ct, root) is not { } neighbors)
        {
            limitations.Add("O mapa de dependências do índice não estava disponível: o modelo não viu quem usa os arquivos alterados.");
            return [];
        }

        var project = filesFactory.Open(root);
        var alsoChanged = changes.Files.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        var callers = new List<CallerContext>();
        var staleCallers = 0;
        foreach (var path in changed)
        {
            if (!neighbors.TryGetValue(path, out var found)) continue;
            // O código de produção primeiro (é onde o defeito do chamador mora), depois os testes; arquivo que a própria alteração mexe já está no diff.
            var chosen = found.Where(item => item.Direction == "in" && !alsoChanged.Contains(item.Path) && Mariliz.Application.Security.SensitiveFiles.Severity(item.Path) is null)
                .OrderBy(item => item.Kind == MapKinds.Tests ? 1 : 0).ThenBy(item => item.Path, StringComparer.Ordinal).Take(MaxCallersPerFile);
            foreach (var item in chosen)
            {
                var text = project.ReadText(item.Path);
                if (text is not { Length: > 0 }) continue;
                callers.Add(new CallerContext(path, item.Path, item.Kind, MentionLines(text, path)));
                if (item.Stale == true) staleCallers++;
            }
        }
        // O texto do chamador é o de hoje; a relação é a que o índice leu. Quando o trecho mudou, o modelo precisa saber que a ligação pode ser outra.
        if (staleCallers > 0)
            limitations.Add($"{staleCallers} dos chamadores mudou desde a indexação: a ligação deles com o arquivo alterado pode não ser mais a que o índice leu.");
        if (callers.Count > 0)
            limitations.Add($"O modelo também recebeu {callers.Count} chamador(es) de {callers.Select(caller => caller.ChangedPath).Distinct().Count()} arquivo(s) alterado(s), do mapa do índice (até {MaxCallersPerFile} por arquivo, trechos da pasta de trabalho de hoje, sem os com cara de segredo). O mapa é do que foi indexado: um chamador novo ainda não indexado não aparece.");
        return callers;
    }

    // As linhas do chamador que citam o arquivo pelo nome (sem pasta nem extensão): o uso, não o arquivo inteiro.
    private static IReadOnlyList<(int Line, string Text)> MentionLines(string text, string changedPath)
    {
        var stem = Path.GetFileNameWithoutExtension(changedPath);
        if (stem.Length < 3) return [];
        return [.. text.Replace("\r\n", "\n").Split('\n').Select((line, i) => (Line: i + 1, Text: line))
            .Where(item => item.Text.Contains(stem, StringComparison.OrdinalIgnoreCase)).Take(ModelReviewer.MaxCallerLines)];
    }

    // As regras do design system (QR-UI-001 a 004) rodam com a decisão de design system; as do formato (QR-UI-005 e 006), com a análise gravada;
    // as da estrutura de pastas (QR-UI-007 a 010), com a estrutura por feature gravada no desenho.
    private static bool RuleApplies(ReviewRule rule, Mariliz.Application.Design.InterfaceDecision? design, Mariliz.Application.Design.InterfaceLayout? layout) => rule.Id switch
    {
        ReviewRules.UiOffDecidedPattern or ReviewRules.UiListWithoutDecidedParts => layout is not null,
        ReviewRules.StructureFlatFolder or ReviewRules.StructureServiceEffect or ReviewRules.StructureCrossFeatureImport or ReviewRules.StructureDuplicatedHelper => layout?.Structure is { UsesFeatureFolders: true },
        _ => design is not null
    };

    private static bool RuleRan(ReviewRule rule, Extras extras) => rule.Judge switch
    {
        JudgeIds.Supply => extras.DependencyScanRan,
        JudgeIds.Model => rule.Id == ReviewRules.Conformance ? extras.ConformanceRan : extras.ModelRan,
        JudgeIds.Requirements => extras.RequirementsRan,
        JudgeIds.Execution => extras.Gates is not null,
        _ => true
    };

    private static JudgeResult ModelJudge(ModelReviewOutcome outcome)
    {
        string[] criteria = ["Um modelo procura defeitos que os padrões não alcançam; o que ele aponta só vale com linha do diff e nunca bloqueia."];
        if (outcome.Run.State != ModelRunStates.Used)
            return new JudgeResult(JudgeIds.Model, "Revisão por modelo de IA", ReviewVerdicts.NotRun, FailureText(outcome.Run.FailureCode), criteria, [], false);
        var reason = outcome.Findings.Count == 0
            ? $"O modelo {outcome.Run.Model} não apontou defeito nas linhas adicionadas (isso não prova que não há)."
            : $"{outcome.Findings.Count} hipótese(s) do modelo {outcome.Run.Model}, todas com linha do diff; nenhuma bloqueia.";
        return new JudgeResult(JudgeIds.Model, "Revisão por modelo de IA", outcome.Findings.Count == 0 ? ReviewVerdicts.Approved : ReviewVerdicts.ApprovedWithWarnings, reason, criteria, [], false);
    }

    private static JudgeResult RequirementsJudge(RequirementsOutcome outcome)
    {
        string[] criteria = ["A alteração atende os critérios de aceite, e dá para apontar a linha do diff que atende cada um."];
        if (outcome.Run.State != ModelRunStates.Used)
            return new JudgeResult(JudgeIds.Requirements, "Requisitos", ReviewVerdicts.NotRun, FailureText(outcome.Run.FailureCode), criteria, [], false);
        var met = outcome.Checks.Count(check => check.Status == RequirementStatuses.Met);
        var rest = outcome.Checks.Count - met;
        return new JudgeResult(JudgeIds.Requirements, "Requisitos", rest == 0 ? ReviewVerdicts.Approved : ReviewVerdicts.ApprovedWithWarnings,
            rest == 0 ? $"Os {met} critério(s) têm uma linha do diff como evidência."
                      : $"{met} de {outcome.Checks.Count} critério(s) com evidência no diff; {rest} sem evidência, parcial ou não atendido (hipótese do modelo, a conferir).",
            criteria, [], false);
    }

    private static JudgeResult ExecutionJudge(IReadOnlyList<GateResult> gates)
    {
        string[] criteria = ["As verificações que o próprio projeto define (build, testes, lint) passam com a alteração."];
        var failed = gates.Count(gate => gate.State == GateStates.Failed);
        var notRun = gates.Count(gate => gate.State is GateStates.Blocked or GateStates.NotRun or GateStates.TimedOut or GateStates.Cancelled);
        var verdict = failed > 0 ? ReviewVerdicts.Rejected : notRun > 0 ? ReviewVerdicts.Inconclusive : ReviewVerdicts.Approved;
        var reason = failed > 0 ? $"{failed} verificação(ões) falharam: é um fato do projeto, não uma opinião."
            : notRun > 0 ? $"{notRun} verificação(ões) não rodaram ou não terminaram; sem o resultado delas não há aprovação."
            : $"As {gates.Count} verificação(ões) passaram.";
        return new JudgeResult(JudgeIds.Execution, "Verificações do projeto", verdict, reason, criteria, [], true);
    }

    private static FindingDraft RequirementDraft(RequirementCheck check)
    {
        var status = check.Status switch { RequirementStatuses.Partial => "atendido em parte", RequirementStatuses.NotMet => "não atendido", _ => "sem evidência" };
        var onLine = check.Path is not null && check.Line is not null;
        return new FindingDraft(ReviewRules.RequirementNotMet, check.Path ?? "requisitos", check.Line, check.Excerpt ?? ChangeDetectors.Excerpt(check.Text),
            onLine ? EvidenceRelations.AddedLine : EvidenceRelations.Requirement, null,
            $"Critério {check.Index} ({status}): {check.Text}{(string.IsNullOrWhiteSpace(check.Note) ? "" : $" Observação do modelo: {check.Note}")}",
            "requirements-judge", check.Status == RequirementStatuses.Unknown ? QualitySeverities.Low : QualitySeverities.Medium, null, null, null, null, null, "model");
    }

    private static FindingDraft GateDraft(GateResult gate)
    {
        var timedOut = gate.State == GateStates.TimedOut;
        return new FindingDraft(ReviewRules.GateFailed, gate.Directory, null, CauseExcerpt(gate.LogTail, gate.Command), EvidenceRelations.GateOutput, null,
            $"`{gate.Command}` ({gate.Origin}): {gate.Summary}", "quality-gate",
            timedOut ? QualitySeverities.Medium : null, timedOut ? FindingConfidences.Heuristic : null, null, null, $"Verificação do projeto {(timedOut ? "não terminou" : "falhou")}: {gate.Kind}", null, null);
    }

    private static readonly System.Text.RegularExpressions.Regex Cause = new(
        @"\b(error|erro|assert\w*|expected|actual|fail\w*|falh\w*|exception|cannot|unexpected)\b|ERR_|✗|×",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly System.Text.RegularExpressions.Regex Banner = new(@"^(Node\.js v|npm (notice|warn)|> )", System.Text.RegularExpressions.RegexOptions.Compiled);

    // O fim da saída costuma ser a versão da ferramenta, não a causa. O trecho do achado junta até três das últimas linhas que falam
    // de erro (fora os quadros da pilha); sem nenhuma, vale a última linha que não seja só um cabeçalho.
    internal static string CauseExcerpt(string? tail, string fallback)
    {
        var lines = (tail ?? "").Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith("at ", StringComparison.Ordinal)).ToList();
        var hits = lines.Where(line => Cause.IsMatch(line)).TakeLast(3).ToList();
        var pick = hits.Count > 0 ? string.Join(" | ", hits) : lines.LastOrDefault(line => !Banner.IsMatch(line)) ?? fallback;
        return ChangeDetectors.Excerpt(pick);
    }

    private static string FailureText(string? code) => code switch
    {
        "MODEL_NOT_CONFIGURED" => "Nenhum provedor de IA está configurado: configure um em Configurações para pedir a revisão por modelo.",
        "MODEL_TIMEOUT" => "O modelo não respondeu no prazo; a revisão por modelo não rodou.",
        "MODEL_OUTPUT_INVALID" => "A resposta do modelo veio fora do formato esperado e foi descartada.",
        "NOTHING_TO_REVIEW" => "Não havia linha adicionada em arquivo analisado para enviar ao modelo.",
        null => "A revisão por modelo não rodou.",
        _ => $"O provedor falhou ({code}); a revisão por modelo não rodou."
    };
}
