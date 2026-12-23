using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Rules;
using YamlDotNet.Core;

namespace Mariliz.Application.Quality.Delivery;

public static class DeliveryGateIds
{
    public const string CriteriaPresent = "DG-001";
    public const string ReviewFresh = "DG-002";
    public const string NoOpenCritical = "DG-003";
    public const string TestsObserved = "DG-004";
    public const string CriteriaWithEvidence = "DG-005";
    public const string ScopeWithinPlan = "DG-006";
    public const string ScreensChecked = "DG-007";
}

/// <param name="Mode">O que acontece quando o gate falha: blocking bloqueia, warning pede entrada da pessoa, informative só registra.</param>
/// <param name="Mandatory">O piso: o projeto pode endurecer o gate, nunca afrouxá-lo.</param>
public sealed record DeliveryGateDefinition(string Id, string Name, string Indicator, string Mode, bool Mandatory, string Description);

public static class DeliveryGateCatalog
{
    /// <summary>O padrão é conservador: só o que é fato (achado crítico, revisão velha, teste que falhou) bloqueia; o resto pede uma pessoa.</summary>
    public static readonly IReadOnlyList<DeliveryGateDefinition> All =
    [
        new(DeliveryGateIds.CriteriaPresent, "Contexto mínimo: há critérios de aceite", IndicatorIds.Coverage, RuleModes.Warning, false,
            "A entrega tem ao menos um critério de aceite identificado. Sem critério o gate não reprova: pede que alguém informe (needs_input)."),
        new(DeliveryGateIds.ReviewFresh, "A revisão vale para o código de agora", IndicatorIds.Confidence, RuleModes.Blocking, true,
            "A pasta de trabalho é a que a revisão leu. Revisão desatualizada bloqueia; frescor desconhecido pede uma nova revisão."),
        new(DeliveryGateIds.NoOpenCritical, "Nenhum achado crítico ou bloqueante em aberto", IndicatorIds.Code, RuleModes.Blocking, true,
            "Nenhum achado bloqueante nem de gravidade crítica sem decisão de descarte ou de risco aceito."),
        new(DeliveryGateIds.TestsObserved, "Testes observados e passando", IndicatorIds.Tests, RuleModes.Blocking, true,
            "Uma execução de testes foi observada e passou. Teste que falhou bloqueia; sem execução observada, pede entrada (tests_not_observed)."),
        new(DeliveryGateIds.CriteriaWithEvidence, "Critérios com evidência", IndicatorIds.Coverage, RuleModes.Warning, false,
            "A cobertura de requisitos alcança o mínimo (padrão: todos os critérios). Abaixo disso o gate pede conferência; o projeto pode torná-lo bloqueante."),
        new(DeliveryGateIds.ScopeWithinPlan, "Alteração dentro do escopo do plano", IndicatorIds.Plan, RuleModes.Informative, false,
            "Nenhum arquivo alterado fora dos passos do plano (padrão: só informa; o projeto pode endurecer)."),
        new(DeliveryGateIds.ScreensChecked, "Telas conferidas em navegador", IndicatorIds.Tests, RuleModes.Blocking, true,
            "Quando a alteração mexe em tela e o projeto tem o script check:visual, a conferência em celular e computador foi observada e passou. Falhou bloqueia; sem execução observada, pede entrada (visual_not_observed). Sem tela alterada ou sem o script, não se aplica.")
    ];

    public const double DefaultMinCoverage = 1.0;
    public const int DefaultMaxExtraFiles = 0;

    public static DeliveryGateDefinition? Find(string id) => All.FirstOrDefault(gate => string.Equals(gate.Id, id, StringComparison.Ordinal));
}

public static class GatePolicyIssueCodes
{
    public const string SectionInvalid = "delivery-gates-section-invalid";
    public const string MissingId = "missing-id";
    public const string UnknownGate = "unknown-gate";
    public const string Duplicate = "duplicate-gate";
    public const string InvalidMode = "invalid-mode";
    public const string MandatoryWeakened = "mandatory-weakened";
    public const string InvalidThreshold = "invalid-threshold";
    public const string ParameterNotApplicable = "parameter-not-applicable";
}

