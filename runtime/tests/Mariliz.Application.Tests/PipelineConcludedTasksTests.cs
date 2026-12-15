using Mariliz.Application.Pipeline;

namespace Mariliz.Application.Tests;

// "Tarefa concluída" para a limpeza automática: só o merge do PR que o Spock registrou, na tarefa da mesma branch, ainda vigente.
public sealed class PipelineConcludedTasksTests
{
    private const string Project = "p-aaaaaaaaaaaa";

    private sealed class MemoryStore(params PipelineTask[] tasks) : IPipelineStore
    {
        public T Locked<T>(string projectId, Func<T> action) => action();
        public IReadOnlyList<PipelineTask> List(string projectId) => tasks.Where(task => task.ProjectId == projectId).ToList();
        public PipelineTask? Find(string projectId, string taskId) => tasks.FirstOrDefault(task => task.ProjectId == projectId && task.TaskId == taskId);
        public void Save(PipelineTask task) => throw new NotSupportedException();
    }

    private sealed class BrokenStore : IPipelineStore
    {
        public T Locked<T>(string projectId, Func<T> action) => action();
        public IReadOnlyList<PipelineTask> List(string projectId) => throw new IOException("disco indisponível");
        public PipelineTask? Find(string projectId, string taskId) => null;
        public void Save(PipelineTask task) { }
    }

    private static PipelineArtifact Artifact(string kind, bool superseded = false) =>
        new("a1", "pr_prepare", kind, new string('a', 64), "pr-1", "observed", "spock", new Dictionary<string, string>(), DateTimeOffset.UnixEpoch, "engine", superseded);

    private static PipelineTask Task(string branch, params PipelineArtifact[] artifacts) =>
        new("pipeline.task.v1", "pipeline.steps.v1", "t1", Project, "APP-1", ["APP-1"], new("feature", "low", "default"), null, branch, null, null,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, [], artifacts, []);

    [Fact]
    public void Merge_registrado_na_tarefa_da_mesma_branch_conclui()
    {
        var concluded = new PipelineConcludedTasks(new MemoryStore(Task("spock/feat/APP-1-x", Artifact(AuxiliaryArtifactKinds.PrMerge))));

        Assert.True(concluded.IsConcluded(Project, "spock/feat/APP-1-x"));
    }

    [Fact]
    public void Sem_merge_registrado_outra_branch_outro_projeto_ou_registro_substituido_nao_conclui()
    {
        var withoutMerge = new PipelineConcludedTasks(new MemoryStore(Task("spock/feat/APP-1-x", Artifact(AuxiliaryArtifactKinds.AgentHandoff))));
        var merged = new PipelineConcludedTasks(new MemoryStore(Task("spock/feat/APP-1-x", Artifact(AuxiliaryArtifactKinds.PrMerge))));
        var superseded = new PipelineConcludedTasks(new MemoryStore(Task("spock/feat/APP-1-x", Artifact(AuxiliaryArtifactKinds.PrMerge, superseded: true))));

        Assert.False(withoutMerge.IsConcluded(Project, "spock/feat/APP-1-x"));
        Assert.False(merged.IsConcluded(Project, "spock/feat/APP-2-y"));
        Assert.False(merged.IsConcluded("p-bbbbbbbbbbbb", "spock/feat/APP-1-x"));
        Assert.False(superseded.IsConcluded(Project, "spock/feat/APP-1-x"));
    }

    [Fact]
    public void Sem_conseguir_ler_o_ciclo_nao_afirma_que_a_tarefa_acabou()
    {
        Assert.False(new PipelineConcludedTasks(new BrokenStore()).IsConcluded(Project, "spock/feat/APP-1-x"));
    }
}
