using System.Globalization;

namespace Mariliz.Application.Management;

public static class DestinationCatalogStates
{
    public const string Listed = "listed";
    // A tecnologia está no catálogo, a linha não: o suporte fica sem dado em vez de inventado.
    public const string LineUnknown = "line-unknown";
    public const string TechnologyUnknown = "technology-unknown";
}

/// <summary>Uma versão candidata do destino, com o suporte como o catálogo embutido dizia no instante do registro.</summary>
/// <param name="TechnologyId">O id do catálogo; nulo quando a tecnologia está fora dele.</param>
/// <param name="Catalog">listed, line-unknown ou technology-unknown (DestinationCatalogStates).</param>
/// <param name="Channel">lts, sts, current, stable ou preview; nulo fora do catálogo.</param>
/// <param name="Status">active, maintenance, eol, preview, vendor ou unknown; nulo fora do catálogo.</param>
/// <param name="Eol">Fim de suporte da linha; nulo quando a fonte não publica ou a linha está fora do catálogo.</param>
/// <param name="Latest">A versão mais nova da linha no catálogo.</param>
/// <param name="Recommended">A linha que a política de versões recomendava para produção naquele dia; nula sem recomendação.</param>
public sealed record DestinationVersion(
    string? TechnologyId,
    string Name,
    string Cycle,
    string Catalog,
    string? Channel,
    string? Status,
    string? Eol,
    string? Latest,
    string? Recommended);

public sealed record DestinationConstraints(string? Database, string? Hosting, string? Pipeline);

public sealed record DiscardedAlternative(string Option, string Reason);

/// <param name="Name">O nome do projeto no dia do registro.</param>
public sealed record DestinationProject(string ProjectId, string Name);

/// <summary>Os campos estruturados da decisão do destino da modernização. O suporte vem do catálogo, nunca do pedido.</summary>
/// <param name="CatalogGeneratedAt">De quando é o catálogo que respondeu pelo suporte.</param>
/// <param name="Project">O projeto de destino, quando ele já existe e está autorizado.</param>
public sealed record DecisionDestination(
    IReadOnlyList<DestinationVersion> Versions,
    DateTimeOffset CatalogGeneratedAt,
    DestinationConstraints Constraints,
    IReadOnlyList<DiscardedAlternative> Discarded,
    DestinationProject? Project);

public static class Supersession
{
    // De cada decisão substituída para a que a substituiu. Duas apontando para a mesma: vale a mais recente.
    public static IReadOnlyDictionary<string, string> ReplacedBy(IReadOnlyList<ManagementDecision> decisions) =>
        decisions.Where(decision => decision.Supersedes is not null)
            .GroupBy(decision => decision.Supersedes!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(item => item.RecordedAt).ThenBy(item => item.Id, StringComparer.Ordinal).First().Id,
                StringComparer.Ordinal);
}

// O texto da decisão do destino para quem lê em linhas (memória de decisões, MCP). A tela monta o próprio a partir dos campos.
public static class DestinationText
{
    public const string NoData = "Sem dado";

    public static string Version(DestinationVersion version) => version.Catalog switch
    {
        DestinationCatalogStates.TechnologyUnknown =>
            $"{version.Name} {version.Cycle} (tecnologia fora do catálogo de versões: suporte e fim de suporte {NoData})",
        DestinationCatalogStates.LineUnknown =>
            $"{version.Name} {version.Cycle} (linha fora do catálogo de versões: suporte e fim de suporte {NoData}{Policy(version)})",
        _ => $"{version.Name} {version.Cycle} ({Channel(version.Channel)}, {Status(version.Status)}, fim de suporte: {version.Eol ?? NoData}{Policy(version)})"
    };

    public static string Channel(string? channel) => channel switch
    {
        "lts" => "LTS",
        "sts" => "STS",
        "current" => "linha atual",
        "stable" => "linha estável",
        "preview" => "pré-lançamento",
        null or "" => $"canal {NoData}",
        _ => channel
    };

    public static string Status(string? status) => status switch
    {
        "active" => "suporte ativo",
        "maintenance" => "em manutenção",
        "eol" => "sem suporte",
        "preview" => "ainda não lançada",
        "vendor" => "suporte depende do fornecedor",
        _ => $"suporte {NoData}"
    };

    public static string Versions(DecisionDestination destination) => string.Join("; ", destination.Versions.Select(Version));

    public static string Constraints(DestinationConstraints constraints) =>
        $"banco: {constraints.Database ?? NoData}; hospedagem: {constraints.Hosting ?? NoData}; pipeline: {constraints.Pipeline ?? NoData}";

    public static string Discarded(DecisionDestination destination) =>
        destination.Discarded.Count == 0 ? NoData : string.Join("; ", destination.Discarded.Select(item => $"{item.Option} (motivo: {item.Reason})"));

    public static string Project(DecisionDestination destination) =>
        destination.Project is { } project ? $"{project.Name} ({project.ProjectId})" : NoData;

    /// <param name="supersededBy">A decisão que substituiu esta; nulo quando ela é a que vale.</param>
    public static IEnumerable<string> Lines(DecisionDestination destination, string? supersedes, string? supersededBy)
    {
        if (supersededBy is not null) yield return $"SUBSTITUÍDA por {supersededBy}: não é mais o destino que vale.";
        yield return $"Destino: {Versions(destination)}.";
        yield return $"Suporte lido do catálogo de versões de {destination.CatalogGeneratedAt.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}, sem consulta à rede.";
        yield return $"Restrições operacionais: {Constraints(destination.Constraints)}.";
        yield return $"Alternativas descartadas: {Discarded(destination)}.";
        yield return $"Projeto de destino: {Project(destination)}.";
        if (supersedes is not null) yield return $"Substitui a decisão {supersedes}.";
    }

    private static string Policy(DestinationVersion version) =>
        version.Recommended is null ? "; sem recomendação da política na data"
        : version.Recommended == version.Cycle ? "; é a linha que a política recomendava na data"
        : $"; a política recomendava a linha {version.Recommended} na data";
}
