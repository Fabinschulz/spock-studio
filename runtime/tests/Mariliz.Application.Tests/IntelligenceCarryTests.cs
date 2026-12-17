using Mariliz.Application.Intelligence;
using Mariliz.Application.Repositories;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// A inteligência que o Spock preparou na pasta do projeto (Harness, regras, MCP) tem de chegar à branch da tarefa, num commit à parte,
// sem segredo, sem caminho da máquina e sem pisar em edição manual. Git de verdade; o comando "spock" é o único dublê.
public sealed class IntelligenceCarryTests : IDisposable
{
    private readonly RepositoryRig _rig = new();

    public void Dispose() => _rig.Dispose();

    private static string Git(RepositoryRig rig, string directory, params string[] args) => rig.Lab.Run(directory, args);

    private Journey Harness() => new(_rig.Project, async (spec, ct) =>
        spec.Executable == "spock" ? new Mariliz.Application.Ports.ProcessResult(0, "0.1.0\n", "", false, false) : await Journey.FakeInstaller(_rig.Project)(spec, ct));

    // Um projeto git com a base em develop e o Harness aplicado de verdade (Configurar), sem commit: o que a pessoa tem no dia a dia.
    private async Task ApplyRealHarnessAsync()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Project.Write("src/App.cs", "class App {}\n");
        Git(_rig, _rig.Project.Root, "add", "-A");
        Git(_rig, _rig.Project.Root, "commit", "-q", "-m", "app");
        Git(_rig, _rig.Project.Root, "push", "-q", "origin", "develop");
        var journey = Harness();
        await journey.ApplyAsync(await journey.PlanAsync());
        _rig.Authorize();
    }

    private static PreparedWorkspace Ready(PreparationOutcome outcome)
    {
        Assert.True(outcome.State == PreparationStates.Ready, $"{outcome.State}: {outcome.Code} {outcome.Message}");
        return outcome.Workspace!;
    }

    private string TaskFile(PreparedWorkspace workspace, string relative) => Path.Combine(workspace.WorkingDirectory, relative.Replace('/', Path.DirectorySeparatorChar));

    [Fact]
    public async Task Primeiro_uso_leva_a_inteligencia_para_a_branch_num_commit_so_dela()
    {
        await ApplyRealHarnessAsync();
        var before = _rig.Project.Fingerprint();

        var outcome = await _rig.PrepareAsync();
        var workspace = Ready(outcome);
        var carry = workspace.Intelligence!;

        Assert.Equal(CarryStates.Carried, carry.State);
        Assert.NotNull(carry.Commit);
        Assert.True(carry.Counts.Created > 0);
        Assert.True(File.Exists(TaskFile(workspace, "spock.yaml")));
        Assert.True(File.Exists(TaskFile(workspace, "spock.lock")));
        Assert.True(File.Exists(TaskFile(workspace, ".mcp.json")));
        Assert.Contains(outcome.Steps, step => step.Id == "intelligence" && step.Status == StepStatuses.Done);

        var log = Git(_rig, workspace.WorkingDirectory, "log", "--format=%s", "develop..HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var only = Assert.Single(log);
        Assert.StartsWith("chore(spock):", only);
        var files = Git(_rig, workspace.WorkingDirectory, "show", "--name-only", "--format=", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.DoesNotContain(files, file => file.StartsWith("src/", StringComparison.Ordinal));
        Assert.Empty(Git(_rig, workspace.WorkingDirectory, "status", "--porcelain"));

        Assert.Equal(before, _rig.Project.Fingerprint());
        Assert.Contains("Inteligência do projeto", File.ReadAllText(workspace.BriefPath));
    }

    [Fact]
    public async Task O_mcp_levado_e_portavel_so_referencia_o_comando_spock_e_nenhum_caminho_da_maquina()
    {
        await ApplyRealHarnessAsync();

        var workspace = Ready(await _rig.PrepareAsync());
        var mcp = File.ReadAllText(TaskFile(workspace, ".mcp.json"));

        Assert.Contains("\"command\": \"spock\"", mcp.Replace("\":\"", "\": \""));
        Assert.DoesNotContain(_rig.Project.Root, mcp);
        Assert.DoesNotContain(_rig.Project.DataDir, mcp);
        Assert.DoesNotContain("token", mcp, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Segundo_uso_com_o_harness_ja_na_base_reaproveita_e_nao_cria_commit_artificial()
    {
        await ApplyRealHarnessAsync();
        Git(_rig, _rig.Project.Root, "add", "-A");
        Git(_rig, _rig.Project.Root, "commit", "-q", "-m", "harness");
        Git(_rig, _rig.Project.Root, "push", "-q", "origin", "develop");

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal(CarryStates.Reused, workspace.Intelligence!.State);
        Assert.Null(workspace.Intelligence.Commit);
        Assert.Equal(0, workspace.Intelligence.Counts.Created);
        Assert.Empty(Git(_rig, workspace.WorkingDirectory, "log", "--format=%s", "develop..HEAD"));
    }

    [Fact]
    public async Task Retomar_a_mesma_tarefa_nao_leva_nada_de_novo()
    {
        await ApplyRealHarnessAsync();

        var first = Ready(await _rig.PrepareAsync());
        var again = Ready(await _rig.PrepareAsync());

        Assert.Equal(first.WorkingDirectory, again.WorkingDirectory);
        var commits = Git(_rig, first.WorkingDirectory, "log", "--format=%s", "develop..HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Single(commits);
        Assert.Equal(CarryStates.Carried, again.Intelligence!.State);
    }

    [Fact]
    public async Task Sem_harness_aplicado_nao_ha_o_que_levar()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();

        var outcome = await _rig.PrepareAsync();
        var workspace = Ready(outcome);

        Assert.True(workspace.Intelligence is null || workspace.Intelligence.State == CarryStates.NotApplied);
        Assert.DoesNotContain(outcome.Steps, step => step.Id == "intelligence");
        Assert.Empty(Git(_rig, workspace.WorkingDirectory, "log", "--format=%s", "develop..HEAD"));
    }

    [Fact]
    public async Task A_persistencia_desligada_nao_grava_nada_na_tarefa()
    {
        await ApplyRealHarnessAsync();

        var workspace = Ready(await _rig.PrepareAsync(persistIntelligence: false));

        Assert.False(File.Exists(TaskFile(workspace, "spock.lock")));
        Assert.Null(workspace.Intelligence);
    }

    [Fact]
    public async Task Segredo_ou_caminho_da_maquina_num_arquivo_do_harness_nunca_vai_para_o_git()
    {
        await ApplyRealHarnessAsync();
        var settings = Path.Combine(_rig.Project.Root, ".claude", "rules");
        var anyRule = Directory.EnumerateFiles(settings, "*.md", SearchOption.AllDirectories).FirstOrDefault();
        Assert.NotNull(anyRule);
        // Uma edição à mão invalida a regra no projeto (não é mais conteúdo do Spock) e o segredo não pode sair dali.
        File.AppendAllText(anyRule, "\nchave: AKIAIOSFODNN7EXAMPLE em C:\\Users\\alguem\\segredo.txt\n");

        var workspace = Ready(await _rig.PrepareAsync());

        var relative = Path.GetRelativePath(_rig.Project.Root, anyRule).Replace('\\', '/');
        Assert.False(File.Exists(TaskFile(workspace, relative)));
        Assert.Contains(workspace.Intelligence!.Items, item => item.Path == relative && CarryActions.NeedsAttention(item.Action));
        var everything = Git(_rig, workspace.WorkingDirectory, "log", "-p", "develop..HEAD");
        Assert.DoesNotContain("AKIAIOSFODNN7EXAMPLE", everything);
        Assert.DoesNotContain("alguem", everything);
    }

    [Fact]
    public async Task O_estado_local_fica_fora_do_git_pelo_gitignore_gerenciado()
    {
        await ApplyRealHarnessAsync();

        var workspace = Ready(await _rig.PrepareAsync());
        var ignore = File.ReadAllText(TaskFile(workspace, ".gitignore"));

        Assert.Contains(".claude/settings.local.json", ignore);
        Assert.Contains("spock.local", ignore);
    }

    [Fact]
    public async Task O_texto_do_time_no_claude_md_da_base_e_preservado_e_so_o_bloco_do_spock_entra()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Lab.Commit(_rig.Project.Root, "CLAUDE.md", "# Regras do nosso time\n\nNunca use var.\n", "regras do time");
        Git(_rig, _rig.Project.Root, "push", "-q", "origin", "develop");
        var journey = Harness();
        await journey.ApplyAsync(await journey.PlanAsync());
        _rig.Authorize();

        var workspace = Ready(await _rig.PrepareAsync());

        var text = File.ReadAllText(TaskFile(workspace, "CLAUDE.md"));
        Assert.Contains("# Regras do nosso time", text);
        Assert.Contains("Nunca use var.", text);
        Assert.Contains("spock", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Arquivo_do_harness_editado_a_mao_no_projeto_nao_e_levado_como_se_fosse_do_spock()
    {
        await ApplyRealHarnessAsync();
        var sample = Directory.EnumerateFiles(Path.Combine(_rig.Project.Root, ".claude"), "*.md", SearchOption.AllDirectories).First();
        File.AppendAllText(sample, "\nedição manual\n");

        var workspace = Ready(await _rig.PrepareAsync());

        var relative = Path.GetRelativePath(_rig.Project.Root, sample).Replace('\\', '/');
        Assert.Contains(workspace.Intelligence!.Items, item => item.Path == relative && item.Action == CarryActions.Modified);
        Assert.False(File.Exists(TaskFile(workspace, relative)));
    }

    [Fact]
    public async Task Clone_novo_com_o_harness_versionado_e_reconhecido_sem_recriar_nada()
    {
        await ApplyRealHarnessAsync();
        Git(_rig, _rig.Project.Root, "add", "-A");
        Git(_rig, _rig.Project.Root, "commit", "-q", "-m", "harness");
        var bare = Git(_rig, _rig.Project.Root, "remote", "get-url", "origin");
        Git(_rig, _rig.Project.Root, "push", "-q", "origin", "develop");

        using var other = new RepositoryRig(project: new TempProject());
        Git(other, other.Lab.Folder, "clone", "-q", bare, other.Project.Root);
        other.Authorize();

        var harness = await other.Tasks.HarnessWithVersioningAsync(other.ProjectId, CancellationToken.None);
        var workspace = Ready(await other.PrepareAsync());

        Assert.Equal(HarnessVersioningStates.Versioned, harness.Versioning!.State);
        Assert.Equal(IntelligenceStates.Ready, harness.Intelligence!.State);
        Assert.Contains(harness.Intelligence.Assets, asset => asset.Category == IntelligenceCategories.Integration && asset.Attention == 0);
        Assert.Contains(harness.Intelligence.Pending, step => step.Contains("comando `spock`"));
        Assert.Equal(CarryStates.Reused, workspace.Intelligence!.State);
        Assert.Empty(Git(other, workspace.WorkingDirectory, "log", "--format=%s", "develop..HEAD"));
    }

    [Fact]
    public async Task A_inspecao_aponta_o_arquivo_do_harness_editado_ou_com_segredo_no_clone()
    {
        await ApplyRealHarnessAsync();
        var rule = Directory.EnumerateFiles(Path.Combine(_rig.Project.Root, ".claude"), "*.md", SearchOption.AllDirectories).First();
        File.AppendAllText(rule, "\nAKIAIOSFODNN7EXAMPLE\n");

        var harness = await _rig.Tasks.HarnessWithVersioningAsync(_rig.ProjectId, CancellationToken.None);

        Assert.Equal(IntelligenceStates.Attention, harness.Intelligence!.State);
        var relative = Path.GetRelativePath(_rig.Project.Root, rule).Replace('\\', '/');
        Assert.Contains(harness.Intelligence.Attention, line => line.StartsWith(relative, StringComparison.Ordinal));
    }

    [Fact]
    public async Task O_rascunho_do_pr_traz_a_secao_da_inteligencia_e_nao_a_traz_sem_mudanca()
    {
        await ApplyRealHarnessAsync();
        var carried = Ready(await _rig.PrepareAsync()).Intelligence;

        var (_, withSection) = Mariliz.Application.PullRequestOps.PullRequestDraftBuilder.Build(null, null, "spock/app-1-tarefa", carried);
        var (_, without) = Mariliz.Application.PullRequestOps.PullRequestDraftBuilder.Build(null, null, "spock/app-1-tarefa");

        Assert.Contains("## Inteligência do projeto (Spock)", withSection);
        Assert.DoesNotContain("Inteligência do projeto", without);
    }

    [Fact]
    public async Task A_secao_do_pr_separa_a_inteligencia_da_tarefa_e_lista_o_que_falta_configurar_na_maquina()
    {
        await ApplyRealHarnessAsync();

        var workspace = Ready(await _rig.PrepareAsync());
        var section = IntelligenceNarrative.PullRequestSection(workspace.Intelligence);

        Assert.NotNull(section);
        Assert.Contains("## Inteligência do projeto (Spock)", section);
        Assert.Contains("spock.yaml", section);
        Assert.DoesNotContain(_rig.Project.Root, section);
    }
}
