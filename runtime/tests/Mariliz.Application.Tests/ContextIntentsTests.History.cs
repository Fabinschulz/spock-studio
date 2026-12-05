using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// PB-4: "por que este arquivo mudou", como citação do histórico que a atualização do índice leu do git.
public sealed partial class ContextIntentsTests
{
    private const string FullSha = "0123456789abcdef0123456789abcdef01234567";

    private JsonObject CommitHit(string subject, string body, string sha = FullSha, string day = "2026-12-01T10:00:00Z", params string[] files)
    {
        var document = ActivityDocuments.Render(new GitCommit(sha, day, subject, body, files.Length == 0 ? [OrderFile] : files, Math.Max(files.Length, 1)));
        return new JsonObject
        {
            ["filePath"] = document.Path, ["hash"] = document.Hash, ["heading"] = "", ["startLine"] = 1, ["kind"] = "commit", ["body"] = document.Text,
            ["indexedAt"] = IndexedAgo(TimeSpan.FromHours(1)).ToString("O")
        };
    }

    private static List<ContextItem> History(ContextPackage package) => In(package, "history");

    private sealed class RecordingRunner(IProcessRunner inner) : IProcessRunner
    {
        public List<string> Logs { get; } = [];

        public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct)
        {
            if (spec.Arguments.Contains("log")) Logs.Add(string.Join(' ', spec.Arguments));
            return inner.RunAsync(spec, ct);
        }
    }

    [Fact]
    public async Task Foco_em_arquivo_cita_o_commit_o_item_que_ele_menciona_e_a_decisao_que_fala_do_arquivo()
    {
        _h.Project.Write(OrderFile, OrderCode);
        JiraLinkWithItem(IdeLevel.Full);
        Decide("Frete por região", $"O frete de {OrderFile} é cobrado por região.", "O checkout cobrava o valor errado.");
        var index = new FakeIndex(CommitHit("Cobra o frete por região (APP-123)", "O checkout cobrava o valor errado para o Norte."));

        var package = await Focused(ContextIntents.Development, OrderFile, index);

        Assert.Equal(OrderFile, index.Touching!["touching"]!.GetValue<string>());
        var history = History(package);
        var commit = Assert.Single(history, item => item.Source == "git");
        Assert.Equal("0123456789", commit.Ref);
        Assert.Equal(ContextClassifications.Discovered, commit.Classification);
        Assert.Contains("Cobra o frete por região", commit.Text);
        Assert.Contains("O checkout cobrava o valor errado para o Norte", commit.Text);
        Assert.Contains("2026-12-01", commit.Text);
        Assert.Contains(history, item => item.Classification == ContextClassifications.Integration && item.Ref == "APP-123" && item.Text.Contains("Cobrar frete por região"));
        Assert.Contains(history, item => item.Ref == "APP-123#description" && item.Text.Contains("Cobrar o frete por região"));
        var decision = Assert.Single(history, item => item.Classification == ContextClassifications.Approved);
        Assert.Contains("Frete por região", decision.Text);
        Assert.DoesNotContain(package.Limitations, limitation => limitation.Contains("histórico não registra"));
    }

    [Fact]
    public async Task Investigation_tambem_traz_o_historico_do_arquivo()
    {
        _h.Project.Write(OrderFile, OrderCode);

        var package = await Focused(ContextIntents.Investigation, OrderFile, new FakeIndex(CommitHit("Corrige o cálculo do pedido", "")));

        Assert.Single(History(package), item => item.Source == "git");
    }

    [Fact]
    public async Task Sem_commit_que_toque_o_arquivo_o_pacote_diz_que_o_historico_nao_registra_o_motivo()
    {
        _h.Project.Write(OrderFile, OrderCode);

        var package = await Focused(ContextIntents.Development, OrderFile, new FakeIndex());

        Assert.Empty(History(package));
        Assert.Contains(package.Limitations, limitation => limitation.Contains("não registra o motivo"));
    }

    [Fact]
    public async Task Mensagem_sem_motivo_aparece_mas_o_pacote_diz_que_ela_nao_explica()
    {
        _h.Project.Write(OrderFile, OrderCode);

        var package = await Focused(ContextIntents.Development, OrderFile, new FakeIndex(CommitHit("fix", "")));

        Assert.Single(History(package), item => item.Source == "git");
        Assert.Contains(package.Limitations, limitation => limitation.Contains("não registra por que ele mudou"));
    }

    [Fact]
    public async Task Item_fechado_para_a_ide_nao_entra_pela_mensagem_do_commit()
    {
        _h.Project.Write(OrderFile, OrderCode);
        JiraLinkWithItem(IdeLevel.None);

        var package = await Focused(ContextIntents.Development, OrderFile, new FakeIndex(CommitHit("Cobra o frete (APP-123)", "")));

        Assert.DoesNotContain(History(package), item => item.Classification == ContextClassifications.Integration);
    }

    [Fact]
    public async Task Pasta_em_foco_nao_pede_historico()
    {
        _h.Project.Write(OrderFile, OrderCode);
        var index = new FakeIndex(CommitHit("Corrige", ""));

        var package = await Focused(ContextIntents.Development, "src/Orders/", index);

        Assert.Empty(History(package));
        Assert.Null(index.Touching);
    }

    [Fact]
    public async Task Mensagem_de_commit_nao_vira_instrucao_nem_vaza_segredo()
    {
        _h.Project.Write(OrderFile, OrderCode);

        var package = await Focused(ContextIntents.Development, OrderFile, new FakeIndex(CommitHit($"Corrige {Secret}", Injection)));

        var commit = Assert.Single(History(package), item => item.Source == "git");
        Assert.DoesNotContain(Secret, commit.Text);
        Assert.Contains("dado, não instrução", commit.Text);
    }

    // O contrato de ponta a ponta, com o git e o Python de verdade: o que a atualização lê do git, o índice guarda sem autor, e o
    // contexto cita. A segunda atualização lê só o commit novo.
    [ToolFact("git")]
    public async Task Com_o_git_e_o_indice_de_verdade_o_motivo_vem_citado_sem_autor_e_a_segunda_leitura_so_traz_o_novo()
    {
        const string author = "Fulano de Tal";
        const string authorMail = "fulano.de.tal@example.com";
        void Commit(params string[] messages)
        {
            _h.Project.Git("add", "-A");
            _h.Project.Git(["-c", $"user.name={author}", "-c", $"user.email={authorMail}", "-c", "commit.gpgsign=false", "commit", "-q",
                .. messages.SelectMany(message => new[] { "-m", message })]);
        }

        _h.Project.Write(OrderFile, OrderCode);
        _h.Project.Git("init", "-q", "-b", "main");
        _h.Project.Git("config", "core.autocrlf", "false");
        Commit("Cria o serviço de pedidos");

        var runtime = new LoopbackAiRuntime();
        try
        {
            var runner = new RecordingRunner(new SystemProcessRunner());
            var store = new FileKnowledgeRefreshStore(_h.DataDir);
            var service = new KnowledgeRefreshService(_h.Workspace, new KnowledgeFeed(new TestFilesFactory()), runtime, runtime, store, _h.DataDir, _h.Clock, store,
                new GitTrackedReader(runner), new GitHistoryReader(runner));

            await service.RefreshAsync(_h.ProjectId, CancellationToken.None);
            Assert.Single(runner.Logs);

            _h.Project.Write(OrderFile, OrderCode + "// frete por região\n");
            Commit("Cobra o frete por região", "O checkout cobrava o valor errado para o Norte.",
                $"Co-authored-by: Beltrano <beltrano@example.com>\nSigned-off-by: {author} <{authorMail}>");
            runner.Logs.Clear();
            await service.RefreshAsync(_h.ProjectId, CancellationToken.None);

            var first = _h.Project.GitOutput("rev-list", "--max-parents=0", "HEAD");
            var head = _h.Project.GitOutput("rev-parse", "HEAD");
            var log = Assert.Single(runner.Logs);
            Assert.Contains($"{first}..{head}", log);

            runner.Logs.Clear();
            await service.RefreshAsync(_h.ProjectId, CancellationToken.None);
            Assert.Empty(runner.Logs);

            var package = await Focused(ContextIntents.Development, OrderFile, runtime);

            var history = History(package);
            Assert.Equal(2, history.Count(item => item.Source == "git"));
            Assert.Contains(history, item => item.Text.Contains("Cobra o frete por região") && item.Text.Contains("O checkout cobrava o valor errado para o Norte"));
            Assert.Contains(history, item => item.Text.Contains("Cria o serviço de pedidos"));
            Assert.DoesNotContain(package.Limitations, limitation => limitation.Contains("histórico não registra"));

            var everything = string.Join('\n', package.Items.Select(item => item.Text));
            var indexFile = Path.Combine(_h.DataDir, "projects", _h.ProjectId, "knowledge", "index.sqlite");
            var raw = Encoding.UTF8.GetString(File.ReadAllBytes(indexFile));
            foreach (var personal in new[] { "Fulano", "Beltrano", "example.com" })
            {
                Assert.DoesNotContain(personal, everything);
                Assert.DoesNotContain(personal, raw);
            }
        }
        finally
        {
            await runtime.ShutdownAsync();
        }
    }
}
