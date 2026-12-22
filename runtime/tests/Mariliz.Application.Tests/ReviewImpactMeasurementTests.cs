using System.Diagnostics;
using System.Text;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Quality;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

/// <summary>
/// O que o impacto do motor acrescenta à revisão: a pergunta do juiz (até 100 arquivos do diff) e a da seção do prompt (até 8), com o Python de
/// verdade sobre o índice deste repositório, contra a pergunta de um salto que as duas faziam antes. Só roda com <c>MARILIZ_MEASURE=1</c>, porque
/// indexa o repositório inteiro. Variáveis: <c>MARILIZ_EVAL_REPO</c> (padrão: este repositório) e <c>MARILIZ_EVAL_OUT</c> (pasta do relatório).
/// </summary>
public sealed class ReviewImpactMeasurementTests(ITestOutputHelper output)
{
    private const int Runs = 7;
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private static readonly string[] Typical =
    [
        "runtime/Mariliz.Application/Context/ProjectStructureMap.cs",
        "runtime/Mariliz.Application/Quality/DependencyImpact.cs",
        "intelligence/workflows/engineering/dependencies.py"
    ];

    [MeasureFact]
    public async Task Impacto_na_revisao_com_o_motor_real_em_diff_tipico_e_diff_grande()
    {
        var root = Environment.GetEnvironmentVariable("MARILIZ_EVAL_REPO") is { Length: > 0 } chosen ? chosen : ContractFiles.Root;
        using var project = new TempProject();
        var runtime = new LoopbackAiRuntime();
        try
        {
            var engine = LocalEngine.Create(project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            var projectId = engine.Workspace.Authorize(root).Project!.ProjectId;
            var indexing = Stopwatch.StartNew();
            var refresher = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), runtime, runtime, new FileKnowledgeRefreshStore(project.DataDir), project.DataDir, new FakeClock { UtcNow = Now });
            // Cada rodada do índice tem prazo curto; com a máquina cheia uma rodada pode estourar, e a atualização seguinte retoma de onde o índice parou.
            KnowledgeRefresh? refresh = null;
            for (var attempt = 1; refresh is null; attempt++)
            {
                try { refresh = await refresher.RefreshAsync(projectId, CancellationToken.None); }
                catch (EngineException) when (attempt < 12) { }
            }
            indexing.Stop();

            var map = new ProjectStructureMap(runtime, project.DataDir);
            var reader = new ReviewImpactReader(map, new TestFilesFactory());
            var large = Directory.EnumerateFiles(Path.Combine(root, "runtime", "Mariliz.Application"), "*.cs", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).Where(path => !path.Contains("/obj/") && !path.Contains("/bin/")).Order(StringComparer.Ordinal).Take(100).ToList();
            var report = new StringBuilder($"Índice de {root}: {indexing.ElapsedMilliseconds} ms ({refresh.Outcome}).\n\n| Cenário | Arquivos | Antes, 1 salto (ms) | Seção do prompt, frio / quente (ms) | Juiz, frio / quente (ms) | Impacto da revisão, frio / quente (ms) |\n|---|---|---|---|---|---|\n");

            foreach (var (name, seeds) in new[] { ("Diff típico (3 arquivos)", Typical.ToList()), ("Um arquivo muito usado", [Typical[0]]), ("Diff grande (100 arquivos)", large) })
            {
                var before = await TimeAsync(() => map.DependentsAsync(projectId, seeds, CancellationToken.None));
                // Na ordem da revisão: a seção do prompt pergunta primeiro, o juiz depois.
                var section = await TimeAsync(async () =>
                {
                    var impact = await reader.ReadAsync(projectId, root, ReviewImpactReader.Seeds(seeds.Take(CodeReviewService.MaxImpactFiles)), CancellationToken.None);
                    return ReviewImpactSection.Render(impact, new HashSet<string>(seeds));
                });
                var judge = await TimeAsync(async () =>
                {
                    var impact = await reader.ReadAsync(projectId, root, ReviewImpactReader.Seeds(seeds), CancellationToken.None);
                    if (impact is not null)
                    {
                        DependencyImpact.Judge(impact, seeds, new HashSet<string>(seeds));
                        ReviewImpactSummary.Of(impact, new HashSet<string>(seeds));
                    }
                    return impact;
                });
                report.Append($"| {name} | {seeds.Count} | {Show(before)} | {Show(section)} | {Show(judge)} | {section.First + judge.First} / {section.Median + judge.Median} |\n");
            }

            var sample = ReviewImpactSection.Render(
                await reader.ReadAsync(projectId, root, ReviewImpactReader.Seeds(Typical), CancellationToken.None), new HashSet<string>(Typical));
            report.Append("\n### Amostra da seção <callers> (diff típico)\n\n```\n").Append(sample).Append("```\n");

            output.WriteLine(report.ToString());
            if (Environment.GetEnvironmentVariable("MARILIZ_EVAL_OUT") is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "review-impact-measurement.md"), report.ToString());
            }
            Assert.NotEmpty(sample);
        }
        finally
        {
            await runtime.ShutdownAsync();
        }
    }

    // A primeira pergunta e a mediana das sete seguintes (o motor guarda o `reach` por revisão do grafo, então as repetidas só custam o lado C#).
    private static async Task<(long First, long Median, long Max)> TimeAsync<T>(Func<Task<T>> call)
    {
        var watch = Stopwatch.StartNew();
        await call();
        var first = watch.ElapsedMilliseconds;
        var times = new List<long>();
        for (var run = 0; run < Runs; run++)
        {
            watch.Restart();
            await call();
            times.Add(watch.ElapsedMilliseconds);
        }
        times.Sort();
        return (first, times[Runs / 2], times[^1]);
    }

    private static string Show((long First, long Median, long Max) time) => $"{time.First} / {time.Median} (máx {time.Max})";
}
