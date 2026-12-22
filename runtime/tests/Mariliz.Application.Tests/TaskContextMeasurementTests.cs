using System.Diagnostics;
using System.Text;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// O tempo e o tamanho do context.taskContext com o motor e o Python de verdade, sobre uma pasta (o repositório, ou MARILIZ_MEASURE_PROJECT): a chamada inteira,
// só o impacto de agora (dois saltos e testes) contra o de antes (um salto, uma pergunta por arquivo) e o JSON que sai. Só roda quando pedido
// (MARILIZ_MEASURE_TASKCONTEXT=1); MARILIZ_MEASURE_OUT guarda o relatório num arquivo.
public sealed class TaskContextMeasurementTests(ITestOutputHelper output)
{
    public const string Variable = "MARILIZ_MEASURE_TASKCONTEXT";
    private const int Runs = 15;
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly string[] Goals =
    [
        "Mostrar o impacto do motor no painel do mapa do projeto",
        "Calcular o impacto de uma tarefa com testes a rodar e pontos cegos",
        "Ajustar a leitura do contexto da tarefa no pedido ao agente"
    ];

    private readonly StringBuilder _report = new();

    private void Say(string line)
    {
        output.WriteLine(line);
        _report.AppendLine(line);
    }

    private static double Percentile(List<double> sorted, double p) => sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(p * sorted.Count) - 1)];

    private static async Task<double> Once(Func<Task> action)
    {
        var watch = Stopwatch.StartNew();
        await action();
        return watch.Elapsed.TotalMilliseconds;
    }

    private static async Task<(double Cold, double P50, double P95, double Max)> Time(Func<Task> action)
    {
        var cold = await Once(action);
        var times = new List<double>();
        for (var i = 0; i < Runs; i++) times.Add(await Once(action));
        times.Sort();
        return (cold, Percentile(times, 0.5), Percentile(times, 0.95), times[^1]);
    }

    [Fact]
    public async Task O_tempo_e_o_tamanho_do_recorte_da_tarefa_no_motor_de_verdade()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(Variable) == "1", $"Medição longa: defina {Variable}=1 para rodar.");

        var root = Environment.GetEnvironmentVariable("MARILIZ_MEASURE_PROJECT") is { Length: > 0 } given ? given : ContractFiles.Root;
        var data = Directory.CreateTempSubdirectory("mariliz-data-").FullName;
        var engine = LocalEngine.Create(data, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        var projectId = engine.Workspace.Authorize(root).Project!.ProjectId;
        var runtime = new LoopbackAiRuntime();
        var store = new FileKnowledgeRefreshStore(data);
        var clock = new FakeClock { UtcNow = Now };
        try
        {
            var indexing = Stopwatch.StartNew();
            var refresh = await new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), runtime, runtime, store, data, clock, store)
                .RefreshAsync(projectId, CancellationToken.None, KnowledgeRefreshMode.Reconcile);
            Say($"[recorte] indexação: {indexing.Elapsed.TotalSeconds:N1} s, {refresh.Sources} fontes");
            Assert.True(refresh.Valid);

            var search = new ProjectIndexSearch(engine.Files, new FileDecisionStore(data), runtime, data);
            var context = new ContextEngine(engine.Workspace, new HarnessStatusService(engine.Workspace, engine.Files, clock), new FileTechnologyProfileStore(data),
                new TiktokenTokenizers(), clock, sources: new ContextSources(Search: search, Files: engine.Files), index: store);
            var impact = new ProjectImpact(engine.Files, runtime, data, search);
            var service = new TaskContextService(engine.Workspace, context, impact);
            var reader = new TaskImpactReader(engine.Workspace, impact);

            Say("");
            Say($"[recorte] tempo em ms (primeira chamada / p50 / p95 / máximo de {Runs} execuções)");
            foreach (var goal in Goals)
            {
                var composed = await service.ComposeAsync(projectId, null, "SPK-1", goal, ContextRole.Implementer, CancellationToken.None);
                var json = TaskContextService.ToJson(composed).ToJsonString();
                var evidence = composed.Evidence.Select(item => new TaskEvidence(item.Path, item.Line, null, "", false)).ToList();

                var whole = await Time(async () => await service.ComposeAsync(projectId, null, "SPK-1", goal, ContextRole.Implementer, CancellationToken.None));
                var now = await Time(async () => await reader.ReadAsync(projectId, evidence, [], CancellationToken.None));
                var before = await Time(async () =>
                {
                    foreach (var path in evidence.Select(item => item.Path).Distinct(StringComparer.Ordinal).Take(TaskImpactReader.MaxFiles))
                        await impact.AnalyzeAsync(engine.Workspace, projectId, path, 8, CancellationToken.None);
                });

                Say($"[recorte] \"{goal}\"");
                Say($"[recorte]   evidências {composed.Evidence.Count}, dependentes {composed.Dependents.Count}, testes {composed.Tests.Count}, pontos cegos {composed.BlindSpots.Count}, corte {composed.Cut}");
                Say($"[recorte]   chamada inteira  : {whole.Cold:N0} / {whole.P50:N0} / {whole.P95:N0} / {whole.Max:N0}");
                Say($"[recorte]   impacto de agora : {now.Cold:N0} / {now.P50:N0} / {now.P95:N0} / {now.Max:N0}  (2 saltos, testes, até {TaskImpactReader.MaxFiles} arquivos)");
                Say($"[recorte]   impacto de antes : {before.Cold:N0} / {before.P50:N0} / {before.P95:N0} / {before.Max:N0}  (1 salto, até {TaskImpactReader.MaxFiles} arquivos)");
                Say($"[recorte]   payload JSON     : {Encoding.UTF8.GetByteCount(json):N0} bytes");
            }
        }
        finally
        {
            await runtime.ShutdownAsync();
            Directory.Delete(data, true);
            if (Environment.GetEnvironmentVariable("MARILIZ_MEASURE_OUT") is { Length: > 0 } outFile) File.WriteAllText(outFile, _report.ToString());
        }
    }
}
