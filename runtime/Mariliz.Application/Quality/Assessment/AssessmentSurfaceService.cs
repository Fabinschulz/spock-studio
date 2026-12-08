using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Network;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality.Assessment;

/// <summary>
/// O mapa de rotas, telas e endpoints de uma avaliação, de duas fontes que não se misturam: o código do projeto e a aplicação aberta.
/// O código passa pelas mesmas regras do índice de conhecimento (ignorados, binários e possíveis segredos ficam de fora) e o texto vai ao
/// runtime de IA só para ser lido. A aplicação aberta é lida no navegador, só por leitura: abre páginas e segue links, sem clicar em
/// botão, sem digitar e sem declarar escrita. Nenhum modelo é chamado e nada é gravado no projeto.
/// </summary>
public sealed class AssessmentSurfaceService(
    QualityAssessmentService assessments,
    WorkspaceAuthorizer workspace,
    IProjectFilesFactory files,
    ISurfaceRuntime runtime,
    IAssessmentArtifacts artifacts,
    IClock clock,
    IAuditLog audit,
    ScenarioExecutor? browser = null)
{
    private const string Schema = "ai.surface.scan.v1";
    private const string Ack = "ai.surface.scan.ack.v1";
    private const int Batch = 200;
    // O teto do que o runtime devolve: o mapa de um projeto enorme não pode encher a pasta da avaliação.
    public const int MaxItems = 20_000;
    private const int MaxTextLength = 200;
    public const int MaxPages = 25;
    public const int MaxDepth = 3;
    private const int MaxLinksPerPage = 100;
    private const int MaxPathLength = 200;
    private static readonly TimeSpan MaxObservation = TimeSpan.FromMinutes(3);

    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase) { ".ts", ".tsx", ".js", ".jsx", ".mjs", ".cjs", ".cs" };
    // Um link para arquivo é download, não tela.
    private static readonly HashSet<string> Downloads = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".zip", ".gz", ".tar", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".svg", ".ico", ".mp4", ".mp3", ".csv", ".xlsx", ".docx", ".exe", ".dmg"
    };

    private readonly ConcurrentDictionary<string, byte> _observing = new(StringComparer.Ordinal);

    private sealed record CodeStats(int Offered, int Read, int OverBudget);

    public async Task<StoredSurface> ScanAsync(string projectId, string assessmentId, CancellationToken ct)
    {
        var record = assessments.RequireOpen(projectId, assessmentId);
        var project = files.Open(workspace.RequireRoot(projectId));

        var candidates = project.EnumerateFiles("")
            .Where(path => Extensions.Contains(System.IO.Path.GetExtension(path)) && !path.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase)
                && !KnowledgeSources.IsTest(path))
            .Order(StringComparer.Ordinal)
            .ToList();

        var sources = new JsonArray();
        var sent = new HashSet<string>(StringComparer.Ordinal);
        var offered = 0;
        var overBudget = 0;
        var chars = 0;
        foreach (var chunk in candidates.Chunk(Batch))
        {
            ct.ThrowIfCancellationRequested();
            foreach (var file in KnowledgeSources.EvaluatePaths(project, chunk))
            {
                if (file.Reason != KnowledgeSources.Exclusion.None || file.Text is null) continue;
                offered++;
                if (chars + file.Text.Length > KnowledgeSources.MaxTextChars)
                {
                    overBudget++;
                    continue;
                }
                chars += file.Text.Length;
                sent.Add(file.Path);
                sources.Add(new JsonObject { ["path"] = file.Path, ["text"] = file.Text });
            }
        }

        var response = await runtime.ScanSurfaceAsync(new JsonObject { ["schema"] = Schema, ["projectId"] = projectId, ["sources"] = sources }, ct);
        if (response["schema"]?.GetValue<string>() != Ack)
            throw new EngineException("SURFACE_SCAN_FAILED", "O leitor de rotas respondeu fora do contrato.");

        var code = (response["items"]?.Deserialize<List<SurfaceItem>>(IntegrationJson.Options) ?? [])
            // Só vale o que aponta para um arquivo que o motor mandou: o mapa não cita arquivo que ninguém leu.
            .Where(item => item.File is not null && sent.Contains(item.File) && item.Line > 0)
            .Take(MaxItems)
            .Select(item => item with
            {
                Origin = SurfaceOrigins.Code,
                Evidence = Clip(item.Evidence) ?? "",
                Expression = Clip(item.Expression),
                Path = item.Resolved ? item.Path : null
            })
            .ToList();

        var existing = artifacts.FindSurface(projectId, record.Id);
        var observed = existing?.Items.Where(item => item.Origin == SurfaceOrigins.Observed).ToList() ?? [];
        var stored = Compose(record.Id, clock.UtcNow, new CodeStats(offered, sent.Count, overBudget), code, observed, existing?.Observation);
        artifacts.SaveSurface(projectId, record.Id, stored);
        audit.Record(AuditActions.QualityAssessmentSurfaceScanned, new JsonObject
        {
            ["projectId"] = projectId, ["assessmentId"] = record.Id, ["pages"] = stored.Counts.Pages, ["endpoints"] = stored.Counts.Endpoints,
            ["unresolved"] = stored.Counts.Unresolved, ["filesRead"] = sent.Count
        });
        return stored;
    }

    /// <summary>
    /// Abre a aplicação no navegador e segue os links do mesmo endereço, sem login: a página de entrada de uma área protegida aparece
    /// como ela é. Só leitura: nenhum passo clica ou digita, nenhuma escrita é declarada (o adaptador barra qualquer uma) e as origens
    /// são as da avaliação.
    /// </summary>
    public async Task<StoredSurface> ObserveAsync(string projectId, string assessmentId, CancellationToken ct)
    {
        var record = assessments.RequireOpen(projectId, assessmentId);
        if (browser is null || !browser.BrowserAvailability.Available)
            throw new EngineException(ExecutionCodes.BrowserUnavailable, browser?.BrowserAvailability.Reason ?? "Nenhum navegador está configurado nesta sessão.");
        if (!_observing.TryAdd(record.Id, 0)) throw EngineErrors.RunInProgress();
        try
        {
            var opened = await browser.OpenBrowserAsync(record, ct);
            if (opened.Session is null) throw new EngineException(opened.Code ?? ExecutionCodes.BrowserFailed, "O navegador não pôde ser aberto para ler a aplicação.");
            await using var session = opened.Session;
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(MaxObservation);

            var crawl = await CrawlAsync(record, session, budget.Token, ct);
            var existing = artifacts.FindSurface(projectId, record.Id);
            var code = existing?.Items.Where(item => item.Origin == SurfaceOrigins.Code).ToList() ?? [];
            var stats = existing is null ? new CodeStats(0, 0, 0) : new CodeStats(existing.FilesOffered, existing.FilesRead, existing.FilesOverBudget);
            var stored = Compose(record.Id, existing?.ScannedAt ?? clock.UtcNow, stats, code, crawl.Items, crawl.Observation);
            artifacts.SaveSurface(projectId, record.Id, stored);
            audit.Record(AuditActions.QualityAssessmentSurfaceObserved, new JsonObject
            {
                ["projectId"] = projectId, ["assessmentId"] = record.Id, ["pages"] = crawl.Observation.PagesVisited, ["brokenLinks"] = stored.Counts.BrokenLinks,
                ["truncated"] = crawl.Observation.Truncated
            });
            return stored;
        }
        finally
        {
            _observing.TryRemove(record.Id, out _);
        }
    }

    public StoredSurface? Get(string projectId, string assessmentId)
    {
        assessments.Detail(projectId, assessmentId);
        return artifacts.FindSurface(projectId, assessmentId);
    }

    private sealed record Crawled(List<SurfaceItem> Items, SurfaceObservation Observation);

    // O prazo da leitura corta o rastreio e guarda o que foi visto; o cancelamento de quem pediu interrompe de verdade.
    private async Task<Crawled> CrawlAsync(AssessmentRecord record, IBrowserSession session, CancellationToken ct, CancellationToken caller)
    {
        var baseUri = new Uri(record.Environment.BaseUrl);
        var origin = NetworkOrigins.Of(baseUri);
        var items = new List<SurfaceItem>();
        var queue = new Queue<(string Path, int Depth, string? From)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "/" };
        var landed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        queue.Enqueue(("/", 0, null));
        var visited = 0;
        var unreadable = 0;
        var otherOrigins = 0;
        var timedOut = false;

        // Sem escrita declarada: qualquer requisição que não seja leitura é barrada pelo adaptador.
        await using var scenario = await session.BeginScenarioAsync([], ct);
        try
        {
            while (queue.Count > 0 && visited < MaxPages)
            {
                var (path, depth, from) = queue.Dequeue();
                visited++;
                var result = await scenario.ExecuteAsync(
                    new BrowserStep(StepKinds.Open) { Url = new Uri(baseUri, path).AbsoluteUri, Timeout = browser!.StepTimeout }, ct);
                scenario.TakeViolations();
                if (result.State != StepStates.Done)
                {
                    items.Add(Observed(SurfaceKinds.BrokenLink, path, from, $"A página não abriu ({Closed(result.Code)}).", null));
                    continue;
                }

                PageObservation page;
                try
                {
                    page = await scenario.ObserveAsync(MaxLinksPerPage, ct);
                }
                catch (BrowserDriverException)
                {
                    unreadable++;
                    continue;
                }
                if (!Uri.TryCreate(page.Url, UriKind.Absolute, out var final) || NetworkOrigins.Of(final) != origin)
                {
                    unreadable++;
                    continue;
                }
                var finalPath = NormalizePath(final.AbsolutePath);
                if (!path.Equals(finalPath, StringComparison.OrdinalIgnoreCase))
                {
                    items.Add(Observed(SurfaceKinds.Redirect, path, from, "A aplicação redirecionou esta página.", null, target: finalPath));
                    seen.Add(finalPath);
                }
                if (landed.Add(finalPath)) items.Add(Observed(SurfaceKinds.Page, finalPath, from, "Aberta no navegador.", Redact(page.Title)));

                if (depth >= MaxDepth) continue;
                foreach (var link in page.Links.Take(MaxLinksPerPage))
                {
                    if (!Uri.TryCreate(link, UriKind.Absolute, out var target) || target.Scheme is not ("http" or "https")) continue;
                    if (NetworkOrigins.Of(target) != origin)
                    {
                        otherOrigins++;
                        continue;
                    }
                    var next = NormalizePath(target.AbsolutePath);
                    if (next.Length > MaxPathLength || Downloads.Contains(System.IO.Path.GetExtension(next)) || !seen.Add(next)) continue;
                    queue.Enqueue((next, depth + 1, finalPath));
                }
            }
        }
        catch (OperationCanceledException) when (!caller.IsCancellationRequested)
        {
            timedOut = true;
        }
        catch (BrowserDriverException)
        {
            unreadable++;
        }
        return new Crawled(items, new SurfaceObservation(clock.UtcNow, visited, MaxPages, MaxDepth, queue.Count > 0 || timedOut, unreadable, otherOrigins));
    }

    private SurfaceItem Observed(string kind, string path, string? from, string evidence, string? title, string? target = null) =>
        new(kind, SurfaceFrameworks.Browser, Redact(path), null, 0, SurfaceOrigins.Observed, null, true, null, null, null, target is null ? null : Redact(target),
            false, evidence, title, from is null ? null : Redact(from));

    private static string? Redact(string? text) =>
        text is null ? null : Clip(SecretScanner.Redact(text, ValueRedactor.Marker));

    private static string Closed(string? code) => code is { Length: > 0 and <= 40 } && code.All(c => char.IsUpper(c) || char.IsDigit(c) || c == '_') ? code : ExecutionCodes.StepError;

    // Sem consulta nem âncora (podem trazer token) e sem barra final: duas formas do mesmo endereço são uma tela.
    private static string NormalizePath(string path)
    {
        var cleaned = path.Split('?', '#')[0];
        return cleaned.Length > 1 ? cleaned.TrimEnd('/') is { Length: > 0 } trimmed ? trimmed : "/" : "/";
    }

    private static StoredSurface Compose(
        string assessmentId, DateTimeOffset at, CodeStats stats, IReadOnlyList<SurfaceItem> code, IReadOnlyList<SurfaceItem> observed, SurfaceObservation? observation)
    {
        var items = new List<SurfaceItem>(code.Count + observed.Count);
        items.AddRange(code);
        items.AddRange(observed);
        var counts = new SurfaceCounts(
            code.Count(item => item.Kind == SurfaceKinds.Page), code.Count(item => item.Kind == SurfaceKinds.Redirect),
            code.Count(item => item.Kind == SurfaceKinds.Layout), code.Count(item => item.Kind == SurfaceKinds.Endpoint),
            code.Count(item => !item.Resolved), code.Count(item => item.Partial),
            observed.Count(item => item.Kind is SurfaceKinds.Page or SurfaceKinds.Redirect), observed.Count(item => item.Kind == SurfaceKinds.BrokenLink));
        return new StoredSurface(
            SurfaceContract.Version, assessmentId, at, stats.Offered, stats.Read, stats.OverBudget, counts, items, Limitations(counts, stats, observation),
            observation, SurfaceComparer.Compare(items));
    }

    private static string? Clip(string? text) => text is { Length: > MaxTextLength } ? text[..MaxTextLength] : text;

    private static IReadOnlyList<string> Limitations(SurfaceCounts counts, CodeStats stats, SurfaceObservation? observation)
    {
        var limits = new List<string>
        {
            "Código lido: React Router, ASP.NET Minimal API e controllers; rota por arquivo, por convenção ou por reflexão fica de fora."
        };
        if (counts.Unresolved > 0)
            limits.Add($"{counts.Unresolved} caminho(s) o código monta em tempo de execução: aparecem sem caminho, com a expressão escrita.");
        if (counts.Partial > 0)
            limits.Add($"{counts.Partial} endpoint(s) vêm de um grupo recebido por parâmetro: o prefixo pode estar num arquivo que o mapa não viu.");
        if (stats.OverBudget > 0)
            limits.Add($"{stats.OverBudget} arquivo(s) passaram do teto de texto da leitura e não foram lidos.");
        if (observation is null)
        {
            limits.Add("A aplicação aberta ainda não foi lida: o mapa mostra só o que o código declara.");
            return limits;
        }
        limits.Add($"Aplicação aberta lida sem login e só por links (até {observation.MaxPages} páginas e {observation.MaxDepth} níveis): área que pede entrada aparece como a página de entrada, e tela aberta por botão ou com parâmetro não aparece.");
        if (observation.Truncated) limits.Add("O rastreio parou no teto de páginas ou de tempo.");
        if (observation.Unreadable > 0) limits.Add($"{observation.Unreadable} página(s) abriram e não puderam ser lidas.");
        if (observation.OtherOrigins > 0) limits.Add($"{observation.OtherOrigins} link(s) para outras origens não foram seguidos.");
        limits.Add("Endpoints só vêm do código: a aplicação aberta não registra chamadas de API neste mapa.");
        return limits;
    }
}
