using Mariliz.Application.Audit;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// QR-SCP-001 avisa que alguém mexeu num arquivo do Harness fora do plano. Logo depois de o Spock aplicar o Harness todos os
// arquivos dele são "alterações locais", e apontar cada um treina o time a ignorar o achado: só o que diverge do lock vale.
public sealed class HarnessReviewScopeTests : IDisposable
{
    private const string Rule = ".claude/rules/spock-general.md";
    private const string RepoRule = ".claude/rules/spock-repo.md";
    private const string Verifier = ".claude/agents/spock-verifier.md";

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly TestFilesFactory _files = new();
    private readonly Journey _journey;
    private readonly CodeReviewService _service;

    public HarnessReviewScopeTests()
    {
        SpecificationFixture.Install(_project);
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        _journey = new Journey(_project);
        var workspace = new Mariliz.Application.Workspace.WorkspaceAuthorizer(new LocalWorkspaceFileSystem());
        workspace.Authorize(_project.Root);
        _service = new CodeReviewService(workspace, new GitChangeReader(new SystemProcessRunner(), _files), new FileReviewStore(_project.DataDir), new SystemClock(), _files, new MemoryAudit());
    }

    public void Dispose() => _project.Dispose();

    private async Task ApplyHarnessAsync()
    {
        var result = await _journey.ApplyAsync(await _journey.PlanAsync());
        Assert.Equal("completed", result["outcome"]!.GetValue<string>());
    }

    private async Task<string[]> ScopeFindingsAsync()
    {
        var review = await _service.ReviewWorkingTreeAsync(_journey.ProjectId, CancellationToken.None);
        return [.. review.Findings.Where(finding => finding.RuleId == ReviewRules.HarnessFileChanged).Select(finding => finding.Path).Order(StringComparer.Ordinal)];
    }

    private void EditLock(Action<ManagedLockFile> edit)
    {
        var lockFile = ManagedLockFile.Read(_files.Open(_project.Root))!;
        edit(lockFile);
        _project.Write("spock.lock", lockFile.ToYaml());
    }

    [Fact]
    public async Task Harness_recem_aplicado_e_intacto_nao_gera_achado()
    {
        await ApplyHarnessAsync();

        // A premissa: os arquivos do Harness estão mesmo entre as alterações locais.
        var review = await _service.ReviewWorkingTreeAsync(_journey.ProjectId, CancellationToken.None);
        Assert.Contains(review.Files, file => file.Path == Verifier);
        Assert.Contains(review.Files, file => file.Path == "spock.lock");
        Assert.DoesNotContain(review.Findings, finding => finding.RuleId == ReviewRules.HarnessFileChanged);
    }

    [Fact]
    public async Task Arquivo_editado_depois_de_aplicado_gera_achado_so_dele()
    {
        await ApplyHarnessAsync();
        _project.Write(Rule, _project.Read(Rule)! + "\nRegra acrescentada à mão.\n");

        Assert.Equal([Rule], await ScopeFindingsAsync());
    }

    [Fact]
    public async Task Arquivo_apagado_depois_de_aplicado_gera_achado()
    {
        await ApplyHarnessAsync();
        // Só um arquivo que o git já conhece aparece como apagado.
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "harness");
        File.Delete(Path.Combine(_project.Root, Rule.Replace('/', Path.DirectorySeparatorChar)));

        Assert.Contains(Rule, await ScopeFindingsAsync());
    }

    [Fact]
    public async Task Arquivo_do_harness_que_o_lock_nao_registra_gera_achado_porque_nao_ha_com_o_que_comparar()
    {
        await ApplyHarnessAsync();
        EditLock(lockFile => lockFile.ManagedFiles.RemoveAll(entry => entry.Path == RepoRule));

        Assert.Equal([RepoRule], await ScopeFindingsAsync());
    }

    [Fact]
    public async Task Sem_lock_legivel_todo_arquivo_do_harness_e_apontado()
    {
        await ApplyHarnessAsync();
        _project.Write("spock.lock", "isto: [não é um lock");

        var findings = await ScopeFindingsAsync();

        Assert.Contains(Verifier, findings);
        Assert.Contains("spock.lock", findings);
    }

    [Fact]
    public async Task Lock_com_hash_trocado_a_mao_aponta_o_arquivo_que_deixou_de_bater()
    {
        await ApplyHarnessAsync();
        EditLock(lockFile => lockFile.ManagedFiles.First(entry => entry.Path == Verifier).Sha256 = new string('0', 64));

        Assert.Equal([Verifier], await ScopeFindingsAsync());
    }

    [Fact]
    public async Task Declaracao_editada_a_mao_nao_gera_achado_porque_e_o_arquivo_feito_para_isso()
    {
        await ApplyHarnessAsync();
        _project.Write("spock.yaml", _project.Read("spock.yaml")! + "\n# ajuste da equipe\n");

        Assert.Empty(await ScopeFindingsAsync());
    }

    [Fact]
    public async Task Revisao_de_commit_nao_compara_com_a_pasta_de_trabalho_e_continua_apontando()
    {
        await ApplyHarnessAsync();
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "harness");

        var review = await _service.ReviewCommitAsync(_journey.ProjectId, "HEAD", ReviewOptions.Default, CancellationToken.None);

        Assert.Contains(review.Findings, finding => finding.RuleId == ReviewRules.HarnessFileChanged && finding.Path == Verifier);
    }
}
