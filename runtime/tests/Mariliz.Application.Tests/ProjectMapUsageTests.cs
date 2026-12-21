using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Models;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// Quem consome o mapa do índice: a revisão (impacto do diff no que o modelo recebe) e a busca (dependência que mudou), com o Python de verdade.
public class ProjectMapUsageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private const string Frete = "export function calcular(valor) {\n  return valor * 2;\n}\n";
    private const string Pedido = "import { calcular } from './frete';\n\nexport const total = (valor) => calcular(valor) + 1;\n";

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
        Assert.Contains("Arquivos alterados: src/frete.js", promptWithMap, StringComparison.Ordinal);
        Assert.Contains("- src/pedido.js [imports] (strong)", promptWithMap, StringComparison.Ordinal);
        Assert.Contains("import { calcular } from './frete';", promptWithMap, StringComparison.Ordinal);
        Assert.Contains("## Pontos cegos", promptWithMap, StringComparison.Ordinal);
        // O teste que usa o arquivo entra pela mesma lista, com a força do caminho, e o texto vem da pasta de trabalho.
        Assert.Contains("- tests/frete.test.js [tests]", promptWithMap, StringComparison.Ordinal);
        // Sem o mapa nada do que já ia ao modelo muda: o que vem antes da seção é igual, byte a byte.
        Assert.DoesNotContain("<callers>", promptWithout, StringComparison.Ordinal);
        Assert.Equal(promptWithout, promptWithMap[..promptWithMap.IndexOf("\n<callers>", StringComparison.Ordinal)]);
        Assert.Contains(withMap.Limitations, item => item.Contains("recebeu o impacto dos 1 arquivo(s)", StringComparison.Ordinal));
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
