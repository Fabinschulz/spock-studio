using Mariliz.Application.Compatibility;
using Mariliz.Application.Execution;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Analysis;

/// <param name="Technology">O id ou o nome do catálogo; fora dele, o nome que a pessoa escreveu.</param>
/// <param name="Version">A linha candidata (22, 10.0) ou uma versão dela (22.11.0).</param>
public sealed record DestinationVersionRequest(string Technology, string Version);

public sealed record DestinationRequest(
    IReadOnlyList<DestinationVersionRequest> Versions,
    string Rationale,
    string? Database,
    string? Hosting,
    string? Pipeline,
    IReadOnlyList<DiscardedAlternative> Discarded,
    string? DestinationProjectId);

/// <param name="SupersededBy">A decisão que substituiu esta; nulo na que vale.</param>
public sealed record DestinationEntry(string Id, DateTimeOffset RecordedAt, string Title, string Decision, string? Rationale,
    DecisionDestination Destination, string? Supersedes, string? SupersededBy);

public sealed record DestinationLineOption(string Cycle, string Channel, string Status, string? Eol, string? Latest);

/// <param name="Recommended">A linha que a política recomenda hoje para produção; nula sem recomendação.</param>
public sealed record DestinationTechnologyOption(string Id, string Name, string? Recommended, IReadOnlyList<DestinationLineOption> Lines);

/// <summary>O que a tela oferece para escolher: as linhas do catálogo embutido e os outros projetos autorizados.</summary>
public sealed record DestinationOptions(DateTimeOffset CatalogGeneratedAt, IReadOnlyList<DestinationTechnologyOption> Technologies,
    IReadOnlyList<DestinationProject> Projects);

/// <param name="Current">A decisão do destino que vale; nula quando ninguém registrou.</param>
/// <param name="Previous">As substituídas, da mais recente para a mais antiga, até o teto.</param>
public sealed record ModernizationDestination(DestinationEntry? Current, IReadOnlyList<DestinationEntry> Previous, int PreviousTotal, DestinationOptions Options);

// O destino da modernização é uma decisão da pessoa: a versão candidata é escolha dela, com justificativa obrigatória, e o suporte
// de cada linha vem do catálogo embutido, nunca do pedido nem da rede. Uma decisão nova substitui a anterior apontando para ela.
public sealed class ModernizationDestinationService(WorkspaceAuthorizer workspace, DecisionService decisions, IClock clock, ReleaseCatalog? catalog = null)
{
    public const int MaxVersions = 8;
    public const int MaxTechnology = 60;
    public const int MaxVersion = 40;
    public const int MaxConstraint = 300;
    public const int MaxDiscarded = 10;
    public const int MaxOption = 120;
    public const int MaxReason = 500;
    public const int MaxPrevious = 20;

    private readonly object _gate = new();

    private ReleaseCatalog Catalog => catalog ?? ReleaseCatalog.Embedded;

    public ModernizationDestination Read(string projectId)
    {
        var all = decisions.All(projectId);
        var replacedBy = Supersession.ReplacedBy(all);
        var entries = all.Where(item => item.Destination is not null)
            .OrderByDescending(item => item.RecordedAt).ThenBy(item => item.Id, StringComparer.Ordinal)
            .Select(item => new DestinationEntry(item.Id, item.RecordedAt, item.Title, item.Decision, item.Rationale, item.Destination!, item.Supersedes,
                replacedBy.GetValueOrDefault(item.Id)))
            .ToList();
        var current = entries.FirstOrDefault(entry => entry.SupersededBy is null);
        var previous = entries.Where(entry => entry != current).ToList();
        return new ModernizationDestination(current, [.. previous.Take(MaxPrevious)], previous.Count, Options(projectId));
    }

    public (ModernizationDestination Destination, string DecisionId, bool Redacted) Record(string projectId, DestinationRequest request)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        if (string.IsNullOrWhiteSpace(request.Rationale))
            throw new ParamException("'rationale' é obrigatório: a decisão do destino guarda o porquê da versão escolhida.");

        var redacted = false;
        string Clean(string value, string name, int max)
        {
            var text = value.Trim();
            if (text.Length == 0) throw new ParamException($"'{name}' não pode ficar em branco.");
            if (text.Length > max) throw new ParamException($"'{name}' passa de {max} caracteres.");
            var safe = SecretScanner.RedactLines(text);
            redacted |= safe != text;
            return safe;
        }
        string? Optional(string? value, string name, int max) => string.IsNullOrWhiteSpace(value) ? null : Clean(value, name, max);

