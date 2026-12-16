using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.TaskEnvironments;

namespace Mariliz.Application.Tests;

// O nome da branch da tarefa segue o padrão do time (spock/tipo/CHAVE-N-slug) e o prefixo spock/ continua sendo a prova de que
// o Spock a pediu. E só se apaga, no descarte, a branch que o Spock criou.
public sealed class BranchNamingTests : IDisposable
{
    private readonly RepositoryRig _rig = new();
    private readonly string _id;

    public BranchNamingTests()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _id = _rig.Authorize();
    }

    public void Dispose() => _rig.Dispose();

    [Theory]
    [InlineData("spock/feat/ABC-123-adicionar-filtro")]
    [InlineData("spock/fix/ABC-1-corrigir-timeout")]
    [InlineData("spock/docs/abc-9-contrato")]
    [InlineData("spock/ABC-123-sem-tipo")]
    [InlineData("spock/app-1-tarefa")]
    [InlineData("spock/x")]
    public void Nome_no_padrao_do_time_com_o_prefixo_do_spock_e_aceito(string branch) => Assert.True(TaskEnvironmentService.IsTaskBranch(branch));

    [Theory]
    [InlineData("feat/ABC-123-sem-o-prefixo")]
    [InlineData("main")]
    [InlineData("spock/")]
    [InlineData("spock/feat/")]
    [InlineData("spock/feature/ABC-1-tipo-fora-da-lista")]
    [InlineData("spock/feat/ABC-1/barra-a-mais")]
    [InlineData("spock/feat/ABC 1 com espaço")]
    [InlineData("spock/feat/ABC-1..x")]
    [InlineData("spock/feat/ABC-1.lock")]
    [InlineData("spock/feat/-comeca-com-hifen")]
    [InlineData("SPOCK/feat/ABC-1-x")]
    [InlineData(null)]
    public void Nome_sem_o_prefixo_ou_fora_do_formato_e_recusado(string? branch) => Assert.False(TaskEnvironmentService.IsTaskBranch(branch));

    [Fact]
    public void A_pasta_do_ambiente_nao_ganha_barra_nem_maiuscula_e_cada_nome_tem_a_sua()
    {
        var feat = TaskEnvironmentService.EnvironmentFolder("D", "p1", "spock/feat/ABC-123-adicionar-filtro");
        var fix = TaskEnvironmentService.EnvironmentFolder("D", "p1", "spock/fix/ABC-123-adicionar-filtro");
        var legacy = TaskEnvironmentService.EnvironmentFolder("D", "p1", "spock/app-1-tarefa");

        Assert.Equal("abc-123-adicionar-fi", Path.GetFileName(feat)[..^7]);
        Assert.NotEqual(feat, fix);
        Assert.DoesNotContain('/', Path.GetFileName(feat));
        // As pastas dos ambientes criados antes da mudança continuam as mesmas.
        Assert.Equal("app-1-tarefa", Path.GetFileName(legacy)[..^7]);
    }

    private async Task<(string Worktree, TaskEnvironmentRecord Record)> PrepareAsync(string branch)
    {
        var outcome = await _rig.PrepareAsync(branch);
        Assert.Equal(PreparationStates.Ready, outcome.State);
        var worktree = outcome.Workspace!.WorkingDirectory;
        return (worktree, TaskEnvironmentService.ReadRecord(new Mariliz.Infrastructure.LocalFileSystem(), Path.Combine(Directory.GetParent(worktree)!.FullName, "environment.json"))!);
    }

    [Fact]
    public async Task Branch_criada_pelo_spock_e_marcada_e_apagada_no_descarte()
    {
        const string Branch = "spock/fix/ABC-1-corrigir-timeout";
        var (worktree, record) = await PrepareAsync(Branch);

        Assert.True(record.BranchCreated);
        Assert.Equal(Branch, _rig.Lab.Run(worktree, "rev-parse", "--abbrev-ref", "HEAD"));

        var result = await _rig.Services.Lifecycle.DiscardAsync(_id, Branch, CancellationToken.None);

        Assert.True(result.Discarded);
        Assert.Equal("", _rig.Lab.Run(_rig.Project.Root, "branch", "--list", Branch));
    }

    [Fact]
    public async Task Branch_que_a_pessoa_ja_tinha_e_reaproveitada_e_continua_depois_do_descarte()
    {
        const string Branch = "spock/feat/ABC-2-ja-existia";
        _rig.Lab.Run(_rig.Project.Root, "branch", Branch, "develop");
        var (_, record) = await PrepareAsync(Branch);

        Assert.False(record.BranchCreated);

        var result = await _rig.Services.Lifecycle.DiscardAsync(_id, Branch, CancellationToken.None);

        Assert.True(result.Discarded);
        Assert.Equal(Branch, _rig.Lab.Run(_rig.Project.Root, "branch", "--list", Branch).TrimStart('*', ' ', '+'));
    }

    [Fact]
    public async Task Ambiente_de_antes_da_marca_com_prefixo_spock_ainda_apaga_a_branch()
    {
        const string Branch = "spock/app-3-antigo";
        var (worktree, record) = await PrepareAsync(Branch);
        // O registro antigo não tem o campo.
        var path = Path.Combine(Directory.GetParent(worktree)!.FullName, "environment.json");
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(record with { BranchCreated = null }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));

        await _rig.Services.Lifecycle.DiscardAsync(_id, Branch, CancellationToken.None);

        Assert.Equal("", _rig.Lab.Run(_rig.Project.Root, "branch", "--list", Branch));
    }

    [Fact]
    public async Task A_branch_de_outra_tarefa_nunca_e_a_base_da_tarefa_nova()
    {
        await PrepareAsync("spock/feat/ABC-4-primeira");

        var outcome = await _rig.PrepareAsync("spock/feat/ABC-5-segunda");

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Equal("develop", outcome.Workspace!.BaseBranch);
    }
}
