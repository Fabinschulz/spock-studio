using Mariliz.Application.Context;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Analysis;

/// <param name="Origin">De onde o relatório saiu (<see cref="ArchitectureReportOrigins"/>).</param>
/// <param name="StoreProblem">Por que o relatório não foi lido ou gravado no disco; nulo quando o disco não atrapalhou. A consulta nunca falha por isso.</param>
public sealed record ArchitectureReportResult(ArchitectureReport Report, string Origin, string? StoreProblem)
{
    // O que a consulta já leu para montar o relatório: quem resume o projeto a partir dele não lista o disco nem pergunta os módulos outra vez.
    internal BoundaryMap? Modules { get; init; }

    internal ArchitectureInputs? Inputs { get; init; }
}

public static class ArchitectureReportOrigins
{
    /// <summary>Lido do disco: a revisão do grafo e o fingerprint são os de agora.</summary>
    public const string Persisted = "persisted";
    /// <summary>Calculado agora sobre o mapa do índice e gravado.</summary>
    public const string Computed = "computed";
    /// <summary>Sem mapa: calculado pelos manifestos e não gravado, porque não há revisão que o chaveie.</summary>
    public const string Fallback = "fallback";
}

/// <summary>
/// O relatório de arquitetura de um projeto: o gravado quando ainda vale, senão o recalculado sobre o mapa do índice. A chave é a revisão do grafo mais o fingerprint do que
/// mais entra na análise; revisão nova invalida. Sem mapa (projeto sem índice, motor fora do ar) o relatório sai pelo caminho de manifestos, declara isso em
/// <see cref="ArchitectureProvenance"/> e não é gravado.
/// </summary>
public sealed class ArchitectureReportService(ProjectStructureMap map, IArchitectureReportStore store, IClock clock)
{
    private readonly ArchitectureMapReader _reader = new(map);

    public async Task<ArchitectureReportResult> GetAsync(string projectId, IProjectFiles files, CancellationToken ct)
    {
        var inputs = ArchitectureInputs.Collect(files);
        var (modules, reason) = await _reader.ReadModulesAsync(projectId, ct);
        if (modules is not { GraphRevision: { } revision })
            return new ArchitectureReportResult(
                ArchitectureReportComposer.Compose(projectId, files, inputs, clock.UtcNow, new ArchitectureMapRead(null, reason ?? ArchitectureFallbackReasons.NoMap)),
                ArchitectureReportOrigins.Fallback, null) { Inputs = inputs };

        var fingerprint = ArchitectureFingerprint.Of(inputs);
        var problems = new List<string>();
        if (Stored(projectId, revision, fingerprint, problems) is { } stored)
            return new ArchitectureReportResult(stored.Report, ArchitectureReportOrigins.Persisted, null) { Modules = modules, Inputs = inputs };

        var view = await _reader.ReadFoldersAsync(projectId, modules, FrontendLayouts.Find(inputs.All, inputs.Read), ct);
        var report = ArchitectureReportComposer.Compose(projectId, files, inputs, clock.UtcNow, new ArchitectureMapRead(view, null));
        try
        {
            store.Write(projectId, new StoredArchitectureReport(ArchitectureReportFormat.Version, revision, fingerprint, report));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            problems.Add($"Não foi possível gravar o relatório ({exception.GetType().Name}: {exception.Message})");
        }
        return new ArchitectureReportResult(report, ArchitectureReportOrigins.Computed, problems.Count == 0 ? null : string.Join("; ", problems))
        {
            Modules = modules, Inputs = inputs
        };
    }

    private StoredArchitectureReport? Stored(string projectId, int revision, string fingerprint, List<string> problems)
    {
        try
        {
            var stored = store.Read(projectId, revision);
            return stored is not null && stored.Version == ArchitectureReportFormat.Version && stored.GraphRevision == revision && stored.Fingerprint == fingerprint ? stored : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            problems.Add($"Não foi possível ler o relatório gravado ({exception.GetType().Name}: {exception.Message})");
            return null;
        }
    }
}
