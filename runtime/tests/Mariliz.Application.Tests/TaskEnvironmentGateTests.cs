using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// D10 da auditoria: a criação de worktree esperava um semáforo global. Agora é um por repositório: duas tarefas do mesmo projeto se
// serializam (o git trava o próprio repositório), mas projetos diferentes não esperam um pelo outro. O git é de verdade; só a criação
// da worktree do primeiro projeto fica parada até o teste soltar.
public sealed class TaskEnvironmentGateTests : IDisposable
{
    private readonly TempProject _a = new();
    private readonly TempProject _b = new();
    private readonly GatedRunner _runner;

    public TaskEnvironmentGateTests() => _runner = new GatedRunner(new SystemProcessRunner());

    public void Dispose()
    {
        _a.Dispose();
        _b.Dispose();
    }

    private static void Init(TempProject project)
    {
        project.Git("init", "-b", "main");
        project.Write("README.md", "oi\n");
        project.Git("-c", "core.autocrlf=false", "add", "-A");
        project.Git("-c", "core.autocrlf=false", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "base");
    }

    private (TaskEnvironmentService Service, string ProjectId) Open(TempProject project)
    {
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(project.DataDir));
        var id = workspace.Authorize(project.Root).Project!.ProjectId;
        return (new TaskEnvironmentService(workspace, _runner, new LocalProjectFilesFactory(), new LocalFileSystem(), project.DataDir, new FakeClock()), id);
    }

    [Fact]
    public async Task Projeto_diferente_nao_espera_a_worktree_de_outro_projeto()
    {
        Init(_a);
        Init(_b);
        var (serviceA, idA) = Open(_a);
        var (serviceB, idB) = Open(_b);
        _runner.HoldAddIn(_a.Root);

        var first = serviceA.PrepareAsync(idA, "spock/app-1-a", "pedido\n", CancellationToken.None);
        await _runner.Held.WaitAsync(TimeSpan.FromSeconds(30));

        // O projeto A está parado no meio da criação; o B termina sem esperar.
        var second = await serviceB.PrepareAsync(idB, "spock/app-1-b", "pedido\n", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal("ready", second.State);
        Assert.False(first.IsCompleted);

        _runner.Release();
        Assert.Equal("ready", (await first.WaitAsync(TimeSpan.FromSeconds(30))).State);
    }

    [Fact]
    public async Task Duas_tarefas_do_mesmo_projeto_nunca_criam_a_worktree_ao_mesmo_tempo()
    {
        Init(_a);
        var (service, id) = Open(_a);
        _runner.HoldAddIn(_a.Root);

        var first = service.PrepareAsync(id, "spock/app-1-a", "pedido\n", CancellationToken.None);
        await _runner.Held.WaitAsync(TimeSpan.FromSeconds(30));
        var second = service.PrepareAsync(id, "spock/app-2-b", "pedido\n", CancellationToken.None);

        // A segunda só pode começar depois que a primeira soltar o repositório.
        await Task.Delay(500);
        Assert.False(second.IsCompleted);
        Assert.Equal(1, _runner.AddsStarted);

        _runner.Release();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(2, _runner.AddsStarted);
        Assert.Equal(1, _runner.MaxConcurrentAdds);
    }

    // Deixa o git de verdade fazer tudo; só segura o primeiro `worktree add` do projeto escolhido até `Release`.
    private sealed class GatedRunner(IProcessRunner inner) : IProcessRunner
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private string? _holdRoot;
        private int _concurrent;
        private int _started;
        private int _max;
        private int _holdOnce = 1;

        public Task Held => _held.Task;
        public int AddsStarted => Volatile.Read(ref _started);
        public int MaxConcurrentAdds => Volatile.Read(ref _max);

        public void HoldAddIn(string root) => _holdRoot = Path.GetFullPath(root);
        public void Release() => _released.TrySetResult();

        public async Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct)
        {
            var isAdd = spec.Arguments.Contains("worktree") && spec.Arguments.Contains("add");
            if (!isAdd) return await inner.RunAsync(spec, ct);

            var now = Interlocked.Increment(ref _concurrent);
            Interlocked.Increment(ref _started);
            InterlockedMax(ref _max, now);
            try
            {
                if (_holdRoot is not null && string.Equals(Path.GetFullPath(spec.WorkingDirectory), _holdRoot, StringComparison.OrdinalIgnoreCase)
                    && Interlocked.Exchange(ref _holdOnce, 0) == 1)
                {
                    _held.TrySetResult();
                    await _released.Task;
                }
                return await inner.RunAsync(spec, ct);
            }
            finally
            {
                Interlocked.Decrement(ref _concurrent);
            }
        }

        private static void InterlockedMax(ref int target, int value)
        {
            int seen;
            while (value > (seen = Volatile.Read(ref target)) && Interlocked.CompareExchange(ref target, value, seen) != seen) { }
        }
    }
}