public sealed record DeliveryGateDeclaration(string Id, string? Mode, double? MinCoverage, int? MaxExtraFiles);

public sealed record ProjectGateDeclarations(IReadOnlyList<DeliveryGateDeclaration> Declared, IReadOnlyList<GatePolicyIssue> Issues)
{
    public static ProjectGateDeclarations None { get; } = new([], []);

    public bool IsEmpty => Declared.Count == 0 && Issues.Count == 0;
}

/// <summary>
/// Lê a seção <c>deliveryGates:</c> do arquivo de declaração do projeto, no mesmo padrão de <c>rules:</c>. Só leitura. Uma seção
/// malformada vira um aviso, nunca uma falha, e o valor recusado é ignorado.
/// </summary>
/// <remarks>
/// <code>
/// deliveryGates:
///   - id: DG-005
///     mode: blocking        # informative, warning ou blocking
///     minCoverage: 0.8      # só DG-005: de 0 a 1
///   - id: DG-006
///     mode: warning
///     maxExtraFiles: 3      # só DG-006
/// </code>
/// </remarks>
public static class DeliveryGatePolicyReader
{
    private sealed class Document
    {
        public List<Entry>? DeliveryGates { get; set; }
    }

    private sealed class Entry
    {
        public string? Id { get; set; }
        public string? Mode { get; set; }
        public double? MinCoverage { get; set; }
        public int? MaxExtraFiles { get; set; }
    }

    public static ProjectGateDeclarations Read(IProjectFiles files)
    {
        var name = files.Naming().Declaration;
        var text = files.ReadText(name);
        return text is null ? ProjectGateDeclarations.None : Parse(text, name);
    }

    public static ProjectGateDeclarations Parse(string yaml, string fileName = "spock.yaml")
    {
        Document? document;
        try
        {
            document = YamlFiles.Reader.Deserialize<Document>(yaml);
        }
        catch (YamlException)
        {
            // Um arquivo que não lê como YAML já é problema da declaração; aqui só se sabe que a seção não foi lida.
            return new ProjectGateDeclarations([], [new GatePolicyIssue("", GatePolicyIssueCodes.SectionInvalid, $"A seção deliveryGates de {fileName} não pôde ser lida: o arquivo ou a seção não estão em YAML válido, ou um número está mal escrito.")]);
        }
        if (document?.DeliveryGates is null) return ProjectGateDeclarations.None;

        var declared = new List<DeliveryGateDeclaration>();
        var issues = new List<GatePolicyIssue>();
        foreach (var entry in document.DeliveryGates)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Id))
            {
                issues.Add(new GatePolicyIssue("", GatePolicyIssueCodes.MissingId, $"Um item de deliveryGates em {fileName} não tem id."));
                continue;
            }
            declared.Add(new DeliveryGateDeclaration(entry.Id.Trim(), string.IsNullOrWhiteSpace(entry.Mode) ? null : entry.Mode.Trim().ToLowerInvariant(), entry.MinCoverage, entry.MaxExtraFiles));
        }
        return new ProjectGateDeclarations(declared, issues);
    }
}

public static class GateSources
{
    public const string Engine = "engine";
    public const string Project = "project";
}

public sealed record ResolvedGate(DeliveryGateDefinition Definition, string Mode, string Source, double MinCoverage, int MaxExtraFiles);

public sealed record GatePolicy(IReadOnlyList<ResolvedGate> Gates, IReadOnlyList<GatePolicyIssue> Issues)
{
    public static GatePolicy Default { get; } = DeliveryGatePolicyResolver.Resolve(ProjectGateDeclarations.None);

    public string Source => Gates.Any(gate => gate.Source == GateSources.Project) ? GateSources.Project : GateSources.Engine;
}

