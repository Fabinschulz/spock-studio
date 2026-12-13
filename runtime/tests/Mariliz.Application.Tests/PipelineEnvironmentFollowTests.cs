using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Boot;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Pipeline;

namespace Mariliz.Application.Tests;

// Defeito #5 da prova real do EP-14: o segundo pedido da mesma tarefa (outro título, logo outra branch e outro ambiente) não conseguia mudar a
// branch a que a tarefa do ciclo ficou ligada pelo primeiro. Git real (ambientes de verdade, criados pelo mesmo serviço do app); o que não
// existe aqui é o agente e o app abertos.
public sealed class PipelineEnvironmentFollowTests : IDisposable
{
    private const string Old = "spock/fix/ABC-1-titulo-antigo";
    private const string Current = "spock/fix/ABC-1-titulo-novo";

    private static readonly string Hash = new('d', 64);

    private readonly RepositoryRig _rig = new();
    private readonly string _projectId;
    private readonly FilePipelineStore _store;
    private readonly PipelineService _service;
    private readonly PipelineCycle _cycle;

    public PipelineEnvironmentFollowTests()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _projectId = _rig.Authorize();
        _store = new FilePipelineStore(_rig.Project.DataDir);
        var reader = new PipelineEvidenceReader(environments: _rig.Tasks);
        _service = new PipelineService(_rig.Workspace, _store, _rig.Clock, reader);
        _cycle = new PipelineCycle(_service, _store, new PipelineAttachments(_store, _rig.Clock), new PipelineTrail(_rig.Audit), _rig.Clock);
    }

    public void Dispose() => _rig.Dispose();

    private string Open(string key) => _service.Create(new PipelineCreateRequest(_projectId, key, [], TaskKinds.Feature, TaskRisks.High, null, null, null, PipelineActors.Person)).View.Task.TaskId;

    private async Task<string> PrepareAsync(string branch)
    {
        var outcome = await _rig.PrepareAsync(branch);
        Assert.Equal(PreparationStates.Ready, outcome.State);
        return outcome.Workspace!.WorkingDirectory;
    }

    private async Task<CycleSyncItem> SyncEnvironmentAsync(string taskId, string branch) =>
        Assert.Single((await _cycle.SyncAsync(_projectId, taskId, null, [ArtifactSources.TaskEnvironment], branch, CancellationToken.None)).Items);

    private PipelineTask Task(string taskId) => _service.Get(_projectId, taskId, null).Task;

    private List<JsonObject> Progress() => [.. _rig.Audit.Entries.Where(entry => entry.Action == AuditActions.PipelineProgress).Select(entry => JsonNode.Parse(entry.Detail)!.AsObject())];

    [Fact]
    public async Task O_segundo_pedido_da_mesma_tarefa_religa_a_tarefa_ao_ambiente_novo_e_a_troca_fica_na_historia_e_na_trilha()
    {
        var taskId = Open("ABC-1");
        var oldWorktree = await PrepareAsync(Old);
        Assert.Equal("registered", (await SyncEnvironmentAsync(taskId, Old)).Result);
        Assert.Equal(Old, Task(taskId).Branch);

        // O pedido mudou de título: outra branch, outro ambiente, e a tarefa é a mesma (a chave é a mesma).
        var newWorktree = await PrepareAsync(Current);
        var item = await SyncEnvironmentAsync(taskId, Current);

        Assert.Equal("registered", item.Result);
        var task = Task(taskId);
        Assert.Equal(Current, task.Branch);
        Assert.Equal(Path.GetFullPath(newWorktree).TrimEnd('\\', '/'), Path.GetFullPath(task.WorktreePath!).TrimEnd('\\', '/'));
        Assert.NotEqual(Path.GetFullPath(oldWorktree), Path.GetFullPath(task.WorktreePath!));
        // Só o ambiente atual vale como artefato vivo do passo; o antigo fica na história como substituído.
        var live = Assert.Single(task.Artifacts, artifact => artifact is { Kind: ArtifactKinds.TaskEnvironment, Superseded: false });
        Assert.Equal(Current, live.Ref);
        Assert.Contains(task.Artifacts, artifact => artifact is { Kind: ArtifactKinds.TaskEnvironment, Superseded: true } && artifact.Ref == Old);
        Assert.Contains(task.History, entry => entry.Kind == "binding" && entry.Reason.Contains(Old, StringComparison.Ordinal) && entry.Reason.Contains(Current, StringComparison.Ordinal));
        Assert.Contains(Progress(), entry => entry["outcome"]!.GetValue<string>() == "environment_rebound" && entry["traceId"]!.GetValue<string>() == taskId);
        // A trilha leva só ids e vocabulário fechado: nem o nome da branch (que carrega o título do pedido) entra.
        Assert.DoesNotContain(_rig.Audit.Entries.Where(entry => entry.Action == AuditActions.PipelineProgress), entry => entry.Detail.Contains("titulo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Repetir_a_leitura_com_a_mesma_branch_nao_religa_nem_acrescenta_historia()
    {
        var taskId = Open("ABC-1");
        await PrepareAsync(Old);
        await PrepareAsync(Current);
        await SyncEnvironmentAsync(taskId, Old);
        Assert.Equal("registered", (await SyncEnvironmentAsync(taskId, Current)).Result);
        var history = Task(taskId).History.Count;
        var rebounds = Progress().Count(entry => entry["outcome"]!.GetValue<string>() == "environment_rebound");

        var again = await SyncEnvironmentAsync(taskId, Current);

        Assert.Equal("unchanged", again.Result);
        Assert.Equal(history, Task(taskId).History.Count);
        Assert.Equal(rebounds, Progress().Count(entry => entry["outcome"]!.GetValue<string>() == "environment_rebound"));
        Assert.Equal(1, rebounds);
    }

    [Fact]
    public async Task Ambiente_de_outra_tarefa_nao_e_adotado_nem_pronto_nem_ligado_a_ela()
    {
        var first = Open("ABC-1");
        var second = Open("ABC-2");
        await PrepareAsync(Old);
        await SyncEnvironmentAsync(first, Old);
        const string Other = "spock/fix/ABC-2-outra-coisa";
        await PrepareAsync(Other);
        await SyncEnvironmentAsync(second, Other);

        // A branch é de outra tarefa (a chave dela é ABC-2): a ABC-1 não a adota.
        var refused = await SyncEnvironmentAsync(first, Other);

        Assert.Equal("failed", refused.Result);
        Assert.Equal(PipelineErrors.BindingConflict, refused.Code);
        Assert.Equal(Old, Task(first).Branch);
        Assert.Equal(Other, Task(second).Branch);
        Assert.DoesNotContain(Progress(), entry => entry["outcome"]!.GetValue<string>() == "environment_rebound");
    }

    [Fact]
    public async Task Branch_com_a_chave_certa_mas_que_ja_pertence_a_outra_tarefa_do_projeto_tambem_e_recusada()
    {
        // A ABC-1 declara a ABC-2 como relacionada, então a chave da ABC-2 numa branch passa pela checagem de chave; o dono da branch segue sendo a outra tarefa.
        var first = _service.Create(new PipelineCreateRequest(_projectId, "ABC-1", ["ABC-2"], TaskKinds.Feature, TaskRisks.High, null, null, null, PipelineActors.Person)).View.Task.TaskId;
        var second = Open("ABC-2");
        await PrepareAsync(Old);
        await SyncEnvironmentAsync(first, Old);
        const string Owned = "spock/fix/ABC-2-ja-tem-dono";
        await PrepareAsync(Owned);
        await SyncEnvironmentAsync(second, Owned);

        var refused = await SyncEnvironmentAsync(first, Owned);

        Assert.Equal("failed", refused.Result);
        Assert.Equal(PipelineErrors.BranchDuplicate, refused.Code);
        Assert.Equal(Old, Task(first).Branch);
        Assert.Equal(Owned, Task(second).Branch);
    }

    [Fact]
    public async Task Branch_que_a_chave_da_tarefa_nao_nomeia_e_recusada_mesmo_com_ambiente_pronto_e_sem_dono()
    {
        var taskId = Open("ABC-1");
        await PrepareAsync(Old);
        await SyncEnvironmentAsync(taskId, Old);
        foreach (var stranger in new[] { "spock/fix/ABC-12-parecida-mas-outra", "spock/feat/XABC-1-colada", "spock/sem-chave-nenhuma" })
        {
            await PrepareAsync(stranger);

            var refused = await SyncEnvironmentAsync(taskId, stranger);

            Assert.Equal("failed", refused.Result);
            Assert.Equal(PipelineErrors.BindingConflict, refused.Code);
            Assert.Equal(Old, Task(taskId).Branch);
        }
    }

    [Fact]
    public async Task Ambiente_novo_que_ainda_nao_existe_deixa_a_ligacao_como_estava_e_diz_que_a_tarefa_segue_na_branch_antiga()
    {
        var taskId = Open("ABC-1");
        await PrepareAsync(Old);
        await SyncEnvironmentAsync(taskId, Old);

        var item = await SyncEnvironmentAsync(taskId, Current);

        Assert.Equal("pending", item.Result);
        Assert.Equal(Old, Task(taskId).Branch);
        Assert.Contains(Old, item.Detail);
        Assert.Contains("ainda não", item.Detail);
    }

    [Fact]
    public async Task Com_o_passo_do_ambiente_concluido_a_troca_exige_reabrir_e_depois_segue_sozinha()
    {
        var taskId = Open("ABC-1");
        await PrepareAsync(Old);
        await PrepareAsync(Current);
        CompleteUntilWorkspace(taskId, Old);
        Assert.Equal(StepStates.Done, Task(taskId).Steps.Single(step => step.Id == StepIds.Workspace).State);

        var refused = await SyncEnvironmentAsync(taskId, Current);

        Assert.Equal("failed", refused.Result);
        Assert.Equal(PipelineErrors.BindingConflict, refused.Code);
        Assert.Contains("reabra", refused.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Old, Task(taskId).Branch);

        // A guarda do EP-7 não muda: quem decide é a pessoa, que reabre o passo com um motivo; só então a leitura liga o ambiente atual.
        _service.Reopen(_projectId, taskId, StepIds.Workspace, "O pedido mudou de título e criou outro ambiente.", PipelineActors.Person);
        Assert.Null(Task(taskId).Branch);
        Assert.Equal("registered", (await SyncEnvironmentAsync(taskId, Current)).Result);
        Assert.Equal(Current, Task(taskId).Branch);
    }

    private void CompleteUntilWorkspace(string taskId, string branch)
    {
        foreach (var step in Task(taskId).Steps.Where(step => step.Applicability == Applicability.Required).OrderBy(step => step.Order))
        {
            var actor = step.Owner == StepOwners.Person ? PipelineActors.Person : PipelineActors.Agent;
            Dictionary<string, string> facts = step.Id switch
            {
                StepIds.PlanValidation => new() { [FactKeys.Decision] = "approved" },
                StepIds.Tests or StepIds.Evals => new() { [FactKeys.Result] = "passed" },
                StepIds.Evidence => new() { [FactKeys.Gates] = "passed" },
                _ => []
            };
            _service.RegisterAsync(new PipelineRegisterRequest(_projectId, taskId, step.Id, ArtifactSources.Declared, actor, Hash, $"ref-{step.Id}", facts, null, null,
                step.Id == StepIds.Workspace ? branch : null, null, null, null, null), CancellationToken.None).GetAwaiter().GetResult();
            _service.Advance(_projectId, taskId, step.Id, StepStates.Done, null, actor);
            if (step.Id == StepIds.Workspace) return;
        }
    }
}
