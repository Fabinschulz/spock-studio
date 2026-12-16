using Mariliz.Application.Engineering;
using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// RW-10: o índice do projeto leu qual commit? Comparado com a base da tarefa, sobre repositórios git de verdade. Nada aqui reindexa:
// o que se prova é que o aviso aparece quando o índice é de outro commit ou de outro repositório, e que o agente é avisado no pedido.
public sealed class RepositoryIndexFreshnessTests : IDisposable
{
    private readonly RepositoryRig _rig = new();

    public void Dispose() => _rig.Dispose();

    // O registro só vale com o índice ao lado (o repositório de varreduras ignora o que não tem o arquivo do índice).
    private void IndexRead(string? head)
    {
        var folder = Path.Combine(_rig.Project.DataDir, "projects", _rig.ProjectId, "knowledge");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "index.sqlite"), []);
        _rig.Scans.WriteScan(_rig.ProjectId, new KnowledgeScan("regras", "digest", DateTimeOffset.UtcNow, head, [], new Dictionary<string, string>(), []));
    }

    private static PreparedWorkspace Ready(PreparationOutcome outcome)
    {
        Assert.True(outcome.State == PreparationStates.Ready, $"{outcome.State}: {outcome.Code} {outcome.Message}");
        return outcome.Workspace!;
    }

    private static string BriefOf(PreparedWorkspace workspace) => File.ReadAllText(workspace.BriefPath);

    [Fact]
    public async Task Indice_que_leu_o_commit_da_base_esta_atual_e_nao_polui_o_pedido()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        IndexRead(_rig.Project.GitOutput("rev-parse", "origin/develop"));

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal(IndexStates.Current, workspace.Index!.State);
        Assert.Empty(workspace.Warnings);
        Assert.DoesNotContain("Índice do Spock", BriefOf(workspace));
    }

    [Fact]
    public async Task Indice_atras_da_base_diz_quantos_commits_e_avisa_o_agente_no_pedido()
    {
        var bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        IndexRead(_rig.Project.GitOutput("rev-parse", "origin/develop"));
        _rig.Lab.Advance(bare, "develop", "a.txt", "um\n");
        _rig.Lab.Advance(bare, "develop", "b.txt", "dois\n");

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal(IndexStates.Behind, workspace.Index!.State);
        Assert.Equal(2, workspace.Index.CommitsBehind);
        Assert.Contains(workspace.Warnings, warning => warning.Contains("2 commits atrás"));
        Assert.Contains("Índice do Spock: O índice está 2 commits atrás da base", BriefOf(workspace));
    }

    [Fact]
    public async Task Indice_de_outro_repositorio_nao_e_usado_como_se_fosse_deste()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        IndexRead(new string('a', 40));

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal(IndexStates.Unrelated, workspace.Index!.State);
        Assert.Contains(workspace.Warnings, warning => warning.Contains("Não use o contexto dele"));
        Assert.Contains("Não use o contexto dele", BriefOf(workspace));
    }

    [Fact]
    public async Task Indice_que_leu_uma_branch_adiante_da_base_e_avisado_como_adiantado()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop", "feature");
        _rig.Authorize();
        _rig.Lab.Run(_rig.Project.Root, "checkout", "-q", "feature");
        _rig.Lab.Commit(_rig.Project.Root, "f.txt", "so na feature\n", "feature");
        IndexRead(_rig.Project.GitOutput("rev-parse", "HEAD"));
        _rig.Lab.Run(_rig.Project.Root, "checkout", "-q", "develop");

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal(IndexStates.Ahead, workspace.Index!.State);
        Assert.Single(workspace.Warnings);
    }

    [Fact]
    public async Task Sem_registro_do_commit_o_estado_e_desconhecido_sem_aviso()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal(IndexStates.Unknown, workspace.Index!.State);
        Assert.Empty(workspace.Warnings);
    }

    [Theory]
    [InlineData("--upload-pack=calc")]
    [InlineData("HEAD")]
    [InlineData("abc123")]
    public async Task Valor_do_registro_que_nao_e_um_commit_nunca_chega_ao_git(string value)
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        IndexRead(value);

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal(IndexStates.Unknown, workspace.Index!.State);
        // "HEAD" aparece em outras leituras do preparo; o que não pode é o valor do registro entrar nas perguntas sobre o índice.
        Assert.DoesNotContain(_rig.Runner.Calls, spec => (spec.Arguments.Contains("cat-file") || spec.Arguments.Contains("merge-base") || spec.Arguments.Contains("rev-list"))
            && spec.Arguments.Any(argument => argument.Contains(value)));
    }

    [Fact]
    public async Task O_passo_do_indice_aparece_nos_passos_do_preparo()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        IndexRead(_rig.Project.GitOutput("rev-parse", "origin/develop"));

        var outcome = await _rig.PrepareAsync();

        var step = Assert.Single(outcome.Steps, step => step.Id == "index");
        Assert.Equal(StepStatuses.Done, step.Status);
    }

    [Fact]
    public async Task O_boot_compara_o_commit_aberto_do_projeto_com_o_do_indice()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        var read = _rig.Project.GitOutput("rev-parse", "HEAD");
        IndexRead(read);
        var check = RepositoryServices.CreateIndexCheck(_rig.Workspace, _rig.Runner, new LocalFileSystem(), _rig.Project.DataDir, _rig.Scans);

        Assert.Equal(IndexStates.Current, (await check.CheckAsync(_rig.ProjectId, CancellationToken.None)).State);

        _rig.Lab.Commit(_rig.Project.Root, "novo.txt", "mais um\n", "mais um");
        var behind = await check.CheckAsync(_rig.ProjectId, CancellationToken.None);
        Assert.Equal(IndexStates.Behind, behind.State);
        Assert.Equal(1, behind.CommitsBehind);
    }
}
