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
using Microsoft.Data.Sqlite;

namespace Mariliz.Application.Tests;

// O tamanho e o tempo da spock_impact com e sem os campos da versão 4 (entryPoints e capabilities), com o motor e o Python de verdade, sobre uma pasta (o repositório,
// ou MARILIZ_MEASURE_PROJECT): num arquivo do núcleo comum, num arquivo próprio de uma tela e no arquivo C# com mais dependentes. "Fria" é a primeira pergunta depois de
// apagar o levantamento guardado, o que na prática acontece uma vez por revisão do índice; "repetida" é a mediana das seguintes. Só roda quando pedido
// (MARILIZ_MEASURE_IMPACT_ENTRY=1); MARILIZ_MEASURE_OUT guarda o relatório num arquivo.
public sealed class ImpactEntryPointsMeasurementTests(ITestOutputHelper output)
{
    public const string Variable = "MARILIZ_MEASURE_IMPACT_ENTRY";
    private const int Runs = 9;
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly (string Label, string[] Include)[] Variants = [("sem os campos", []), ("entryPoints", ["entryPoints"]), ("capabilities", ["capabilities"])];
    private readonly StringBuilder _report = new();

    private void Say(string line)
    {
        output.WriteLine(line);
        _report.AppendLine(line);
    }

