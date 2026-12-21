using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// O tempo de ponta a ponta do spock_impact com o motor e o Python de verdade, sobre uma pasta (o repositório, ou MARILIZ_MEASURE_PROJECT):
// o caminho antigo (a lista de dependentes), o novo com um salto e a travessia de 2 e 3 saltos, num arquivo C# muito usado, num comum e
// numa folha. Confere também, numa amostra de arquivos reais, que o padrão devolve o que a lista de dependentes devolvia. Só roda quando
// pedido (MARILIZ_MEASURE_IMPACT=1); MARILIZ_MEASURE_OUT guarda o relatório num arquivo. O orçamento é o de p95 da medição 4.2.
public sealed class ImpactMeasurementTests(ITestOutputHelper output)
{
    public const string Variable = "MARILIZ_MEASURE_IMPACT";
    private const int Runs = 15;
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private readonly StringBuilder _report = new();

    private void Say(string line)
    {
        output.WriteLine(line);
        _report.AppendLine(line);
    }

    private static double Percentile(List<double> sorted, double p) => sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(p * sorted.Count) - 1)];

    private async Task<(double P50, double P95, double Max)> Time(Func<Task> action)
    {
        await action();
        var times = new List<double>();
        for (var i = 0; i < Runs; i++)
        {
            var watch = Stopwatch.StartNew();
            await action();
            times.Add(watch.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        return (Percentile(times, 0.5), Percentile(times, 0.95), times[^1]);
    }

    private static List<string> Describe(ImpactReport report) =>
        [.. report.Dependents.Select(item => $"{item.Path}|{item.Kind}|{string.Join(";", item.Lines.Select(line => $"{line.Line}={line.Text}"))}"),
           $"total={report.Total}", $"withheld={report.Withheld}", .. report.Limitations];

    [Fact]
    public async Task O_tempo_do_spock_impact_por_profundidade_no_motor_de_verdade_e_a_equivalencia_numa_amostra_real()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(Variable) == "1", $"Medição longa: defina {Variable}=1 para rodar.");

        var root = Environment.GetEnvironmentVariable("MARILIZ_MEASURE_PROJECT") is { Length: > 0 } given ? given : ContractFiles.Root;
        var data = Directory.CreateTempSubdirectory("mariliz-data-").FullName;
        var engine = LocalEngine.Create(data, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        var projectId = engine.Workspace.Authorize(root).Project!.ProjectId;
        var runtime = new LoopbackAiRuntime();
        var store = new FileKnowledgeRefreshStore(data);
        var service = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), runtime, runtime, store, data, new FakeClock { UtcNow = Now }, store);
        try
        {
            var indexing = Stopwatch.StartNew();
            var refresh = await service.RefreshAsync(projectId, CancellationToken.None, KnowledgeRefreshMode.Reconcile);
            Say($"[impacto] indexação: {indexing.Elapsed.TotalSeconds:N1} s, {refresh.Sources} fontes, {refresh.Pending} pendentes");
            Assert.True(refresh.Valid);

            var map = new ProjectStructureMap(runtime, data);
            var summary = await map.SummaryAsync(projectId, CancellationToken.None);
            Say($"[impacto] mapa: {summary?.Files} arquivos, {summary?.Imports} importações, {summary?.Uses} usos, {summary?.Tests} testes");

            var candidates = Directory.EnumerateFiles(Path.Combine(root, "runtime"), "*.cs", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
                .Where(path => !path.Contains("/obj/") && !path.Contains("/bin/") && !path.Contains("/tests/") && path.Split('/').Length >= 3)
                .Order(StringComparer.Ordinal).ToList();
            var sized = new List<(string Path, int Direct, int Deep)>();
            foreach (var path in candidates)
            {
                var one = await map.ReachAsync(projectId, [path], CancellationToken.None, new ReachQuery(1, null, "", 200, 200), root);
                sized.Add((path, one?.Affected.Count ?? 0, 0));
            }
            var byDirect = sized.OrderByDescending(item => item.Direct).ThenBy(item => item.Path, StringComparer.Ordinal).ToList();
            var hub = byDirect[0].Path;
            var common = byDirect.Where(item => item.Direct >= 3).Skip(byDirect.Count(item => item.Direct >= 3) / 2).First().Path;
            var leaf = byDirect.Last(item => item.Direct == 0).Path;
            Say($"[impacto] {candidates.Count} arquivos C# candidatos; direto: hub {byDirect[0].Direct}, comum {sized.First(item => item.Path == common).Direct}, folha 0");

            var workspace = engine.Workspace;
            var impact = new ProjectImpact(engine.Files, runtime, data);
            // Um servidor por chamada: o limite de 60 chamadas por minuto é do servidor e não é o que se mede aqui.
            McpServer NewServer() => new("1.2.3", new ProjectContextTools(
                () => workspace, engine.Files, new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(data), new FileDecisionStore(data), root,
                McpScope.For(root), runtime, data, new MemoryAudit()).Tools());
            JsonObject Call(string target, int depth, bool tests = false)
            {
                var server = NewServer();
                var arguments = new JsonObject { ["target"] = target, ["depth"] = depth };
                if (tests) arguments["include"] = new JsonArray("tests");
                return McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized,
                    McpWire.Request(1, "tools/call", new JsonObject { ["name"] = ImpactTool.Name, ["arguments"] = arguments }))[^1]["result"]!.AsObject();
            }

            Say("");
            Say($"[impacto] tempo em ms (p50 / p95 / máximo de {Runs} execuções); orçamento de p95 da 4.2: 70 ms, 650 ms, 1.000 ms nos saltos 1, 2, 3");
            foreach (var (label, target) in new[] { ("hub", hub), ("comum", common), ("folha", leaf) })
            {
                var before = await Time(() => LegacyImpact.AnalyzeAsync(engine.Files, runtime, data, null, workspace, projectId, target, ProjectImpact.DefaultLimit, CancellationToken.None));
                var after = await Time(() => impact.AnalyzeAsync(workspace, projectId, target, ProjectImpact.DefaultLimit, CancellationToken.None));
                Say($"  {label} {target}");
                Say($"    antes  (dependentes, só a análise) : {before.P50:N0} / {before.P95:N0} / {before.Max:N0}");
                Say($"    depois (reach, salto 1, só a análise): {after.P50:N0} / {after.P95:N0} / {after.Max:N0}");
                foreach (var depth in new[] { 1, 2, 3 })
                {
                    var tool = await Time(() => Task.FromResult(Call(target, depth)));
                    var answer = Call(target, depth);
                    Assert.True(answer["structuredContent"] is not null, answer.ToJsonString());
                    var result = answer["structuredContent"]!;
                    var cut = result["cut"];
                    Say($"    ferramenta, salto {depth} (de ponta a ponta)  : {tool.P50:N0} / {tool.P95:N0} / {tool.Max:N0}; {result["total"]} dependentes, " +
                        $"{result["dependents"]!.AsArray().Count} mostrados, cut {cut?["byDepth"]?.ToJsonString()}/{cut?["byTotal"]} omitidos {cut?["omitted"]}");
                }
            }

            Say("");
            Say("[impacto] amostra de saída (hub, salto 2, com testes):");
            var sample = Call(hub, 2, tests: true);
            var text = sample["content"]![0]!["text"]!.GetValue<string>();
            Say(text.Length > 3500 ? text[..3500] + "\n[...]" : text);
            Say("blindSpots: " + sample["structuredContent"]!["blindSpots"]!.ToJsonString());
            Say($"tamanho do texto: {text.Length} de 8000 caracteres");

            Say("");
            var sampleTargets = byDirect.Where((_, index) => index % Math.Max(1, byDirect.Count / 60) == 0).Select(item => item.Path)
                .Concat(["Tabela", "ProjectImpact", "McpServer", "ImpactTool", "KnowledgeRefreshService", "Inexistente"]).Distinct().ToList();
            var different = new List<string>();
            foreach (var target in sampleTargets)
            {
                var before = Describe(await LegacyImpact.AnalyzeAsync(engine.Files, runtime, data, null, workspace, projectId, target, ProjectImpact.DefaultLimit, CancellationToken.None));
                var after = Describe(await impact.AnalyzeAsync(workspace, projectId, target, ProjectImpact.DefaultLimit, CancellationToken.None));
                if (!before.SequenceEqual(after))
                    different.Add($"{target}: antes {before.Count} linhas, depois {after.Count}; primeira diferença: " +
                                  $"{before.Zip(after).Select((pair, index) => (pair, index)).FirstOrDefault(item => item.pair.First != item.pair.Second).pair}");
            }
            Say($"[impacto] equivalência: {sampleTargets.Count} alvos reais, {different.Count} diferentes");
            foreach (var line in different.Take(10)) Say("  " + line);
            Assert.Empty(different);
        }
        finally
        {
            await runtime.ShutdownAsync();
            if (Environment.GetEnvironmentVariable("MARILIZ_MEASURE_OUT") is { Length: > 0 } outFile) File.WriteAllText(outFile, _report.ToString());
            try { Directory.Delete(data, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
