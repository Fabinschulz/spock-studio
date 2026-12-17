using Mariliz.Application.Harness;
using Mariliz.Application.Repositories;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// O Configurar grava spock.yaml, spock.lock, .mcp.json e o resto na pasta do projeto, sem commit. A worktree da tarefa é cortada do
// commit da base e nasce sem eles. O motor tem de saber dizer isso (repositórios git de verdade), avisar a pessoa e o agente, e
// não copiar esses arquivos quando a persistência da inteligência está desligada, e nunca escrever na pasta do projeto ou no .git dele.
public sealed class HarnessVersioningTests : IDisposable
{
    private readonly RepositoryRig _rig = new();

    public void Dispose() => _rig.Dispose();

    // O lock lista o que o Configurar gravou; só ele e a declaração importam para a conferência.
    private void ApplyHarness(params string[] managed)
    {
        _rig.Project.Write("spock.yaml", "version: 1\n");
        _rig.Project.Write(".mcp.json", "{}\n");
        _rig.Project.Write("CLAUDE.md", "# instruções\n");
        var lockFile = new ManagedLockFile { Engine = "teste", AiEnvironment = "claude-code" };
        foreach (var path in managed) lockFile.ManagedFiles.Add(new ManagedLockFile.ManagedFileEntry { Path = path, Component = "x", Sha256 = "0" });
        _rig.Project.Write("spock.lock", lockFile.ToYaml());
    }

    private static PreparedWorkspace Ready(PreparationOutcome outcome)
    {
        Assert.True(outcome.State == PreparationStates.Ready, $"{outcome.State}: {outcome.Code} {outcome.Message}");
        return outcome.Workspace!;
    }

    [Fact]
    public async Task Projeto_sem_harness_aplicado_nao_tem_o_que_versionar_e_nao_ganha_aviso()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();

        var versioning = await _rig.Tasks.VersioningAsync(_rig.ProjectId, CancellationToken.None);
        var outcome = await _rig.PrepareAsync();
        var workspace = Ready(outcome);

