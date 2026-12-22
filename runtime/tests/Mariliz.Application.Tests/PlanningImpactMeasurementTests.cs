using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Integrations;
using Mariliz.Application.Planning;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Planning;

namespace Mariliz.Application.Tests;

/// <summary>
/// O que o impacto de dois saltos acrescenta ao planejamento: o tempo de ler os sinais de código de um plano e o tamanho do plano, com o Python de verdade sobre o
/// índice deste repositório, contra a leitura de um salto que o plano fazia antes (a mesma pergunta por arquivo citado, sem testes à parte nem pontos cegos). Só
/// roda com <c>MARILIZ_MEASURE=1</c>, porque indexa o repositório inteiro. Variáveis: <c>MARILIZ_EVAL_REPO</c> e <c>MARILIZ_EVAL_OUT</c>.
/// </summary>
public sealed class PlanningImpactMeasurementTests(ITestOutputHelper output)
{
    private const int Runs = 7;
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private static readonly string[] Cited =
    [
        "runtime/Mariliz.Application/Context/ProjectStructureMap.cs",
        "runtime/Mariliz.Application/Quality/DependencyImpact.cs",
        "intelligence/workflows/engineering/dependencies.py",
        "runtime/Mariliz.Application/Planning/PlanAnalyzer.cs",
        "desktop/ui/src/shared/schema/planning.ts",
        "runtime/Mariliz.Application/Pipeline/PipelineEvidenceReader.cs"
    ];

    [MeasureFact]
    public async Task Planejamento_com_impacto_com_o_motor_real_tempo_e_tamanho()
    {
        var root = Environment.GetEnvironmentVariable("MARILIZ_EVAL_REPO") is { Length: > 0 } chosen ? chosen : ContractFiles.Root;
        using var project = new TempProject();
        var runtime = new LoopbackAiRuntime();
        try
        {
            var engine = LocalEngine.Create(project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            var projectId = engine.Workspace.Authorize(root).Project!.ProjectId;
            var indexing = Stopwatch.StartNew();
            var refresh = await new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), runtime, runtime, new FileKnowledgeRefreshStore(project.DataDir), project.DataDir, new FakeClock { UtcNow = Now })
                .RefreshAsync(projectId, CancellationToken.None);
            indexing.Stop();

            var files = new TestFilesFactory();
            var search = new ProjectIndexSearch(files, new FileDecisionStore(project.DataDir), runtime, project.DataDir);
            var impact = new ProjectImpact(files, runtime, project.DataDir, search);
            var signals = new ProjectPlanningSignals(engine.Workspace, files, new SystemProcessRunner(), search, impact);
            var service = new PlanningService(engine.Workspace, signals, new FilePlanStore(project.DataDir), new FakeClock { UtcNow = Now });
            var report = new StringBuilder($"Índice de {root}: {indexing.ElapsedMilliseconds} ms ({refresh.Outcome}).\n\n| Cenário | Antes, 1 salto, frio / mediana (ms) | Agora, 2 saltos, frio / mediana (ms) | Plano antes (bytes) | Plano agora (bytes) |\n|---|---|---|---|---|\n");

            foreach (var (name, items) in new[]
            {
                ("1 tarefa, 1 arquivo citado", Items(1, 1)),
                ("3 tarefas, 1 arquivo cada", Items(3, 1)),
                ("3 tarefas, 2 arquivos cada", Items(3, 2))
            })
            {
                var cited = items.SelectMany(item => PlanningText.CitedPaths(PlanningText.Combined(item))).Distinct(StringComparer.Ordinal).ToList();
                var before = await TimeAsync(async () =>
                {
                    foreach (var path in cited) await impact.AnalyzeAsync(engine.Workspace, projectId, path, 8, CancellationToken.None);
                });
                var after = await TimeAsync(() => signals.ReadAsync(projectId, items, CancellationToken.None));
                var plan = (await service.AnalyzeAsync(projectId, new PlanInput(items, new PlanOptions(2, [])), null, null, CancellationToken.None)).Plan.Content;
                var now = JsonSerializer.Serialize(plan, IntegrationJson.Options);
                var old = JsonSerializer.Serialize(plan with
                {
                    Items = [.. plan.Items.Select(item => item with { Files = item.Files with { Tests = null, BlindSpots = null, Reach = null } })]
                }, IntegrationJson.Options);
                report.Append($"| {name} | {before.First} / {before.Median} | {after.First} / {after.Median} | {Encoding.UTF8.GetByteCount(old)} | {Encoding.UTF8.GetByteCount(now)} |\n");
                Assert.All(plan.Items, item => Assert.NotEmpty(item.Files.BlindSpots ?? []));
            }

            output.WriteLine(report.ToString());
            if (Environment.GetEnvironmentVariable("MARILIZ_EVAL_OUT") is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "planning-impact-measurement.md"), report.ToString());
            }
        }
        finally
        {
            await runtime.ShutdownAsync();
        }
    }

    private static IReadOnlyList<PlanItemInput> Items(int count, int filesEach) =>
    [
        .. Enumerable.Range(0, count).Select(index => PlanningAnalyzerTests.Item($"ABC-{index + 1}",
            PlanningAnalyzerTests.Criteria + "\nMexe em " + string.Join(" e ", Enumerable.Range(0, filesEach).Select(offset => Cited[(index * filesEach + offset) % Cited.Length])) + "."))
    ];

    // A primeira pergunta e a mediana das seguintes (o motor guarda o `reach` por revisão do grafo, então as repetidas só custam o lado C#).
    private static async Task<(long First, long Median)> TimeAsync(Func<Task> call)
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
        return (first, times[Runs / 2]);
    }
}
