using Mariliz.Application.Context;
using Mariliz.Core.Discovery;

namespace Mariliz.Application.Analysis;

// Descreve o que o código é hoje, com evidência; não diz o que ele deveria ser. Quem compara com as referências é outro passo.
public sealed record ArchitectureReport(
    string ProjectId,
    DateTimeOffset AnalyzedAt,
    IReadOnlyList<DotnetProjectNode> DotnetProjects,
    IReadOnlyList<FrontendModule> Frontends,
    IReadOnlyList<ArchitectureFinding> Findings,
    IReadOnlyList<OwnImplementation> OwnImplementations,
    ArchitectureProvenance Provenance);

public sealed record DotnetProjectNode(string Path, string Name, string Layer, IReadOnlyList<string> References, IReadOnlyList<string> Frameworks, bool Tested);

public sealed record FrontendModule(string Root, string Source, IReadOnlyList<string> Folders, IReadOnlyList<string> Features,
    IReadOnlyList<string> FeatureDependencies, bool LayerLint);

/// <param name="Confidence">A classe da relação que prova o achado (<see cref="MapConfidence"/>: <c>declared</c> para o manifesto, <c>extracted</c> ou <c>inferred</c> para o código); nula quando o achado não vem de uma relação.</param>
public sealed record ArchitectureFinding(string Code, string Severity, string Title, IReadOnlyList<Evidence> Evidence, string? Confidence = null);

/// <summary>Uma relação que o índice não afirma (<see cref="MapConfidence.Ambiguous"/>): nunca vira violação, e o relatório a mostra com o que ela pode ser.</summary>
public sealed record ArchitectureAttentionPoint(string Code, string Title, IReadOnlyList<Evidence> Evidence, IReadOnlyList<string> Candidates);

/// <param name="Scope">Onde o ciclo foi achado (<see cref="ArchitectureCycleScopes"/>).</param>
public sealed record ArchitectureCycle(string Scope, IReadOnlyList<string> Nodes, IReadOnlyList<string> Example);

/// <summary>
/// De onde o relatório veio e o que ele não enxerga: sempre presente. <paramref name="FallbackReason"/> só existe quando <paramref name="Source"/> é
/// <see cref="ArchitectureSources.Fallback"/>; <paramref name="GraphRevision"/> só quando veio do índice.
/// </summary>
public sealed record ArchitectureProvenance(
    string Source, string? FallbackReason, int? GraphRevision, IReadOnlyList<ArchitectureCycle> Cycles, IReadOnlyList<ArchitectureAttentionPoint> Attention,
    IReadOnlyList<ReachBlindSpot> BlindSpots, IReadOnlyList<string> Limitations);

public static class ArchitectureSources
{
    /// <summary>As relações entre arquivos, a confiança e os ciclos vieram do mapa do índice.</summary>
    public const string Index = "index";
    /// <summary>Sem o mapa: o grafo vem dos manifestos e, no frontend, de uma leitura textual dos imports.</summary>
    public const string Fallback = "fallback";
}

public static class ArchitectureFallbackReasons
{
    public const string NotConsulted = "O chamador não consultou o mapa do índice: as relações vêm só dos manifestos e, no frontend, da leitura textual dos imports.";
    public const string NotIndexed = "O projeto ainda não tem índice: as relações vêm só dos manifestos e, no frontend, da leitura textual dos imports.";
    public const string NoMap = "O mapa do índice não respondeu (projeto sem índice, motor fora do ar ou resposta fora do contrato): as relações vêm só dos manifestos e, no frontend, da leitura textual dos imports.";
}

public static class ArchitectureBlindSpotKinds
{
    /// <summary>O relatório não tem o mapa do índice: nenhuma relação tem confiança e os ciclos não foram procurados.</summary>
    public const string NoMap = "no_map";
}

public static class ArchitectureLimitations
{
    public static readonly IReadOnlyList<string> Always =
    [
        "O relatório descreve o que o código é hoje; não o compara com uma referência.",
        "Só projetos .NET e frontends React ou Next são analisados; outras linguagens não entram.",
        "Chamada por reflexão, injeção por nome e import dinâmico não aparecem como dependência.",
    ];

    public const string NoMapEdges = "Sem o mapa do índice nenhuma relação tem confiança nem linhas de evidência, e os ciclos não são procurados.";
}

public static class ArchitectureCycleScopes
{
    public const string DotnetProjects = "dotnet-projects";
    public const string FrontendPackages = "frontend-packages";
    public const string Features = "features";
}

public static class ArchitectureAttentionCodes
{
    public const string AmbiguousDependency = "ambiguous-dependency";
}

public static class ArchitectureFindingCodes
{
    public const string DependencyDirection = "dependency-direction";
    public const string FrameworkInDomain = "framework-in-domain";
    public const string InfrastructureInApplication = "infrastructure-in-application";
    public const string FeatureCrossImport = "feature-cross-import";
    public const string SharedImportsFeature = "shared-imports-feature";
    public const string NoLayerLint = "no-layer-lint";
    public const string LargeFile = "large-file";
    public const string UntestedProject = "untested-project";
    public const string UntestedFeature = "untested-feature";
    public const string DependencyCycle = "dependency-cycle";
}

public static class ArchitectureSeverities
{
    // Fere a direção das camadas: o agente não deve repetir.
    public const string Warning = "warning";
    // Fato para ponderar (tamanho, falta de teste), não erro.
    public const string Info = "info";
}

public static class ArchitectureLayers
{
    public const string Domain = "domain";
    public const string Application = "application";
    public const string Infrastructure = "infrastructure";
    public const string Host = "host";
    public const string Shared = "shared";
    public const string Tests = "tests";
    public const string Unknown = "unknown";
}