        if (request.Versions.Count == 0) throw new ParamException("Informe ao menos uma versão candidata em 'versions'.");
        if (request.Versions.Count > MaxVersions) throw new ParamException($"Uma decisão do destino guarda até {MaxVersions} versões candidatas.");
        if (request.Discarded.Count > MaxDiscarded) throw new ParamException($"Uma decisão do destino guarda até {MaxDiscarded} alternativas descartadas.");

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var versions = request.Versions
            .Select(item => Resolve(Clean(item.Technology, "versions.technology", MaxTechnology), Clean(item.Version, "versions.version", MaxVersion), today))
            .ToList();
        var repeated = versions.GroupBy(version => version.TechnologyId ?? version.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1);
        if (repeated is not null) throw new ParamException($"'{repeated.First().Name}' aparece mais de uma vez em 'versions': o destino tem uma versão candidata por tecnologia.");

        var constraints = new DestinationConstraints(
            Optional(request.Database, "constraints.database", MaxConstraint),
            Optional(request.Hosting, "constraints.hosting", MaxConstraint),
            Optional(request.Pipeline, "constraints.pipeline", MaxConstraint));
        var discarded = request.Discarded
            .Select(item => new DiscardedAlternative(Clean(item.Option, "discarded.option", MaxOption), Clean(item.Reason, "discarded.reason", MaxReason)))
            .ToList();
        var destination = new DecisionDestination(versions, Catalog.GeneratedAt, constraints, discarded, Project(projectId, request.DestinationProjectId));

        var names = string.Join(", ", versions.Select(version => $"{version.Name} {version.Cycle}"));
        var summary = $"Modernizar para {DestinationText.Versions(destination)}. Projeto de destino: {DestinationText.Project(destination)}.";
        // Ler a decisão que vale e gravar a que a substitui é uma operação só: duas ao mesmo tempo apontariam para a mesma anterior.
        lock (_gate)
        {
            var current = Read(projectId).Current;
            var (record, textRedacted) = decisions.Record(projectId, Limit($"Destino da modernização: {names}", DecisionService.MaxTitle),
                Limit(summary, DecisionService.MaxDecision), request.Rationale, [], DecisionOrigins.Destination, destination, current?.Id);
            return (Read(projectId), record.Id, redacted || textRedacted);
        }
    }

    private DestinationVersion Resolve(string technology, string version, DateOnly today)
    {
        var known = Catalog.Technologies.FirstOrDefault(item =>
            string.Equals(item.Id, technology, StringComparison.OrdinalIgnoreCase) || string.Equals(item.Name, technology, StringComparison.OrdinalIgnoreCase));
        if (known is null)
            return new DestinationVersion(null, technology, version, DestinationCatalogStates.TechnologyUnknown, null, null, null, null, null);

        var cycle = known.Lines.Any(line => line.Cycle == version) ? version : VersionCycles.Of(known, version);
        var line = known.Lines.FirstOrDefault(item => item.Cycle == cycle);
        var recommended = Recommended(known, today);
        return line is null
            ? new DestinationVersion(known.Id, known.Name, version, DestinationCatalogStates.LineUnknown, null, null, null, null, recommended)
            : new DestinationVersion(known.Id, known.Name, line.Cycle, DestinationCatalogStates.Listed, line.Channel, line.Status, line.Eol, line.Latest, recommended);
    }

    private string? Recommended(CatalogTechnology technology, DateOnly today) =>
        VersionPolicy.Recommend([technology.Id], VersionGoals.Production, Catalog, today).Technologies.FirstOrDefault()?.Choice?.Cycle;

    private DestinationProject? Project(string projectId, string? destinationProjectId)
    {
        if (string.IsNullOrWhiteSpace(destinationProjectId)) return null;
        var id = destinationProjectId.Trim();
        if (id == projectId)
            throw new ParamException("O projeto de destino é outro projeto. Quando a modernização acontece neste mesmo projeto, deixe o projeto de destino sem preencher.");
        if (!workspace.IsAuthorized(id))
            throw new EngineException("DESTINATION_PROJECT_NOT_AUTHORIZED", "O projeto de destino não está entre os projetos autorizados no Spock.");
        return new DestinationProject(id, workspace.DisplayNameOf(id));
    }

    private DestinationOptions Options(string projectId)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var technologies = Catalog.Technologies
            .Select(technology => new DestinationTechnologyOption(technology.Id, technology.Name, Recommended(technology, today),
                [.. technology.Lines.Select(line => new DestinationLineOption(line.Cycle, line.Channel, line.Status, line.Eol, line.Latest))]))
            .ToList();
        var projects = workspace.Projects().Where(project => project.ProjectId != projectId)
            .Select(project => new DestinationProject(project.ProjectId, project.DisplayName))
            .OrderBy(project => project.Name, StringComparer.OrdinalIgnoreCase).ThenBy(project => project.ProjectId, StringComparer.Ordinal)
            .ToList();
        return new DestinationOptions(Catalog.GeneratedAt, technologies, projects);
    }

    private static string Limit(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
