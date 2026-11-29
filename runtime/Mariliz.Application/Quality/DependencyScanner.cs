using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality;

/// <summary>Uma dependência do diff com as vulnerabilidades que a base conhece para a versão declarada.</summary>
public sealed record DependencyFinding(DeclaredDependency Dependency, IReadOnlyList<Advisory> Advisories);

public sealed record DependencyScanResult(DependencyScan Run, IReadOnlyList<DependencyFinding> Findings);

/// <summary>
/// A análise de composição das dependências que a alteração acrescentou ou mudou. Só roda quando a pessoa pede, porque envia a
/// lista de pacotes e versões a um serviço público. Falha de rede, de contrato ou ausência da fonte viram "não rodou" no relatório,
/// nunca aprovação, e nada do que a fonte devolve altera política ou permissão: o texto dela é dado.
/// </summary>
public sealed class DependencyScanner(IVulnerabilitySource? source)
{
    public const int MaxPackages = 100;

    public bool Available => source is not null;

    public async Task<DependencyScanResult> ScanAsync(ChangeSet changes, CancellationToken ct)
    {
        var name = source?.Name ?? "osv.dev";
        if (source is null) return Result(DependencyScanStates.Unavailable, name, 0, 0, 0, [], false, "SOURCE_NOT_CONFIGURED", []);

        var declared = DependencyChanges.Extract(changes);
        var packages = declared.Select(item => item.Package).Distinct().ToList();
        if (packages.Count == 0) return Result(DependencyScanStates.Nothing, name, 0, 0, 0, [], false, null, []);

        var truncated = packages.Count > MaxPackages;
        if (truncated) packages = packages.Take(MaxPackages).ToList();
        var ecosystems = packages.Select(package => package.Ecosystem).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        IReadOnlyDictionary<PackageVersion, IReadOnlyList<Advisory>> answers;
        try
        {
            answers = await source.LookupAsync(packages, ct);
        }
        catch (VulnerabilitySourceException ex)
        {
            return Result(DependencyScanStates.Failed, name, packages.Count, 0, 0, ecosystems, truncated, ex.Code, []);
        }

        var allowed = packages.ToHashSet();
        var findings = declared.Where(item => allowed.Contains(item.Package) && answers.TryGetValue(item.Package, out var advisories) && advisories.Count > 0)
            .Select(item => new DependencyFinding(item, answers[item.Package])).ToList();
        var affected = findings.Select(item => item.Dependency.Package).Distinct().Count();
        var advisoryCount = findings.Select(item => item.Dependency.Package).Distinct().Sum(package => answers[package].Count);
        return Result(DependencyScanStates.Used, name, packages.Count, affected, advisoryCount, ecosystems, truncated, null, findings);
    }

    private static DependencyScanResult Result(string state, string source, int packages, int affected, int advisories, IReadOnlyList<string> ecosystems, bool truncated, string? failure,
        IReadOnlyList<DependencyFinding> findings) =>
        new(new DependencyScan(state, source, packages, affected, advisories, ecosystems, truncated, failure), findings);
}
