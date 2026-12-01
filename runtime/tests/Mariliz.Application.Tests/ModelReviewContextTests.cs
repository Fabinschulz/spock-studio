using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

/// <summary>O contexto que o modelo recebe na revisão: o arquivo ao redor da alteração, e o cenário que cada achado precisa trazer.</summary>
public class ModelReviewPayloadTests
{
    private static readonly string FakeToken = "ghp_" + new string('k', 36);

    private static ChangeSet Changes(string patch) =>
        new(ReviewModes.WorkingTree, null, null, null, null, UnifiedDiffParser.Parse(patch.Replace("\r\n", "\n")), [], 0, false, [], "git");

    // Um arquivo de 60 linhas ("linha 1" a "linha 60") em que só a linha 30 foi trocada.
    private static string OneLineChange(string file = "src/a.cs") =>
        $"diff --git a/{file} b/{file}\n--- a/{file}\n+++ b/{file}\n@@ -29,3 +29,3 @@\n linha 29\n-velha\n+linha 30 NOVA\n linha 31\n";

    private static string File60(string file = "src/a.cs") =>
        string.Join('\n', Enumerable.Range(1, 60).Select(number => number == 30 ? "linha 30 NOVA" : $"linha {number}"));

    [Fact]
    public void Sem_o_texto_do_arquivo_o_payload_e_so_o_diff_como_sempre()
    {
        var payload = ModelReviewer.Payload(Changes(OneLineChange()), null);

        Assert.Contains("L30 + linha 30 NOVA", payload, StringComparison.Ordinal);
        Assert.Contains("L29   linha 29", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("L10", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("trechos do arquivo", payload, StringComparison.Ordinal);
    }

    [Fact]
    public void Com_o_texto_do_arquivo_o_modelo_ve_a_janela_ao_redor_da_alteracao_com_a_linha_adicionada_marcada()
    {
        var contents = new Dictionary<string, string> { ["src/a.cs"] = File60() };

        var payload = ModelReviewer.Payload(Changes(OneLineChange()), contents);

        Assert.Contains("### src/a.cs (trechos do arquivo ao redor da alteração)", payload, StringComparison.Ordinal);
        Assert.Contains("L30 + linha 30 NOVA", payload, StringComparison.Ordinal);
        // A janela vai de 15 a 45 (raio de 14 em volta do trecho 29 a 31); fora dela o arquivo não aparece.
        Assert.Contains("L15   linha 15", payload, StringComparison.Ordinal);
        Assert.Contains("L45   linha 45", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("L14 ", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("L46 ", payload, StringComparison.Ordinal);
        // Só a linha trocada leva "+"; o resto da janela é contexto.
        Assert.Equal(1, payload.Split('\n').Count(line => line.StartsWith("L", StringComparison.Ordinal) && line.Contains(" + ", StringComparison.Ordinal)));
    }

    [Fact]
    public void Trechos_que_se_tocam_viram_uma_janela_so_e_os_distantes_ficam_separados()
    {
        const string patch = "diff --git a/src/a.cs b/src/a.cs\n--- a/src/a.cs\n+++ b/src/a.cs\n@@ -10,1 +10,1 @@\n-x\n+linha 10 NOVA\n@@ -20,1 +20,1 @@\n-y\n+linha 20 NOVA\n@@ -90,1 +90,1 @@\n-z\n+linha 90 NOVA\n";
        var lines = Enumerable.Range(1, 120).Select(number => number is 10 or 20 or 90 ? $"linha {number} NOVA" : $"linha {number}");
        var contents = new Dictionary<string, string> { ["src/a.cs"] = string.Join('\n', lines) };

        var payload = ModelReviewer.Payload(Changes(patch), contents);

        // 10 e 20 estão a 10 linhas uma da outra: janela única de 1 a 34 (sem "..." entre elas). O 90 fica numa janela à parte.
        var text = payload.Split('\n').ToList();
        Assert.Contains("L1   linha 1", text);
        Assert.Contains("L34   linha 34", text);
        Assert.DoesNotContain("L40   linha 40", text);
        Assert.Contains("L76   linha 76", text);
        Assert.Contains("L104   linha 104", text);
        Assert.Equal(2, text.Count(line => line == "..."));
    }

    [Fact]
    public void O_contexto_passa_pela_redacao_de_segredo_como_o_diff()
    {
        var content = string.Join('\n', Enumerable.Range(1, 40).Select(number => number == 25 ? $"token = \"{FakeToken}\"" : number == 30 ? "linha 30 NOVA" : $"linha {number}"));

        var payload = ModelReviewer.Payload(Changes(OneLineChange()), new Dictionary<string, string> { ["src/a.cs"] = content });

        Assert.Contains("L25", payload, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeToken, payload, StringComparison.Ordinal);
    }

    [Fact]
    public void Arquivo_que_guarda_credencial_nunca_manda_mais_do_que_o_diff()
    {
        var contents = new Dictionary<string, string> { [".env"] = File60() };

        var payload = ModelReviewer.Payload(Changes(OneLineChange(".env")), contents);

        Assert.DoesNotContain("trechos do arquivo", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("L15", payload, StringComparison.Ordinal);
    }

    [Fact]
    public void Arquivo_enorme_e_cortado_no_teto_do_arquivo_sem_passar_do_teto_total()
    {
        var content = string.Join('\n', Enumerable.Range(1, 5000).Select(number => number == 2500 ? "linha 2500 NOVA" : new string('x', 80) + number));
        const string patch = "diff --git a/src/a.cs b/src/a.cs\n--- a/src/a.cs\n+++ b/src/a.cs\n@@ -2500,1 +2500,1 @@\n-x\n+linha 2500 NOVA\n";

        var payload = ModelReviewer.Payload(Changes(patch), new Dictionary<string, string> { ["src/a.cs"] = content });

        Assert.True(payload.Length <= ModelReviewer.MaxContextFileChars + 200);
        Assert.Contains("L2500 + linha 2500 NOVA", payload, StringComparison.Ordinal);
    }
}

public class ModelReviewParsingTests
{
    [Fact]
    public async Task Texto_com_chaves_antes_do_json_nao_derruba_a_resposta()
    {
        var chat = new ScriptedIntentChat
        {
            Reply = _ => "Veja o exemplo `if (x) { y(); }` e a resposta:\n{\"findings\":[]}\nFim {sem fechar"
        };
        var gateway = new ModelGateway(new FakeModelSettings(true), new UnusedModelTransport(), chat: chat);
        var changes = new ChangeSet(ReviewModes.WorkingTree, null, null, null, null,
            UnifiedDiffParser.Parse("diff --git a/a.cs b/a.cs\n--- a/a.cs\n+++ b/a.cs\n@@ -1,1 +1,1 @@\n-x\n+linha nova\n"), [], 0, false, [], "git");

        var outcome = await new ModelReviewer(gateway).ReviewAsync(changes, CancellationToken.None);

        Assert.Equal(ModelRunStates.Used, outcome.Run.State);
        Assert.Empty(outcome.Findings);
    }

    [Fact]
    public async Task Chave_a_mais_depois_de_trecho_de_codigo_e_reparada_e_o_achado_vale_se_tiver_evidencia()
    {
        // Resposta real de um modelo: o trecho citado tem chaves e o objeto do achado fecha com "}}" em vez de "}".
        var reply = "{\"findings\":[{\"file\":\"src/a.ts\",\"line\":2,\"category\":\"bug\",\"severity\":\"medium\",\"title\":\"Retorno ignora o estado\",\"explanation\":\"O retorno devolve so o desenho.\",\"trigger\":\"quando a leitura falha o estado antigo continua\",\"excerpt\":\"return { design };\"}},{\"file\":\"src/a.ts\",\"line\":99,\"category\":\"bug\",\"severity\":\"low\",\"title\":\"Linha que nao existe\",\"explanation\":\"x\",\"trigger\":\"nenhum cenario real aqui\",\"excerpt\":\"return { ...EMPTY };\"}}]}";
        var chat = new ScriptedIntentChat { Reply = _ => reply };
        var gateway = new ModelGateway(new FakeModelSettings(true), new UnusedModelTransport(), chat: chat);
        var changes = new ChangeSet(ReviewModes.WorkingTree, null, null, null, null,
            UnifiedDiffParser.Parse("diff --git a/src/a.ts b/src/a.ts\n--- a/src/a.ts\n+++ b/src/a.ts\n@@ -1,2 +1,2 @@\n context\n-old\n+  return { design };\n"), [], 0, false, [], "git");

        var outcome = await new ModelReviewer(gateway).ReviewAsync(changes, CancellationToken.None);

        Assert.Equal(ModelRunStates.Used, outcome.Run.State);
        Assert.Equal((1, 1), (outcome.Findings.Count, outcome.Run.Discarded));
        Assert.Equal(2, outcome.Findings[0].Line);
    }

    [Fact]
    public async Task Resposta_sem_nenhum_json_com_o_contrato_continua_fora_do_contrato()
    {
        var chat = new ScriptedIntentChat { Reply = _ => "Não encontrei nada. {\"outra\":1}" };
        var gateway = new ModelGateway(new FakeModelSettings(true), new UnusedModelTransport(), chat: chat);
        var changes = new ChangeSet(ReviewModes.WorkingTree, null, null, null, null,
            UnifiedDiffParser.Parse("diff --git a/a.cs b/a.cs\n--- a/a.cs\n+++ b/a.cs\n@@ -1,1 +1,1 @@\n-x\n+linha nova\n"), [], 0, false, [], "git");

        var outcome = await new ModelReviewer(gateway).ReviewAsync(changes, CancellationToken.None);

        Assert.Equal((ModelRunStates.Failed, "MODEL_OUTPUT_INVALID"), (outcome.Run.State, outcome.Run.FailureCode));
    }
}

public sealed class ModelReviewContextTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly ScriptedIntentChat _chat = new();
    private readonly LocalEngine _engine;
    private readonly string _projectId;

    public ModelReviewContextTests()
    {
        _engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _project.Write("README.md", "# x\n");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        _projectId = _engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
    }

    public void Dispose() => _project.Dispose();

    private CodeReviewService Service()
    {
        var files = new TestFilesFactory();
        var gateway = new ModelGateway(new FakeModelSettings(true), new UnusedModelTransport(), chat: _chat);
        return new CodeReviewService(_engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), new FileReviewStore(_project.DataDir),
            new FakeClock(), files, new MemoryAudit(), modelReviewer: new ModelReviewer(gateway));
    }

    private static string Reply(string trigger = "total de 50 sai por 45") =>
        "{\"findings\":[{\"file\":\"src/a.js\",\"line\":30,\"category\":\"bug\",\"severity\":\"high\",\"title\":\"Desconto fixo\",\"explanation\":\"Aplica o desconto sempre.\"" +
        (trigger.Length == 0 ? "" : $",\"trigger\":\"{trigger}\"") + ",\"excerpt\":\"const total30 = 0.9;\"}]}";

    private string UserMessage() => _chat.Seen[^1].Messages.Single(message => message.Role == "user").Content;

    // 40 linhas "const totalN = N;"; a linha 30 vira "const total30 = 0.9;".
    private void WriteBase() => _project.Write("src/a.js", string.Join('\n', Enumerable.Range(1, 40).Select(number => $"const total{number} = {number};")) + "\n");

    private void WriteChanged(string marker = "0.9") => _project.Write("src/a.js", string.Join('\n', Enumerable.Range(1, 40).Select(number => number == 30 ? $"const total30 = {marker};" : $"const total{number} = {number};")) + "\n");

    private void CommitAll(string message)
    {
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", message);
    }

    [Fact]
    public async Task Na_revisao_das_alteracoes_locais_o_modelo_recebe_o_arquivo_ao_redor_da_alteracao()
    {
        WriteBase();
        CommitAll("base");
        WriteChanged();
        _chat.Reply = _ => Reply();

        await Service().ReviewWorkingTreeAsync(_projectId, new ReviewOptions(UseModel: true), CancellationToken.None);

        var message = UserMessage();
        Assert.Contains("trechos do arquivo ao redor da alteração", message, StringComparison.Ordinal);
        Assert.Contains("L30 + const total30 = 0.9;", message, StringComparison.Ordinal);
        // Fora das 3 linhas do diff, mas dentro da janela.
        Assert.Contains("L20   const total20 = 20;", message, StringComparison.Ordinal);
        Assert.Contains("L40   const total40 = 40;", message, StringComparison.Ordinal);
        Assert.DoesNotContain("L10 ", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Na_revisao_de_um_commit_o_contexto_e_o_do_commit_e_nao_o_da_pasta_de_trabalho()
    {
        WriteBase();
        CommitAll("base");
        WriteChanged();
        CommitAll("troca");
        // Depois do commit, a pasta de trabalho muda de novo: o contexto tem de seguir o commit revisado.
        WriteChanged("outro valor depois");
        _chat.Reply = _ => Reply();

        await Service().ReviewCommitAsync(_projectId, "HEAD", new ReviewOptions(UseModel: true), CancellationToken.None);

        var message = UserMessage();
        Assert.Contains("L30 + const total30 = 0.9;", message, StringComparison.Ordinal);
        Assert.DoesNotContain("outro valor depois", message, StringComparison.Ordinal);
        Assert.Contains("L22   const total22 = 22;", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_achado_traz_o_cenario_na_explicacao()
    {
        WriteBase();
        CommitAll("base");
        WriteChanged();
        _chat.Reply = _ => Reply("total de 50 sai por 45, deveria sair por 50");

        var review = await Service().ReviewWorkingTreeAsync(_projectId, new ReviewOptions(UseModel: true), CancellationToken.None);

        var finding = Assert.Single(review.Findings, item => item.Source == "model");
        Assert.Contains("Aplica o desconto sempre. Quando falha: total de 50 sai por 45, deveria sair por 50", finding.ActualBehavior, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("talvez")]
    public async Task Achado_sem_cenario_concreto_e_descartado_e_contado(string trigger)
    {
        WriteBase();
        CommitAll("base");
        WriteChanged();
        _chat.Reply = _ => Reply(trigger);

        var review = await Service().ReviewWorkingTreeAsync(_projectId, new ReviewOptions(UseModel: true), CancellationToken.None);

        Assert.DoesNotContain(review.Findings, item => item.Source == "model");
        var run = Assert.Single(review.ModelRuns!);
        Assert.Equal((0, 1), (run.Accepted, run.Discarded));
    }

    [Fact]
    public async Task Ler_um_arquivo_num_commit_recusa_hash_curto_e_caminho_fora_do_projeto()
    {
        WriteBase();
        CommitAll("base");
        var hash = _project.GitOutput("rev-parse", "HEAD");
        var reader = new GitChangeReader(new SystemProcessRunner(), new TestFilesFactory());

        Assert.Contains("const total1 = 1;", await reader.ReadFileAtAsync(_project.Root, hash, "src/a.js", CancellationToken.None), StringComparison.Ordinal);
        Assert.Null(await reader.ReadFileAtAsync(_project.Root, hash[..10], "src/a.js", CancellationToken.None));
        Assert.Null(await reader.ReadFileAtAsync(_project.Root, hash, "../fora.txt", CancellationToken.None));
        Assert.Null(await reader.ReadFileAtAsync(_project.Root, hash, "src/nao-existe.js", CancellationToken.None));
        Assert.Null(await reader.ReadFileAtAsync(_project.Root, "--output=x" + new string('a', 30), "src/a.js", CancellationToken.None));
    }
}
