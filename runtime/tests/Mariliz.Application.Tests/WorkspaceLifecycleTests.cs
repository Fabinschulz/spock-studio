using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O que acontece depois da preparação: listar, dizer com verdade se descartar perde trabalho, retomar e descartar só o que é seguro.
public sealed class WorkspaceLifecycleTests : IDisposable
{
    private const string Task = "spock/app-1-tarefa";
    private readonly RepositoryRig _rig = new();
    private string _bare = "";
    private string _id = "";

    public void Dispose() => _rig.Dispose();

    private async Task<PreparedWorkspace> PreparedAsync()
    {
        _bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _id = _rig.Authorize();
        var outcome = await _rig.PrepareAsync();
        Assert.Equal(PreparationStates.Ready, outcome.State);
        return outcome.Workspace!;
    }

    private WorkspaceLifecycleService Lifecycle => _rig.Services.Lifecycle;

    [Fact]
    public async Task Ambiente_recem_criado_aparece_na_lista_e_pode_ser_descartado_sem_perda()
    {
        var workspace = await PreparedAsync();

        var entry = Assert.Single(await Lifecycle.ListAsync(_id, CancellationToken.None));

        Assert.Equal(workspace.WorkspaceId, entry.WorkspaceId);
        Assert.Equal(Task, entry.Branch);
        Assert.Equal("develop", entry.BaseBranch);
        Assert.Equal(workspace.BaseCommit, entry.BaseCommit);
        Assert.Equal(WorkspaceKinds.Local, entry.Kind);
        Assert.Equal(WorkspaceStates.Ready, entry.State);
        Assert.True(entry.Assessment.Safe);
    }

    // 22: a execução falhou no meio, com trabalho dentro do ambiente
    [Fact]
    public async Task Execucao_que_falhou_com_trabalho_pela_metade_e_retomada_e_nao_pode_ser_descartada()
    {
        var workspace = await PreparedAsync();
        File.WriteAllText(Path.Combine(workspace.WorkingDirectory, "metade.txt"), "o agente parou aqui\n");
        _rig.Lab.Commit(workspace.WorkingDirectory, "feito.txt", "commit ainda local\n", "parte da tarefa");
        File.WriteAllText(Path.Combine(workspace.WorkingDirectory, "solto.txt"), "nao commitado\n");

        var assessment = await Lifecycle.AssessAsync(_id, Task, CancellationToken.None);
        var refused = await Assert.ThrowsAsync<EngineException>(() => Lifecycle.DiscardAsync(_id, Task, CancellationToken.None));
        var resumed = await _rig.PrepareAsync();

        Assert.False(assessment.Safe);
        Assert.Contains(assessment.Reasons, reason => reason.Contains("alterações não commitadas"));
        Assert.Contains(assessment.Reasons, reason => reason.Contains("1 commit(s)") && reason.Contains("não foram enviados"));
        Assert.Equal(RepositoryErrorCodes.WorkspaceUnsafe, refused.Code);
        Assert.True(Directory.Exists(workspace.WorkingDirectory));
        Assert.True(File.Exists(Path.Combine(workspace.WorkingDirectory, "solto.txt")));
        // Retomar devolve o mesmo ambiente com o trabalho dentro.
        Assert.False(resumed.Workspace!.Created);
        Assert.Equal(workspace.WorkingDirectory, resumed.Workspace.WorkingDirectory);
        Assert.True(File.Exists(Path.Combine(resumed.Workspace.WorkingDirectory, "metade.txt")));
        Assert.Equal("develop", _rig.Project.GitOutput("rev-parse", "--abbrev-ref", "HEAD"));
    }

    [Fact]
    public async Task Descartar_o_que_ja_foi_publicado_remove_a_pasta_e_a_branch_e_guarda_a_evidencia()
    {
        var workspace = await PreparedAsync();
        _rig.Lab.Commit(workspace.WorkingDirectory, "feito.txt", "entregue\n", "tarefa");
        _rig.Lab.Run(workspace.WorkingDirectory, "push", "-q", "origin", Task);
        var originalBefore = _rig.Project.Fingerprint();
        var head = _rig.Lab.Run(workspace.WorkingDirectory, "rev-parse", "HEAD");

        Assert.True((await Lifecycle.AssessAsync(_id, Task, CancellationToken.None)).Safe);
        var result = await Lifecycle.DiscardAsync(_id, Task, CancellationToken.None);

        Assert.True(result.Discarded);
        Assert.False(Directory.Exists(workspace.WorkingDirectory));
        Assert.Empty(_rig.Project.GitOutput("branch", "--list", Task));
        // O servidor continua com o trabalho; o pedido, o registro e a evidência do descarte ficam.
        Assert.Equal(head, _rig.Lab.Run(_bare, "rev-parse", Task));
        Assert.True(File.Exists(workspace.BriefPath));
        var evidence = JsonNode.Parse(File.ReadAllText(Path.Combine(result.EvidenceFolder, "descartado.json")))!;
        Assert.Equal(head, evidence["head"]!.GetValue<string>());
        Assert.Equal(workspace.BaseCommit, evidence["baseCommit"]!.GetValue<string>());
        Assert.Equal(originalBefore, _rig.Project.Fingerprint());
        Assert.Contains(_rig.Audit.Entries, entry => entry.Action == "workspace.discarded");
        Assert.Equal(WorkspaceStates.Gone, (await Lifecycle.ListAsync(_id, CancellationToken.None)).Single().State);
        // Depois do descarte a mesma tarefa pode ser preparada de novo, do zero.
        Assert.True((await _rig.PrepareAsync()).Workspace!.Created);
    }

