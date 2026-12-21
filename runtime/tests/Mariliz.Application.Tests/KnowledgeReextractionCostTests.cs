using System.Diagnostics;
using System.Text.Json.Nodes;
using Mariliz.Application.Engineering;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// O custo do lado do motor quando a versão de um extrator sobe: o texto de todos os arquivos viaja de novo, e o Python só refaz os da
// linguagem. Roda o motor de verdade e o Python de verdade sobre uma pasta (o repositório, ou MARILIZ_MEASURE_PROJECT), compara a primeira
// indexação com a atualização depois da subida e mostra tempo, pedidos, tamanho dos lotes e memória de pico dos dois processos. A subida
// é simulada do jeito que ela se apresenta: os documentos do índice ficam com um resumo de extrator que não é o de hoje, e o registro do
// motor guarda um resumo de fontes de antes. Só roda quando pedida (MARILIZ_MEASURE_REEXTRACT=1); o que tem assert é o que não depende da máquina.
public sealed class KnowledgeReextractionCostTests(ITestOutputHelper output)
{
    public const string Variable = "MARILIZ_MEASURE_REEXTRACT";
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    // Passa tudo o que o runtime do índice recebe: o motor não vê a diferença, e o teste fica com o tamanho de cada pedido.
    private sealed class Recording(LoopbackAiRuntime inner) : IKnowledgeIndexRuntime
    {
        public List<(int Sources, int Texts, long Chars, TimeSpan Elapsed)> Requests { get; } = [];
        public async Task<JsonObject> SyncKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            var sources = request["sources"]!.AsArray();
            var texts = sources.Where(source => source!["text"] is not null).ToList();
            var chars = texts.Sum(source => (long)source!["text"]!.GetValue<string>().Length);
            var watch = Stopwatch.StartNew();
            var answer = await inner.SyncKnowledgeAsync(request, ct);
            Requests.Add((sources.Count, texts.Count, chars, watch.Elapsed));
            return answer;
        }
    }

    // A memória é a de trabalho (a que o sistema mostra), amostrada de 20 em 20 ms: o pico de verdade de uma fase curta ficaria de fora de uma
    // leitura só. O Python do índice sobe por um lançador, então vale o maior processo ``python`` nascido depois do começo do teste.
    private sealed class PeakSampler : IAsyncDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _task;
        public long Engine { get; private set; }
        public long Python { get; private set; }

        public PeakSampler(DateTime startedAt)
        {
            _task = Task.Run(async () =>
            {
                using var self = Process.GetCurrentProcess();
                while (!_stop.IsCancellationRequested)
                {
                    self.Refresh();
                    Engine = Math.Max(Engine, self.WorkingSet64);
                    foreach (var process in Process.GetProcessesByName("python"))
                    {
                        using (process)
                        {
                            try
                            {
                                if (process.StartTime >= startedAt) Python = Math.Max(Python, process.WorkingSet64);
                            }
                            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                            {
                                // O processo acabou de sair.
                            }
                        }
                    }
                    try { await Task.Delay(20, _stop.Token); } catch (OperationCanceledException) { }
                }
            });
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            await _task;
            _stop.Dispose();
        }
    }

    [Fact]
    public async Task Uma_versao_nova_de_extrator_reenvia_so_o_texto_da_linguagem_dele_e_o_custo_e_medido()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(Variable) == "1", $"Medição longa: defina {Variable}=1 para rodar.");

        var root = Environment.GetEnvironmentVariable("MARILIZ_MEASURE_PROJECT") is { Length: > 0 } given ? given : ContractFiles.Root;
        var data = Directory.CreateTempSubdirectory("mariliz-data-").FullName;
        var engine = LocalEngine.Create(data, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        var projectId = engine.Workspace.Authorize(root).Project!.ProjectId;
        var runtime = new LoopbackAiRuntime();
        var recording = new Recording(runtime);
        var startedAt = DateTime.Now;
        var store = new FileKnowledgeRefreshStore(data);
        var service = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), runtime, recording, store, data,
            new FakeClock { UtcNow = Now }, store);

        async Task<(KnowledgeRefresh Result, TimeSpan Elapsed, long Allocated, long EngineMemory, long PythonMemory)> Measure()
        {
            recording.Requests.Clear();
            GC.Collect();
            var allocated = GC.GetTotalAllocatedBytes(precise: true);
            await using var sampler = new PeakSampler(startedAt);
            var watch = Stopwatch.StartNew();
            var result = await service.RefreshAsync(projectId, CancellationToken.None, KnowledgeRefreshMode.Reconcile);
            watch.Stop();
            allocated = GC.GetTotalAllocatedBytes(precise: true) - allocated;
            return (result, watch.Elapsed, allocated, sampler.Engine, sampler.Python);
        }

        void Report(string label, (KnowledgeRefresh Result, TimeSpan Elapsed, long Allocated, long EngineMemory, long PythonMemory) run)
        {
            var requests = recording.Requests;
            var texts = requests.Select(request => request.Texts).ToList();
            output.WriteLine($"[reextração] {label}: {run.Elapsed.TotalMilliseconds:N0} ms, {requests.Count} pedidos de gravação, {run.Result.Sources} fontes, " +
                             $"{run.Result.Updated} gravadas, {run.Result.Pending} pendentes");
            output.WriteLine($"  tempo dentro do Python: {requests.Sum(request => request.Elapsed.TotalMilliseconds):N0} ms; textos por pedido: " +
                             $"mín {texts.DefaultIfEmpty(0).Min()}, máx {texts.DefaultIfEmpty(0).Max()}, total {texts.Sum()}; " +
                             $"caracteres por pedido: máx {requests.Select(request => request.Chars).DefaultIfEmpty(0).Max():N0}, total {requests.Sum(request => request.Chars):N0}");
            output.WriteLine($"  alocado no motor: {run.Allocated / 1_048_576.0:N0} MB; memória de trabalho de pico: motor {run.EngineMemory / 1_048_576.0:N0} MB, " +
                             $"Python {run.PythonMemory / 1_048_576.0:N0} MB");
        }

        try
        {
            var first = await Measure();
            Report("primeira indexação, índice vazio", first);
            Assert.Equal(0, first.Result.Pending);
            Assert.True(first.Result.Valid);
            Assert.Equal(first.Result.Sources, first.Result.Documents);

            var settled = await Measure();
            Assert.Equal(KnowledgeRefreshOutcomes.UpToDate, settled.Result.Outcome);
            Assert.Empty(recording.Requests);

            var watchManifest = Stopwatch.StartNew();
            var manifest = await runtime.IndexedHashesAsync(projectId, data, CancellationToken.None);
            output.WriteLine($"[reextração] uma leitura do manifesto ({manifest.Count} documentos): {watchManifest.Elapsed.TotalMilliseconds:N0} ms");

            // A subida: o índice tem um resumo de extrator que não é o de hoje, e o motor guarda um resumo de fontes de antes. Uma camada que
            // atende todas as linguagens (a léxica) deixa tudo velho; uma de uma linguagem só, os arquivos dela.
            foreach (var language in new[] { "", "csharp", "typescript", "dart" })
            {
                var stale = StaleExtractors(data, projectId, language);
                var state = store.Read(projectId)!;
                store.Write(projectId, state with { Digest = "antes-da-subida" });
                store.WriteScan(projectId, store.ReadScan(projectId)! with { Digest = "antes-da-subida" });
                Assert.Equal(stale, (await runtime.IndexedHashesAsync(projectId, data, CancellationToken.None)).Values.Count(hash => hash.EndsWith("!reextract", StringComparison.Ordinal)));

                var bumped = await Measure();
                Report($"depois da subida de versão ({(language.Length == 0 ? "todas as linguagens" : language)}, {stale} documentos velhos)", bumped);
                Assert.Equal(0, bumped.Result.Pending);
                Assert.True(bumped.Result.Valid);
                Assert.Equal(stale, bumped.Result.Updated);
                Assert.DoesNotContain((await runtime.IndexedHashesAsync(projectId, data, CancellationToken.None)).Values, hash => hash.EndsWith("!reextract", StringComparison.Ordinal));

                var after = await Measure();
                Assert.Equal(KnowledgeRefreshOutcomes.UpToDate, after.Result.Outcome);
                Assert.Empty(recording.Requests);
            }
        }
        finally
        {
            await runtime.ShutdownAsync();
            try { Directory.Delete(data, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    // O Python é o dono do índice: a subida de versão dele é simulada por ele mesmo, com o mesmo SQLite que o índice usa. Devolve quantos documentos ficaram velhos.
    private static int StaleExtractors(string data, string projectId, string language)
    {
        var index = Path.Combine(data, "projects", projectId, "knowledge", "index.sqlite");
        var python = AiRuntimeLocator.PythonCandidates(null).First();
        var info = new ProcessStartInfo(python) { RedirectStandardError = true, RedirectStandardOutput = true };
        info.ArgumentList.Add("-c");
        info.ArgumentList.Add("import sqlite3, sys; c = sqlite3.connect(sys.argv[1]); " +
                              "n = c.execute(\"UPDATE documents SET extractor_fp = 'antigo' WHERE substr(path, 1, 1) <> '@' AND (? = '' OR language = ?)\", (sys.argv[2], sys.argv[2])).rowcount; " +
                              "c.commit(); c.close(); print(n)");
        info.ArgumentList.Add(index);
        info.ArgumentList.Add(language);
        using var process = Process.Start(info)!;
        var found = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, process.StandardError.ReadToEnd());
        return int.Parse(found.Trim());
    }
}
