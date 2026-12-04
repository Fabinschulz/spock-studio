using System.Diagnostics;
using Mariliz.Application.Engineering;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// A medida do projeto no teto do índice: 10.000 arquivos de verdade no disco, num repositório git de verdade, com o índice em dublê.
// Leva minutos para montar o projeto, então só roda quando pedida (MARILIZ_MEASURE_LARGE=1). O tempo sai na saída do teste; o que tem
// assert é o que não depende da máquina.
public sealed class KnowledgeRefreshLargeTimingTests(ITestOutputHelper output)
{
    public const string Variable = "MARILIZ_MEASURE_LARGE";
    private const int Scale = 5;
    private const string Changed = "backend/src/App/Modulo03/Classe0123.cs";
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [ToolFact("git")]
    public async Task Projeto_de_10000_arquivos_primeira_atualizacao_caminho_rapido_e_execucao()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(Variable) == "1", $"Medição longa: defina {Variable}=1 para rodar.");

        using var project = new TempProject();
        var paths = KnowledgeRefreshTimingTests.Generate(project, Scale);
        Assert.Equal(KnowledgeSources.MaxFiles, paths.Count);
        project.Git("init", "-b", "main");
        project.Git("-c", "core.autocrlf=false", "add", "-A");
        project.Git("-c", "core.autocrlf=false", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "base");

        var (serviceReads, executionReads) = (new ReadCounter(), new ReadCounter());
        var index = new FakeKnowledgeIndex(project.DataDir);
        var engine = LocalEngine.Create(project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        var projectId = engine.Workspace.Authorize(project.Root).Project!.ProjectId;
        var store = new FileKnowledgeRefreshStore(project.DataDir);
        var clock = new FakeClock { UtcNow = Now };
        var service = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(new CountingFilesFactory(new LocalProjectFilesFactory(), serviceReads)),
            index, index, store, project.DataDir, clock, store, new GitTrackedReader(new SystemProcessRunner()));
        var context = new WorkflowContextBuilder(engine.Workspace, index, new CountingFilesFactory(new LocalProjectFilesFactory(), executionReads),
            new SystemProcessRunner(), project.DataDir, refresh: service);
        var view = new ProjectKnowledgeService(engine.Workspace, new LocalProjectFilesFactory(), index, project.DataDir, clock, refreshes: store);

        async Task<(KnowledgeRefresh Result, TimeSpan Elapsed, int Requests)> Measure(KnowledgeRefreshMode mode)
        {
            serviceReads.Reset();
            var before = index.Requests.Count;
            var watch = Stopwatch.StartNew();
            var result = await service.RefreshAsync(projectId, CancellationToken.None, mode);
            return (result, watch.Elapsed, index.Requests.Count - before);
        }

        // (1) A primeira atualização em segundo plano: quem pediu vê o progresso e não fica preso a ela.
        var started = Stopwatch.StartNew();
        var work = service.StartDetached(projectId, KnowledgeRefreshMode.Reconcile);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (!work.IsCompleted)
        {
            if (service.Status(projectId).Progress is { } progress) seen.Add(progress.Stage);
            await Task.Delay(50);
        }
        var first = await work;
        Assert.Equal(0, first.Pending);
        Assert.Equal(KnowledgeSources.MaxFiles, index.Documents.Keys.Count(path => !path.StartsWith('@')));
        Assert.Contains(KnowledgeRefreshStages.Writing, seen);
        output.WriteLine($"[projeto grande] (1) primeira atualização, índice vazio: {Ms(started.Elapsed)}, {index.Requests.Count} rodadas, " +
                         $"{serviceReads.Read()}, {first.Sources} fontes, {first.Updated} gravadas");

        // (2) Nada mudou.
        var same = await Measure(KnowledgeRefreshMode.Reconcile);
        output.WriteLine($"[projeto grande] (2a) sem mudança, conferência completa: {Ms(same.Elapsed)}, {serviceReads.Read()}");
        var quiet = await Measure(KnowledgeRefreshMode.Fast);
        Assert.Equal((KnowledgeRefreshOutcomes.UpToDate, 0), (quiet.Result.Outcome, quiet.Requests));
        Assert.InRange(serviceReads.Read().Text, 0, 10);
        output.WriteLine($"[projeto grande] (2b) sem mudança, caminho rápido: {Ms(quiet.Elapsed)}, {serviceReads.Read()}");

        // (3) Um arquivo mudou, sem commit.
        project.Write(Changed, project.Read(Changed) + "// ajuste no calculo do frete\n");
        var edited = await Measure(KnowledgeRefreshMode.Fast);
        Assert.Equal((1, 0, 1), (edited.Result.Updated, edited.Result.Pending, edited.Requests));
        output.WriteLine($"[projeto grande] (3) um arquivo mudado, caminho rápido: {Ms(edited.Elapsed)}, {serviceReads.Read()}");

        // (4) A execução num projeto grande: não abre arquivo do índice e manda a lista sem texto.
        project.Write(Changed, project.Read(Changed) + "// outro ajuste\n");
        executionReads.Reset();
        var watch = Stopwatch.StartNew();
        var built = await context.BuildAsync(projectId, CancellationToken.None);
        watch.Stop();
        var sources = built["sources"]!.AsArray();
        Assert.Equal(index.Documents.Count, sources.Count);
        Assert.All(sources, source => Assert.Null(source!["text"]));
        Assert.Equal(0, executionReads.TextsOf(Changed));
        output.WriteLine($"[projeto grande] (4) contexto da execução com um arquivo mudado: {Ms(watch.Elapsed)}, {executionReads.Read()}, " +
                         $"{sources.Count} fontes sem texto, {built.ToJsonString().Length:N0} caracteres no pedido");

        // (5) A tela Conhecimento continua lendo o projeto inteiro para mostrar o que entra e o que fica de fora.
        watch.Restart();
        var knowledge = await view.InspectAsync(projectId, CancellationToken.None);
        watch.Stop();
        Assert.Equal(KnowledgeSources.MaxFiles, knowledge.Allowed);
        output.WriteLine($"[projeto grande] (5) tela Conhecimento: {Ms(watch.Elapsed)}");
    }

    private static string Ms(TimeSpan elapsed) => $"{elapsed.TotalMilliseconds:N0} ms";
}