    // 21
    [Fact]
    public async Task Falha_durante_a_limpeza_nao_apaga_a_branch_nem_o_registro_e_diz_o_que_fazer()
    {
        var workspace = await PreparedAsync();
        _rig.Runner.Intercept = spec => ScriptedRunner.IsGit(spec, "remove") ? new ProcessResult(1, "", "error: failed to delete: Permission denied", false, false) : null;

        var error = await Assert.ThrowsAsync<EngineException>(() => Lifecycle.DiscardAsync(_id, Task, CancellationToken.None));

        Assert.Equal(RepositoryErrorCodes.DiscardFailed, error.Code);
        Assert.Contains("tente de novo", error.Message);
        Assert.True(Directory.Exists(workspace.WorkingDirectory));
        Assert.NotEmpty(_rig.Project.GitOutput("branch", "--list", Task));
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(workspace.WorkingDirectory)!, "environment.json")));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(workspace.WorkingDirectory)!, "descartado.json")));
        Assert.Empty(_rig.Audit.Entries.Where(entry => entry.Action == "workspace.discarded"));

        // Passado o problema, a mesma chamada conclui.
        _rig.Runner.Intercept = null;
        Assert.True((await Lifecycle.DiscardAsync(_id, Task, CancellationToken.None)).Discarded);
    }

    [Fact]
    public async Task Pasta_apagada_a_mao_e_listada_como_sumida_e_o_descarte_limpa_o_resto()
    {
        var workspace = await PreparedAsync();
        new LocalFileSystem().TryDeleteDirectory(workspace.WorkingDirectory);

        var entry = Assert.Single(await Lifecycle.ListAsync(_id, CancellationToken.None));
        Assert.Equal(WorkspaceStates.Gone, entry.State);

        var result = await Lifecycle.DiscardAsync(_id, Task, CancellationToken.None);
        Assert.True(result.Discarded);
        Assert.DoesNotContain(workspace.WorkingDirectory.Replace('\\', '/'), _rig.Project.GitOutput("worktree", "list", "--porcelain").Replace('\\', '/'));
        Assert.Empty(_rig.Project.GitOutput("branch", "--list", Task));
    }

    [Fact]
    public async Task Registro_de_versao_antiga_sem_projeto_nunca_e_considerado_seguro()
    {
        await PreparedAsync();
        var folder = Path.Combine(_rig.Project.DataDir, TaskEnvironmentService.Folder, "antigo-aaaaaa");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "environment.json"), """{"branch":"spock/antigo","base":"main","preparedAt":"2026-11-01T10:00:00+00:00"}""");

        var legacy = (await Lifecycle.ListAsync(null, CancellationToken.None)).Single(entry => entry.WorkspaceId == "antigo-aaaaaa");

        Assert.Equal(WorkspaceStates.Legacy, legacy.State);
        Assert.False(legacy.Assessment.Safe);
        Assert.Null(legacy.ProjectId);
    }

    [Fact]
    public async Task Ambiente_ou_projeto_desconhecido_e_recusado_sem_tocar_em_nada()
    {
        await PreparedAsync();

        var unknown = await Assert.ThrowsAsync<EngineException>(() => Lifecycle.DiscardAsync(_id, "spock/outra-tarefa", CancellationToken.None));
        await Assert.ThrowsAnyAsync<Exception>(() => Lifecycle.DiscardAsync("p-naoexiste0000", Task, CancellationToken.None));
        await Assert.ThrowsAnyAsync<Exception>(() => Lifecycle.DiscardAsync(_id, "spock/../..", CancellationToken.None));
        await Assert.ThrowsAnyAsync<Exception>(() => Lifecycle.DiscardAsync(_id, "main", CancellationToken.None));

        Assert.Equal(RepositoryErrorCodes.WorkspaceUnknown, unknown.Code);
        Assert.Single(await Lifecycle.ListAsync(_id, CancellationToken.None));
    }

    [Fact]
    public async Task O_ambiente_de_um_projeto_nao_aparece_na_lista_de_outro()
    {
        await PreparedAsync();

        Assert.Empty(await Lifecycle.ListAsync("p-outroprojeto0", CancellationToken.None));
    }
}
