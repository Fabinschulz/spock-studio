using Mariliz.Application.Ports;

namespace Mariliz.Application.Analysis;

// Somente leitura e sem modelo: o mesmo código dá o mesmo relatório. Esta entrada é o caminho sem mapa (manifestos e leitura textual dos imports), que o relatório declara
// em Provenance; o caminho com o índice passa por ArchitectureReportService, que consulta o mapa antes e chama o compositor.
public static class ArchitectureAnalyzer
{
    public static ArchitectureReport Analyze(string projectId, IProjectFiles files, DateTimeOffset analyzedAt) =>
        ArchitectureReportComposer.Compose(projectId, files, ArchitectureInputs.Collect(files), analyzedAt, new ArchitectureMapRead(null, ArchitectureFallbackReasons.NotConsulted));
}