    // O levantamento das capacidades é guardado por revisão do índice: apagá-lo é o que faz a pergunta seguinte ser a fria, sem refazer o índice.
    private static void Forget(string data, string projectId)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(data, "projects", projectId, "knowledge", "index.sqlite"), Pooling = false
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM analysis_results WHERE kind = 'capabilities'";
        command.ExecuteNonQuery();
    }

    [Fact]
    public async Task O_tamanho_e_o_tempo_do_spock_impact_com_e_sem_pontos_de_entrada_no_motor_de_verdade()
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
            Say($"[pontos de entrada] indexação: {indexing.Elapsed.TotalSeconds:N1} s, {refresh.Sources} fontes, {refresh.Pending} pendentes");
            Assert.True(refresh.Valid);

            var map = new ProjectStructureMap(runtime, data);
            var survey = await map.CapabilitiesAsync(projectId, CancellationToken.None, null, CapabilityLimits.MaxLimit, root);
            Assert.NotNull(survey);
            Say($"[pontos de entrada] {survey.Overlap.Population} pontos de entrada com fecho; núcleo comum a partir de {survey.Overlap.CoreAt}; união dos fechos: " +
                $"{survey.Overlap.Files} arquivos ({survey.Overlap.Exclusive} exclusivos, {survey.Overlap.Shared} partilhados, {survey.Overlap.Core} do núcleo comum)");
            var core = survey.Overlap.CoreSample[0];
            var own = "";
            foreach (var candidate in survey.Items.Where(item => item.Closure.Exclusive > 0).OrderBy(item => item.Id, StringComparer.Ordinal))
            {
                var detail = await map.CapabilityAsync(projectId, candidate.EntryPoint.Id, CancellationToken.None, CapabilityLimits.MaxFiles, root);
                own = detail?.Items.Single().Detail?.Members.LastOrDefault(member => member.Band == ClosureBands.Exclusive)?.File ?? "";
                if (own.Length > 0) break;
            }
            Assert.True(own.Length > 0, "Nenhuma tela tem arquivo próprio neste projeto.");

            var candidates = Directory.EnumerateFiles(Path.Combine(root, "runtime"), "*.cs", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
                .Where(path => !path.Contains("/obj/") && !path.Contains("/bin/") && !path.Contains("/tests/") && path.Split('/').Length >= 3)
                .Order(StringComparer.Ordinal).ToList();
            var (hub, direct) = ("", -1);
            foreach (var path in candidates)
            {
                var count = (await map.ReachAsync(projectId, [path], CancellationToken.None, new ReachQuery(1, null, "", 200, 200), root))?.Affected.Count ?? 0;
                if (count > direct) (hub, direct) = (path, count);
            }
            Say($"[pontos de entrada] alvos: núcleo comum {core}; próprio de uma tela {own}; hub C# {hub} ({direct} dependentes diretos lidos)");

            var workspace = engine.Workspace;
            // Um servidor por chamada: o limite de 60 chamadas por minuto é do servidor e não é o que se mede aqui.
            JsonObject Call(string target, string[] include, int? limit = null)
            {
                var server = new McpServer("1.2.3", new ProjectContextTools(
                    () => workspace, engine.Files, new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(data), new FileDecisionStore(data), root,
                    McpScope.For(root), runtime, data, new MemoryAudit()).Tools());
                var arguments = new JsonObject { ["target"] = target };
                if (include.Length > 0) arguments["include"] = new JsonArray([.. include.Select(item => (JsonNode)item)]);
                if (limit is { } wanted) arguments["limit"] = wanted;
                var result = McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized,
                    McpWire.Request(1, "tools/call", new JsonObject { ["name"] = ImpactTool.Name, ["arguments"] = arguments }))[^1]["result"]!.AsObject();
                Assert.False(result["isError"]!.GetValue<bool>(), result.ToJsonString());
                McpContracts.AssertValid(ImpactTool.Name, result["structuredContent"]);
                return result;
            }

            var (summarized, listsCut, filesAsked) = (0, 0, 0);
            Say("");
            Say($"[pontos de entrada] tempo em ms: fria (levantamento apagado antes) e repetida (mediana de {Runs}); tamanho: texto em caracteres e JSON em bytes");
            foreach (var (label, target, limit) in new (string, string, int?)[] { ("núcleo comum", core, null), ("próprio de uma tela", own, null), ("hub C#", hub, null), ("hub C#, limit 30", hub, ProjectImpact.MaxLimit) })
            {
                Say($"  {label}: {target}");
                foreach (var (variant, include) in Variants)
                {
                    Forget(data, projectId);
                    var watch = Stopwatch.StartNew();
                    var answer = Call(target, include, limit);
                    var cold = watch.Elapsed.TotalMilliseconds;
                    var times = new List<double>();
                    for (var i = 0; i < Runs; i++)
                    {
                        watch.Restart();
                        answer = Call(target, include, limit);
                        times.Add(watch.Elapsed.TotalMilliseconds);
                    }
                    times.Sort();
                    var structured = answer["structuredContent"]!;
                    var text = answer["content"]![0]!["text"]!.GetValue<string>();
                    var line = $"    {variant,-14}: fria {cold:N0}, repetida {times[times.Count / 2]:N0}; texto {text.Length} de {ImpactTool.MaxChars}, JSON {Encoding.UTF8.GetByteCount(structured.ToJsonString())} bytes; " +
                               $"{structured["dependents"]!.AsArray().Count} dependentes mostrados de {structured["total"]}";
                    if (structured["entryPoints"] is { } found)
                    {
                        var cut = found["cut"]!;
                        var files = found["files"]!.AsArray();
                        line += $"; {files.Count} arquivos, {files.Count(file => file!["reachedBy"]!.GetValue<int>() > 0)} alcançados, {cut["summarized"]} resumidos, {cut["listsCut"]} com lista cortada, " +
                                $"{cut["omitted"]} fora das listas, {found["listed"]!.AsArray().Count} pontos de entrada listados, {cut["withheld"]} retidos";
                        if (variant == "entryPoints" && limit is null)
                        {
                            summarized += cut["summarized"]!.GetValue<int>();
                            listsCut += cut["listsCut"]!.GetValue<int>();
                            filesAsked += files.Count;
                        }
                    }
                    Say(line);
                }
            }
            Say("");
            Say($"[pontos de entrada] nos três alvos (limite padrão): {filesAsked} arquivos respondidos, {summarized} resumidos como núcleo comum, {listsCut} com a lista cortada pelo teto");

            Say("");
            Say("[pontos de entrada] amostra de saída (próprio de uma tela, com capabilities), só a seção nova do texto:");
            var sample = Call(own, ["capabilities"]);
            var sampleText = sample["content"]![0]!["text"]!.GetValue<string>();
            var at = sampleText.IndexOf("## Pontos de entrada", StringComparison.Ordinal);
            Say(at >= 0 ? sampleText[at..] : "[a seção não saiu]");
            Say("files: " + sample["structuredContent"]!["entryPoints"]!["files"]!.ToJsonString());
            Say("amostra do núcleo comum: " + Call(core, ["entryPoints"])["structuredContent"]!["entryPoints"]!["files"]![0]!.ToJsonString());
        }
        finally
        {
            await runtime.ShutdownAsync();
            if (Environment.GetEnvironmentVariable("MARILIZ_MEASURE_OUT") is { Length: > 0 } outFile) File.WriteAllText(outFile, _report.ToString());
            try { Directory.Delete(data, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
