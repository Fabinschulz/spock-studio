using System.Diagnostics;
using System.Text;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests.Support;

// Repositórios git de verdade: um "servidor" (repositório bare numa pasta temporária) e as cópias que conversam com ele. Nenhuma rede.
internal sealed class GitLab : IDisposable
{
    public string Folder { get; } = Directory.CreateTempSubdirectory("mariliz-lab-").FullName;

    public string Run(string directory, params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in new[] { "-c", "user.name=teste", "-c", "user.email=teste@example.com", "-c", "commit.gpgsign=false", "-c", "core.autocrlf=false", "-c", "protocol.file.allow=always" }.Concat(args))
            psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', args)}: {error.GetAwaiter().GetResult()}");
        return output.GetAwaiter().GetResult().Trim();
    }

    public void Commit(string directory, string file, string content, string message)
    {
        var path = Path.Combine(directory, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(false));
        Run(directory, "add", "-A");
        Run(directory, "commit", "-q", "-m", message);
    }

    /// <summary>
    /// Um repositório em <paramref name="root"/> com um commit em cada branch dada (a primeira é a aberta) e um "servidor" bare como
    /// <c>origin</c>, já com todas elas enviadas.
    /// </summary>
    public string InitWithOrigin(string root, params string[] branches)
    {
        var bare = Path.Combine(Folder, "origin-" + Guid.NewGuid().ToString("N")[..6] + ".git");
        Run(Folder, "init", "--bare", "-b", branches[0], bare);
        Run(root, "init", "-b", branches[0]);
        Commit(root, "README.md", "base\n", "base");
        foreach (var other in branches.Skip(1)) Run(root, "branch", other);
        Run(root, "remote", "add", "origin", bare);
        Run(root, "push", "-q", "origin", "--all");
        Run(root, "fetch", "-q", "origin");
        return bare;
    }

    /// <summary>Outra pessoa que trabalha no mesmo "servidor": clona, commita na branch e envia.</summary>
    public string Advance(string bare, string branch, string file, string content)
    {
        var other = Path.Combine(Folder, "outra-" + Guid.NewGuid().ToString("N")[..6]);
        Run(Folder, "clone", "-q", bare, other);
        Run(other, "checkout", "-q", branch);
        Commit(other, file, content, "avanço remoto");
        Run(other, "push", "-q", "origin", branch);
        return Run(other, "rev-parse", "HEAD");
    }

    public void Dispose() => new LocalFileSystem().TryDeleteDirectory(Folder);
}

internal sealed class ScriptedRunner(IProcessRunner inner, Func<ProcessSpec, ProcessResult?>? intercept = null) : IProcessRunner
{
    public List<ProcessSpec> Calls { get; } = [];

    public Func<ProcessSpec, ProcessResult?>? Intercept { get; set; } = intercept;

    public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct)
    {
        lock (Calls) Calls.Add(spec);
        return Intercept?.Invoke(spec) is { } scripted ? Task.FromResult(scripted) : inner.RunAsync(spec, ct);
    }

    public static bool IsGit(ProcessSpec spec, string verb) => spec.Executable == "git" && spec.Arguments.Contains(verb);
}

internal sealed class FakeCli(string? token) : Mariliz.Application.Integrations.ICliCredentialReader
{
    public bool Supports(string provider) => provider == Mariliz.Application.Integrations.IntegrationProviders.GitHub;

    public Task<string> ReadAsync(string provider, CancellationToken ct) =>
        token is null ? throw Mariliz.Application.Integrations.IntegrationErrors.CliNotSignedIn() : Task.FromResult(token);
}

// As credenciais do GitHub na ordem de preferência. Com um token só, é o login do gh (o que os testes antigos simulavam).
internal sealed class FakeAccessSource(params (string Token, string Source)[] sources) : IGitHubAccessSource
{
    public FakeAccessSource(string? token) : this(token is null ? [] : [(token, "cli")])
    {
    }

    public int Reads { get; private set; }

    public Task<(Mariliz.Application.Integrations.ConnectorAccess Access, string Source)?> AcquireAsync(CancellationToken ct) =>
        Task.FromResult<(Mariliz.Application.Integrations.ConnectorAccess, string)?>(
            sources.Length == 0 ? null : (new Mariliz.Application.Integrations.ConnectorAccess(new Dictionary<string, string>(), sources[0].Token), sources[0].Source));

    public Task<IReadOnlyList<(Mariliz.Application.Integrations.ConnectorAccess Access, string Source)>> AcquireAllAsync(CancellationToken ct)
    {
        Reads++;
        return Task.FromResult<IReadOnlyList<(Mariliz.Application.Integrations.ConnectorAccess, string)>>(
            [.. sources.Select(item => (new Mariliz.Application.Integrations.ConnectorAccess(new Dictionary<string, string>(), item.Token), item.Source))]);
    }
}

// O motor completo de preparação sobre uma pasta de dados e um projeto temporários.
internal sealed class RepositoryRig : IDisposable
{
    public TempProject Project { get; }
    public GitLab Lab { get; } = new();
    public WorkspaceAuthorizer Workspace { get; }
    public ScriptedRunner Runner { get; }
    public MemoryAudit Audit { get; } = new();
    public FakeConnectorTransport Transport { get; } = new();
    public TaskEnvironmentService Tasks { get; }
    public RepositoryServices Services { get; }
    public Mariliz.Infrastructure.Engineering.FileKnowledgeRefreshStore Scans { get; }
    public FakeClock Clock { get; } = new();
    public string ProjectId { get; private set; } = "";

    public RepositoryRig(string? githubToken = null, bool allowLocalSources = true, IGitHubAccessSource? access = null, IConcludedTasks? concluded = null, TempProject? project = null)
    {
        Project = project ?? new TempProject();
        Workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(Project.DataDir));
        Runner = new ScriptedRunner(new SystemProcessRunner());
        var files = new LocalProjectFilesFactory();
        var clock = Clock;
        Tasks = new TaskEnvironmentService(Workspace, Runner, files, new LocalFileSystem(), Project.DataDir, clock);
        Scans = new Mariliz.Infrastructure.Engineering.FileKnowledgeRefreshStore(Project.DataDir);
        Services = RepositoryServices.Create(Workspace, Runner, files, new LocalFileSystem(), Project.DataDir, clock, Tasks, access ?? new FakeAccessSource(githubToken),
            new Mariliz.Application.Integrations.ConnectorClient(Transport, clock), Audit, allowLocalSources, Scans, concluded);
    }

    public string Authorize()
    {
        ProjectId = Workspace.Authorize(Project.Root).Project!.ProjectId;
        return ProjectId;
    }

    public Task<PreparationOutcome> PrepareAsync(string branch = "spock/app-1-tarefa", string? baseBranch = null, string? baseSource = null, bool fetch = true, RepositoryRequest? target = null,
        bool submodules = false, bool lfs = false, bool persistIntelligence = true) =>
        Services.Preparation.PrepareAsync(new PrepareRequest(target ?? new RepositoryRequest(ProjectId, null, null), branch, "TAREFA: APP-1\n", baseBranch, baseSource, fetch, submodules, lfs, persistIntelligence), CancellationToken.None);

    public void Dispose()
    {
        Lab.Dispose();
        Project.Dispose();
    }
}
