using Mariliz.Application.Context;

namespace Mariliz.Application.Analysis;

/// <summary>O resultado de consultar o índice: o mapa, ou o motivo pelo qual a análise vai pelo caminho de manifestos e leitura textual.</summary>
internal sealed record ArchitectureMapRead(ArchitectureMapView? View, string? FallbackReason);

// O único passo da análise que fala com o motor. Em duas perguntas para que o relatório já gravado seja achado só com a primeira: os módulos dão a revisão do grafo,
// e só depois, se for preciso recalcular, vem uma pergunta por pacote de frontend com features.
internal sealed class ArchitectureMapReader(ProjectStructureMap map)
{
    // Mais arestas de exemplo que o padrão: o achado de import pelo interior conta as que o mapa trouxe e diz "ao menos" quando o par passou disto.
    private const int FolderSamples = 50;

    internal async Task<(BoundaryMap? Modules, string? FallbackReason)> ReadModulesAsync(string projectId, CancellationToken ct)
    {
        BoundaryMap? modules;
        try
        {
            modules = await map.BoundariesAsync(projectId, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return (null, $"{ArchitectureFallbackReasons.NoMap} ({exception.GetType().Name})");
        }
        if (modules is null) return (null, ArchitectureFallbackReasons.NoMap);
        return modules.GraphRevision is null ? (null, ArchitectureFallbackReasons.NotIndexed) : (modules, null);
    }

    internal async Task<ArchitectureMapView> ReadFoldersAsync(string projectId, BoundaryMap modules, IReadOnlyList<FrontendLayout> layouts, CancellationToken ct)
    {
        var folders = new Dictionary<string, BoundaryMap>(StringComparer.Ordinal);
        foreach (var layout in layouts.Where(layout => layout.Features.Count > 0))
        {
            var answer = await Safe(() => map.BoundariesAsync(projectId, ct, new BoundaryQuery(layout.FeaturesFolder, [layout.SharedFolder], FolderSamples)));
            // Um índice que mudou entre as duas perguntas não mistura revisões: o pacote cai na leitura textual.
            if (answer is { GraphRevision: { } revision } && revision == modules.GraphRevision) folders[layout.Root] = answer;
        }
        return new ArchitectureMapView(modules, folders);
    }

    private static async Task<BoundaryMap?> Safe(Func<Task<BoundaryMap?>> ask)
    {
        try
        {
            return await ask();
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not ArgumentException)
        {
            return null;
        }
    }
}
