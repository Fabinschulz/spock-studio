using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// Quem consome o mapa do índice: a revisão (chamadores no que o modelo recebe) e a busca (dependência que mudou), com o Python de verdade.
public class ProjectMapUsageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private const string Frete = "export function calcular(valor) {\n  return valor * 2;\n}\n";
    private const string Pedido = "import { calcular } from './frete';\n\nexport const total = (valor) => calcular(valor) + 1;\n";

    [Fact]
    public void A_secao_de_chamadores_agrupa_por_arquivo_redige_segredo_e_corta_no_teto()
    {
        var token = "ghp_" + new string('k', 36);
        var callers = new List<CallerContext>
        {
            new("src/frete.js", "src/pedido.js", "imports", [(1, "import { calcular } from './frete';"), (3, $"const chave = \"{token}\";")]),
            new("src/frete.js", "tests/frete.test.js", "tests", [(2, "calcular(2)")])
        };

        var section = ModelReviewer.CallersSection(callers);

        Assert.Contains("### src/frete.js é usado por:", section, StringComparison.Ordinal);
        Assert.Contains("- src/pedido.js (importa)", section, StringComparison.Ordinal);
        Assert.Contains("- tests/frete.test.js (teste)", section, StringComparison.Ordinal);
        Assert.DoesNotContain(token, section, StringComparison.Ordinal);

        var many = Enumerable.Range(0, 80).Select(n => new CallerContext($"src/f{n}.js", $"src/c{n}.js", "uses", [(1, new string('x', 120))])).ToList();
        var cut = ModelReviewer.CallersSection(many);
        Assert.True(cut.Length <= ModelReviewer.MaxCallerChars + 200);
        Assert.Contains("(restante dos chamadores cortado)", cut, StringComparison.Ordinal);
        Assert.Equal("", ModelReviewer.CallersSection(null));
        Assert.Equal("", ModelReviewer.CallersSection([]));
    }

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public LocalEngine Engine { get; }
        public LoopbackAiRuntime Runtime { get; } = new();
        public string ProjectId { get; }
        public ScriptedIntentChat Chat { get; } = new();

        public Setup()
        {
            Engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            Project.Write("src/frete.js", Frete);
            Project.Write("src/pedido.js", Pedido);
            Project.Write("tests/frete.test.js", "import { calcular } from '../src/frete';\ntest('dobra', () => calcular(2));\n");
            Project.Git("init", "-b", "main");
            Project.Git("add", "-A");
            Project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
            ProjectId = Engine.Workspace.Authorize(Project.Root).Project!.ProjectId;
        }

        public Task<KnowledgeRefresh> RefreshAsync()
        {
            var store = new FileKnowledgeRefreshStore(Project.DataDir);
            return new KnowledgeRefreshService(Engine.Workspace, new KnowledgeFeed(Engine.Files), Runtime, Runtime, store, Project.DataDir, new FakeClock { UtcNow = Now })
                .RefreshAsync(ProjectId, CancellationToken.None);
        }

        public CodeReviewService Review(bool withMap)
        {
            var files = new TestFilesFactory();
            var gateway = new ModelGateway(new FakeModelSettings(true), new UnusedModelTransport(), chat: Chat);
            return new CodeReviewService(Engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), new FileReviewStore(Project.DataDir),
                new FakeClock(), files, new MemoryAudit(), modelReviewer: new ModelReviewer(gateway),
                structure: withMap ? new ProjectStructureMap(Runtime, Project.DataDir) : null);
        }

        public string Prompt => Chat.Seen[^1].Messages.Single(message => message.Role == "user").Content;

        public void Dispose()
        {
            Runtime.ShutdownAsync().GetAwaiter().GetResult();
            Project.Dispose();
        }
    }

    [ToolFact("git")]
    public async Task A_revisao_manda_ao_modelo_quem_usa_o_arquivo_alterado_e_o_diff_continua_o_mesmo()
    {
        using var s = new Setup();
        await s.RefreshAsync();
        s.Project.Write("src/frete.js", Frete.Replace("valor * 2", "valor * 3"));
        s.Chat.Reply = _ => "{\"findings\":[]}";

        var withMap = await s.Review(withMap: true).ReviewWorkingTreeAsync(s.ProjectId, new ReviewOptions(UseModel: true), CancellationToken.None);
        var promptWithMap = s.Prompt;
        await s.Review(withMap: false).ReviewWorkingTreeAsync(s.ProjectId, new ReviewOptions(UseModel: true), CancellationToken.None);
        var promptWithout = s.Prompt;

        Assert.Contains("<callers>", promptWithMap, StringComparison.Ordinal);
        Assert.Contains("### src/frete.js é usado por:", promptWithMap, StringComparison.Ordinal);
        Assert.Contains("src/pedido.js (importa)", promptWithMap, StringComparison.Ordinal);
        Assert.Contains("import { calcular } from './frete';", promptWithMap, StringComparison.Ordinal);
        // Produção antes do teste, e o texto do chamador vem da pasta de trabalho.
        Assert.True(promptWithMap.IndexOf("src/pedido.js", StringComparison.Ordinal) < promptWithMap.IndexOf("tests/frete.test.js", StringComparison.Ordinal));
        // Sem o mapa nada do que já ia ao modelo muda: o que vem antes dos chamadores é igual, byte a byte.
        Assert.DoesNotContain("<callers>", promptWithout, StringComparison.Ordinal);
        Assert.Equal(promptWithout, promptWithMap[..promptWithMap.IndexOf("\n<callers>", StringComparison.Ordinal)]);
        Assert.Contains(withMap.Limitations, item => item.Contains("recebeu 2 chamador(es) de 1 arquivo(s)", StringComparison.Ordinal));
    }

    [ToolFact("git")]
    public async Task Sem_indice_a_revisao_segue_sem_chamadores_e_diz_que_o_mapa_nao_estava_disponivel()
    {
        using var s = new Setup();
        s.Project.Write("src/frete.js", Frete.Replace("valor * 2", "valor * 3"));
        s.Chat.Reply = _ => "{\"findings\":[]}";

        var review = await s.Review(withMap: true).ReviewWorkingTreeAsync(s.ProjectId, new ReviewOptions(UseModel: true), CancellationToken.None);

        Assert.DoesNotContain("<callers>", s.Prompt, StringComparison.Ordinal);
        Assert.Contains(review.Limitations, item => item.Contains("mapa de dependências do índice não estava disponível", StringComparison.Ordinal));
    }

    [ToolFact("git")]
    public async Task O_juiz_de_dependencias_le_o_mapa_do_indice_real_e_sem_indice_diz_que_o_mapa_nao_respondeu()
    {
        using var s = new Setup();
        s.Project.Write("src/frete.js", Frete.Replace("valor * 2", "valor * 3"));

        var withoutIndex = await s.Review(withMap: true).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);
        await s.RefreshAsync();
        var withIndex = await s.Review(withMap: true).ReviewWorkingTreeAsync(s.ProjectId, CancellationToken.None);

        Assert.Equal((ReviewVerdicts.NotRun, DependencyImpact.NotRunReasons.MapUnavailable),
            (withoutIndex.Judges.Single(judge => judge.Id == JudgeIds.Dependency).Verdict, withoutIndex.Judges.Single(judge => judge.Id == JudgeIds.Dependency).Reason));
        var judge = withIndex.Judges.Single(judge => judge.Id == JudgeIds.Dependency);
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, judge.Verdict);
        Assert.Contains("src/pedido.js", judge.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dependencia_que_mudou_depois_da_indexacao_marca_o_trecho_de_quem_depende_dela_sem_reindexar()
    {
        using var s = new Setup();
        await s.RefreshAsync();
        var search = new ProjectIndexSearch(s.Engine.Files, new FileDecisionStore(s.Project.DataDir), s.Runtime, s.Project.DataDir);

        var before = await search.SearchAsync(s.Engine.Workspace, s.ProjectId, "calcular valor total", 10, [], CancellationToken.None);
        Assert.All(before.Delivered, hit => Assert.Null(hit.StaleVia));

        s.Project.Write("src/frete.js", Frete.Replace("valor * 2", "valor * 3"));
        var after = await search.SearchAsync(s.Engine.Workspace, s.ProjectId, "calcular valor total", 10, [], CancellationToken.None);

        var pedido = after.Delivered.Where(hit => hit.Path == "src/pedido.js").ToList();
        Assert.NotEmpty(pedido);
        Assert.All(pedido, hit => Assert.False(hit.Stale));
        Assert.All(pedido, hit => Assert.Equal(["src/frete.js"], hit.StaleVia));
        // O arquivo que mudou continua marcado do jeito de sempre, e não fica "defasado por dependência" dele mesmo.
        var frete = after.Delivered.Where(hit => hit.Path == "src/frete.js").ToList();
        Assert.NotEmpty(frete);
        Assert.All(frete, hit => Assert.True(hit.Stale));
        Assert.All(frete, hit => Assert.Null(hit.StaleVia));

        // Atualizar o índice limpa as duas marcas.
        await s.RefreshAsync();
        var refreshed = await search.SearchAsync(s.Engine.Workspace, s.ProjectId, "calcular valor total", 10, [], CancellationToken.None);
        Assert.All(refreshed.Delivered, hit => Assert.False(hit.Stale));
        Assert.All(refreshed.Delivered, hit => Assert.Null(hit.StaleVia));
    }
}
