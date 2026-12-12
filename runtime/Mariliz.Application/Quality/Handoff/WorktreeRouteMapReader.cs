using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Quality.Handoff;

/// <param name="Items">As rotas, telas e endpoints que o código da worktree declara.</param>
/// <param name="Reason">Por que não há mapa, quando não há.</param>
public sealed record WorktreeRouteMap(IReadOnlyList<SurfaceItem> Items, bool Available, string? Reason);

/// <summary>
/// Lê o mapa de rotas e telas do código de uma worktree, pelo mesmo leitor da avaliação (<see cref="ISurfaceRuntime"/>) e com as mesmas regras de
/// arquivo do índice de conhecimento: ignorados, binários e possíveis segredos ficam de fora. É a leitura de <see cref="AssessmentSurfaceService"/>
/// sem a avaliação: aquele serviço lê a pasta do projeto e grava o mapa na avaliação; aqui a raiz é a da tarefa e nada é gravado. Sem leitor ou com o
/// leitor fora do ar o resultado é "sem mapa" com o motivo: o motor não chuta telas.
/// </summary>
public sealed class WorktreeRouteMapReader(IProjectFilesFactory files, ISurfaceRuntime? runtime)
{
    private const string Schema = "ai.surface.scan.v1";
    private const string Ack = "ai.surface.scan.ack.v1";
    private const int Batch = 200;
    private const int MaxTextLength = 200;

    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase) { ".ts", ".tsx", ".js", ".jsx", ".mjs", ".cjs", ".cs" };

    public async Task<WorktreeRouteMap> ReadAsync(string root, string projectId, CancellationToken ct)
    {
        if (runtime is null) return Unavailable("O leitor de rotas não está ligado a este motor.");

        var project = files.Open(root);
        var candidates = project.EnumerateFiles("")
            .Where(path => Extensions.Contains(System.IO.Path.GetExtension(path)) && !path.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase) && !KnowledgeSources.IsTest(path))
            .Order(StringComparer.Ordinal)
            .ToList();

        var sources = new JsonArray();
        var sent = new HashSet<string>(StringComparer.Ordinal);
        var chars = 0;
        foreach (var chunk in candidates.Chunk(Batch))
        {
            ct.ThrowIfCancellationRequested();
            foreach (var file in KnowledgeSources.EvaluatePaths(project, chunk))
            {
                if (file.Reason != KnowledgeSources.Exclusion.None || file.Text is null) continue;
                if (chars + file.Text.Length > KnowledgeSources.MaxTextChars) continue;
                chars += file.Text.Length;
                sent.Add(file.Path);
                sources.Add(new JsonObject { ["path"] = file.Path, ["text"] = file.Text });
            }
        }
        if (sent.Count == 0) return Unavailable("A worktree não tem arquivo de código que o leitor de rotas aceite.");

        JsonObject response;
        try
        {
            response = await runtime.ScanSurfaceAsync(new JsonObject { ["schema"] = Schema, ["projectId"] = projectId, ["sources"] = sources }, ct);
        }
        catch (Exception ex) when (ex is EngineException or IOException or InvalidOperationException or HttpRequestException or TimeoutException or JsonException)
        {
            return Unavailable("O leitor de rotas não respondeu.");
        }
        if (response["schema"]?.GetValue<string>() != Ack) return Unavailable("O leitor de rotas respondeu fora do contrato.");

        var items = (response["items"]?.Deserialize<List<SurfaceItem>>(IntegrationJson.Options) ?? [])
            // Só vale o que aponta para um arquivo que o motor mandou: o mapa não cita arquivo que ninguém leu.
            .Where(item => item.File is not null && sent.Contains(item.File) && item.Line > 0)
            .Take(AssessmentSurfaceService.MaxItems)
            .Select(item => item with
            {
                Origin = SurfaceOrigins.Code,
                Evidence = Clip(item.Evidence) ?? "",
                Expression = Clip(item.Expression),
                Path = item.Resolved ? item.Path : null
            })
            .ToList();
        return new WorktreeRouteMap(items, true, null);
    }

    private static WorktreeRouteMap Unavailable(string reason) => new([], false, reason);

    private static string? Clip(string? text) => text is { Length: > MaxTextLength } ? text[..MaxTextLength] : text;
}
