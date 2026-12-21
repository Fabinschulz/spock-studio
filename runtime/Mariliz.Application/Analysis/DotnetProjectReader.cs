using Mariliz.Application.Discovery;
using Mariliz.Application.Ports;
using Mariliz.Core.Discovery;

namespace Mariliz.Application.Analysis;

/// <summary>Um projeto .NET como o manifesto o declara: <paramref name="References"/> são todas as <c>ProjectReference</c>, mesmo as de fora do repositório.</summary>
internal sealed record DotnetProjectInfo(string Path, string Name, string Layer, IReadOnlyList<string> References, IReadOnlyList<FrameworkFinding> Frameworks);

// O único passo que lê os .csproj: o grafo declarado e os pacotes. As relações que o código tem de verdade vêm do mapa do índice, não daqui.
internal static class DotnetProjectReader
{
    internal static List<DotnetProjectInfo> Read(IProjectFiles files, IReadOnlyList<string> all)
    {
        var central = new DotnetDetector.CentralVersions(files, all);
        return all.Where(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .Select(path => DotnetDetector.Read(files, path, central, []))
            .OfType<DotnetDetector.DotnetProject>()
            .Select(project => new DotnetProjectInfo(project.Path, DotnetLayers.NameOf(project.Path), DotnetLayers.LayerOf(project.Path, project.IsTest), project.ProjectReferences, FrameworksOf(all, project)))
            .ToList();
    }

    private static List<FrameworkFinding> FrameworksOf(IReadOnlyList<string> all, DotnetDetector.DotnetProject project)
    {
        var found = new List<FrameworkFinding>();
        DotnetDetector.Collect(found, all, "", project);
        return found;
    }
}