        Assert.Equal(HarnessVersioningStates.NotApplied, versioning.State);
        Assert.Equal(HarnessVersioningStates.NotApplied, workspace.Harness.Versioning!.State);
        Assert.Empty(workspace.Warnings);
        Assert.DoesNotContain(outcome.Steps, step => step.Id == "harness");
    }

    [Fact]
    public async Task Harness_aplicado_e_nao_commitado_e_dito_antes_de_criar_o_ambiente()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        ApplyHarness(".mcp.json", "CLAUDE.md");
        _rig.Authorize();

        var versioning = await _rig.Tasks.VersioningAsync(_rig.ProjectId, CancellationToken.None);

        Assert.Equal(HarnessVersioningStates.Missing, versioning.State);
        Assert.Equal([".mcp.json", "CLAUDE.md", "spock.lock", "spock.yaml"], versioning.MissingFiles.Order(StringComparer.Ordinal));
        Assert.Contains("develop", versioning.Message);
        var harness = await _rig.Tasks.HarnessWithVersioningAsync(_rig.ProjectId, CancellationToken.None);
        Assert.Equal(HarnessVersioningStates.Missing, harness.Versioning!.State);
    }

    [Fact]
    public async Task O_preparo_avisa_no_passo_e_no_pedido_e_nao_copia_nada_para_a_worktree()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        ApplyHarness(".mcp.json", "CLAUDE.md");
        _rig.Authorize();
        var before = _rig.Project.Fingerprint();
        var exclude = File.ReadAllText(Path.Combine(_rig.Project.Root, ".git", "info", "exclude"));

        var outcome = await _rig.PrepareAsync(persistIntelligence: false);
        var workspace = Ready(outcome);

        var step = Assert.Single(outcome.Steps, item => item.Id == "harness");
        Assert.Equal(StepStatuses.Warning, step.Status);
        Assert.Contains(workspace.Warnings, warning => warning.Contains("não está versionado em develop"));
        Assert.True(workspace.Harness.Versioning!.IsMissing);
        Assert.Contains("spock.yaml", workspace.Harness.Versioning.MissingFiles);
        // O aviso não bloqueia: o ambiente existe.
        Assert.True(Directory.Exists(workspace.WorkingDirectory));
        // O agente é avisado no pedido (que fica fora da worktree) a não recriar nem copiar o que falta.
        var brief = File.ReadAllText(workspace.BriefPath);
        Assert.Contains("O Harness do Spock (", brief);
        Assert.Contains("não está versionado na base", brief);
        Assert.DoesNotContain(workspace.WorkingDirectory + Path.DirectorySeparatorChar, workspace.BriefPath);
        // Nada foi copiado: a worktree é só o commit da base.
        Assert.False(File.Exists(Path.Combine(workspace.WorkingDirectory, "spock.yaml")));
        Assert.False(File.Exists(Path.Combine(workspace.WorkingDirectory, ".mcp.json")));
        Assert.Empty(_rig.Project.GitOutput("-C", workspace.WorkingDirectory, "status", "--porcelain"));
        // E nada foi escrito na pasta do projeto nem no .git dela.
        Assert.Equal(before, _rig.Project.Fingerprint());
        Assert.Equal(exclude, File.ReadAllText(Path.Combine(_rig.Project.Root, ".git", "info", "exclude")));
    }

    [Fact]
    public async Task Harness_commitado_na_base_nao_gera_aviso_e_a_worktree_nasce_com_ele()
    {
        var bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        ApplyHarness(".mcp.json", "CLAUDE.md");
        _rig.Authorize();
        foreach (var file in new[] { "spock.yaml", "spock.lock", ".mcp.json", "CLAUDE.md" })
            _rig.Lab.Advance(bare, "develop", file, "versionado\n");

        var outcome = await _rig.PrepareAsync();
        var workspace = Ready(outcome);

        var step = Assert.Single(outcome.Steps, item => item.Id == "harness");
        Assert.Equal(StepStatuses.Done, step.Status);
        Assert.Equal(HarnessVersioningStates.Versioned, workspace.Harness.Versioning!.State);
        // (A pasta original tem os arquivos não commitados, e isso o preparo já avisava por conta própria.)
        Assert.DoesNotContain(workspace.Warnings, warning => warning.Contains("versionado"));
        Assert.DoesNotContain("não está versionado", File.ReadAllText(workspace.BriefPath));
        Assert.True(File.Exists(Path.Combine(workspace.WorkingDirectory, "spock.yaml")));
    }

    [Fact]
    public async Task Harness_so_em_parte_na_base_lista_apenas_o_que_falta()
    {
        var bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        ApplyHarness(".mcp.json", "CLAUDE.md");
        _rig.Authorize();
        _rig.Lab.Advance(bare, "develop", "spock.yaml", "versionado\n");
        _rig.Lab.Advance(bare, "develop", "CLAUDE.md", "versionado\n");

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal([".mcp.json", "spock.lock"], workspace.Harness.Versioning!.MissingFiles.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Arquivo_do_lock_que_nao_existe_mais_na_pasta_nao_conta_como_faltando()
    {
        var bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        ApplyHarness(".mcp.json", ".claude/apagado.md");
        _rig.Authorize();
        foreach (var file in new[] { "spock.yaml", "spock.lock", ".mcp.json" })
            _rig.Lab.Advance(bare, "develop", file, "versionado\n");

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal(HarnessVersioningStates.Versioned, workspace.Harness.Versioning!.State);
    }

    [Fact]
    public async Task Lock_com_caminho_fora_do_projeto_nao_chega_ao_git()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        ApplyHarness("../fora.txt", "/etc/passwd", "-p");
        _rig.Authorize();

        var versioning = await _rig.Tasks.VersioningAsync(_rig.ProjectId, CancellationToken.None);

        Assert.Equal(HarnessVersioningStates.Missing, versioning.State);
        Assert.Equal(["spock.lock", "spock.yaml"], versioning.MissingFiles.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Sem_base_conhecida_o_estado_e_indeterminado_e_nao_derruba_nada()
    {
        _rig.Project.Git("init", "-b", "trabalho");
        _rig.Lab.Commit(_rig.Project.Root, "README.md", "base\n", "base");
        ApplyHarness();
        _rig.Authorize();

        var versioning = await _rig.Tasks.VersioningAsync(_rig.ProjectId, CancellationToken.None);

        Assert.Equal(HarnessVersioningStates.Unknown, versioning.State);
    }
}