/// <summary>
/// Junta o padrão do motor com o que o projeto declarou. O projeto pode endurecer qualquer gate e ajustar à vontade os que não são
/// do piso, mas nunca afrouxar um gate obrigatório. O valor recusado é ignorado e vira um aviso; o resto da declaração continua valendo.
/// </summary>
public static class DeliveryGatePolicyResolver
{
    public static GatePolicy Resolve(ProjectGateDeclarations declared)
    {
        var issues = new List<GatePolicyIssue>(declared.Issues);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var accepted = new Dictionary<string, (string? Mode, double? MinCoverage, int? MaxExtraFiles)>(StringComparer.Ordinal);

        foreach (var declaration in declared.Declared)
        {
            var gate = DeliveryGateCatalog.Find(declaration.Id);
            if (gate is null)
            {
                issues.Add(new GatePolicyIssue(declaration.Id, GatePolicyIssueCodes.UnknownGate, $"O gate {declaration.Id} não existe neste motor: o ajuste foi ignorado."));
                continue;
            }
            if (!seen.Add(gate.Id))
            {
                issues.Add(new GatePolicyIssue(gate.Id, GatePolicyIssueCodes.Duplicate, $"O gate {gate.Id} aparece mais de uma vez em deliveryGates: vale só o primeiro."));
                continue;
            }

            string? mode = null;
            if (declaration.Mode is { } wanted)
            {
                if (!RuleModes.IsKnown(wanted))
                    issues.Add(new GatePolicyIssue(gate.Id, GatePolicyIssueCodes.InvalidMode, $"O modo '{wanted}' de {gate.Id} não existe (use {string.Join(", ", RuleModes.All)})."));
                else if (gate.Mandatory && RuleModes.Rank(wanted) < RuleModes.Rank(gate.Mode))
                    issues.Add(new GatePolicyIssue(gate.Id, GatePolicyIssueCodes.MandatoryWeakened, $"{gate.Id} é um gate obrigatório: o projeto pode endurecer o modo, não afrouxá-lo ('{wanted}' foi ignorado)."));
                else if (wanted != gate.Mode) mode = wanted;
            }

            double? minCoverage = null;
            if (declaration.MinCoverage is { } coverage)
            {
                if (gate.Id != DeliveryGateIds.CriteriaWithEvidence)
                    issues.Add(new GatePolicyIssue(gate.Id, GatePolicyIssueCodes.ParameterNotApplicable, $"minCoverage só vale para {DeliveryGateIds.CriteriaWithEvidence}: foi ignorado em {gate.Id}."));
                else if (double.IsNaN(coverage) || coverage < 0 || coverage > 1)
                    issues.Add(new GatePolicyIssue(gate.Id, GatePolicyIssueCodes.InvalidThreshold, $"minCoverage de {gate.Id} precisa estar entre 0 e 1: {coverage} foi ignorado."));
                else minCoverage = coverage;
            }

            int? maxExtra = null;
            if (declaration.MaxExtraFiles is { } extra)
            {
                if (gate.Id != DeliveryGateIds.ScopeWithinPlan)
                    issues.Add(new GatePolicyIssue(gate.Id, GatePolicyIssueCodes.ParameterNotApplicable, $"maxExtraFiles só vale para {DeliveryGateIds.ScopeWithinPlan}: foi ignorado em {gate.Id}."));
                else if (extra < 0)
                    issues.Add(new GatePolicyIssue(gate.Id, GatePolicyIssueCodes.InvalidThreshold, $"maxExtraFiles de {gate.Id} não pode ser negativo: {extra} foi ignorado."));
                else maxExtra = extra;
            }

            if (mode is not null || minCoverage is not null || maxExtra is not null) accepted[gate.Id] = (mode, minCoverage, maxExtra);
        }

        var resolved = DeliveryGateCatalog.All.Select(gate =>
        {
            if (!accepted.TryGetValue(gate.Id, out var value))
                return new ResolvedGate(gate, gate.Mode, GateSources.Engine, DeliveryGateCatalog.DefaultMinCoverage, DeliveryGateCatalog.DefaultMaxExtraFiles);
            return new ResolvedGate(gate, value.Mode ?? gate.Mode, GateSources.Project, value.MinCoverage ?? DeliveryGateCatalog.DefaultMinCoverage,
                value.MaxExtraFiles ?? DeliveryGateCatalog.DefaultMaxExtraFiles);
        }).ToList();
        return new GatePolicy(resolved, issues);
    }
}
