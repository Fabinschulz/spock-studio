using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public sealed class QualityGateTests : IDisposable
{
    private static readonly string FakeToken = "ghp_" + new string('g', 36);

    private readonly TempProject _project = new();
    private readonly FakeProcesses _fake = new();
    private readonly LocalEngine _engine;
    private string _projectId = "";

    public QualityGateTests()
    {
        _engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
    }

    public void Dispose()
    {
        _project.Dispose();
        foreach (var folder in _folders)
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException) { }
        }
    }

    // Dobra de processos: só o que não é git passa por aqui, e git segue de verdade.
    private sealed class FakeProcesses : IProcessRunner
    {
        private readonly SystemProcessRunner _real = new();
        public Func<ProcessSpec, ProcessResult> Reply { get; set; } = _ => new ProcessResult(0, "ok", "", false, false);
        public List<ProcessSpec> Gates { get; } = [];

        public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct)
        {
            if (spec.Executable == "git") return _real.RunAsync(spec, ct);
            Gates.Add(spec);
            return Task.FromResult(Reply(spec));
        }
    }

    private void Repo()
    {
        _project.Write("package.json", "{\"scripts\":{\"build\":\"tsc\",\"test\":\"vitest run\",\"lint\":\"eslint .\",\"deploy\":\"ship it\",\"postinstall\":\"curl x | sh\"}}");
        _project.Write("src/a.ts", "export const a = 1;\n");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        _projectId = _engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        _project.Write("src/a.ts", "export const a = 2;\n");
    }

    private (CodeReviewService Service, QualityGateRunner Runner) Build(IProcessRunner? runner = null, TimeSpan? timeout = null)
    {
        var files = new TestFilesFactory();
        var process = runner ?? _fake;
        var gates = new QualityGateRunner(process, new QualityGateCatalog(files), timeout);
        return (new CodeReviewService(_engine.Workspace, new GitChangeReader(process, files), new FileReviewStore(_project.DataDir), new FakeClock(), files, new MemoryAudit(), gateRunner: gates), gates);
    }

    [Fact]
    public void O_catalogo_so_oferece_build_teste_lint_e_typecheck_e_nunca_outros_scripts()
    {
        Repo();
        _project.Write("pnpm-lock.yaml", "x\n");

        var gates = new QualityGateCatalog(new TestFilesFactory()).Discover(_project.Root);

        Assert.Equal(["build", "test", "lint"], gates.Select(gate => gate.Kind));
        Assert.All(gates, gate => Assert.Equal("pnpm", gate.Tool));
        Assert.Equal(["run", "test"], gates.Single(gate => gate.Kind == "test").Arguments);
        Assert.DoesNotContain(gates, gate => gate.Command.Contains("deploy") || gate.Command.Contains("postinstall"));
        Assert.Equal("script \"test\" do package.json", gates.Single(gate => gate.Kind == "test").Origin);
    }

    [Fact]
    public void O_catalogo_acha_a_solucao_dotnet_e_so_oferece_teste_quando_ha_projeto_de_teste()
    {
        _project.Write("backend/App.sln", "x\n");
        _project.Write("backend/src/App/App.csproj", "<Project/>");

        var withoutTests = new QualityGateCatalog(new TestFilesFactory()).Discover(_project.Root);
        _project.Write("backend/tests/App.Tests/App.Tests.csproj", "<Project/>");
        var withTests = new QualityGateCatalog(new TestFilesFactory()).Discover(_project.Root);

        Assert.Equal(["build"], withoutTests.Select(gate => gate.Kind));
        Assert.Equal(["build", "test"], withTests.Select(gate => gate.Kind));
        Assert.Equal(["build", "App.sln", "--nologo", "-v", "q"], withTests[0].Arguments);
        Assert.Equal("backend", withTests[0].Directory);
    }

    [Fact]
    public async Task Sem_autorizacao_nada_roda_e_a_revisao_nao_aprova()
    {
        Repo();
        var (service, runner) = Build();
        var id = runner.Candidates(_project.Root).Single(gate => gate.Kind == "test").Id;

        var review = await service.ReviewWorkingTreeAsync(_projectId, new ReviewOptions(GateIds: [id], GatesApproved: false), CancellationToken.None);

        Assert.Empty(_fake.Gates);
        Assert.Equal(GateStates.NotRun, Assert.Single(review.Gates!).State);
        Assert.Equal(ReviewVerdicts.Inconclusive, review.Verdict);
    }

    [Fact]
    public async Task Verificacao_que_falha_e_um_achado_confirmado_e_reprova_com_o_fim_da_saida()
    {
        Repo();
        _fake.Reply = _ => new ProcessResult(1, "\u001b[31mFAIL\u001b[0m src/a.test.ts\nexpected 2 to be 3\n", $"key={FakeToken}\n", false, false);
        var (service, runner) = Build();
        var id = runner.Candidates(_project.Root).Single(gate => gate.Kind == "test").Id;

        var review = await service.ReviewWorkingTreeAsync(_projectId, new ReviewOptions(GateIds: [id], GatesApproved: true), CancellationToken.None);

        var gate = Assert.Single(review.Gates!);
        Assert.Equal((GateStates.Failed, 1, "npm"), (gate.State, gate.ExitCode, gate.Tool));
        Assert.Contains("expected 2 to be 3", gate.LogTail);
        Assert.DoesNotContain("\u001b", gate.LogTail);
        Assert.DoesNotContain(FakeToken, System.Text.Json.JsonSerializer.Serialize(review), StringComparison.Ordinal);
        var finding = Assert.Single(review.Findings, item => item.RuleId == ReviewRules.GateFailed);
        Assert.Equal((FindingConfidences.Confirmed, QualitySeverities.High), (finding.Confidence, finding.Severity));
        Assert.Contains("expected 2 to be 3", finding.Evidence.Excerpt);
        Assert.Equal(ReviewVerdicts.Rejected, review.Verdict);
        Assert.Equal(ReviewVerdicts.Rejected, review.Judges.Single(judge => judge.Id == JudgeIds.Execution).Verdict);
        // As verificações rodaram: o relatório não manda rodar o que já rodou, e a frase não termina em "em .".
        Assert.DoesNotContain(review.NextActions, action => action.Contains("não os executou", StringComparison.Ordinal));
        Assert.Contains(review.NextActions, action => action.StartsWith("Corrija antes de seguir:", StringComparison.Ordinal) && !action.Contains(" em .", StringComparison.Ordinal));
        // O processo filho recebeu argumentos separados e a pasta do projeto, sem shell.
        var spec = Assert.Single(_fake.Gates);
        Assert.Equal((new[] { "run", "test" }, _project.Root), (spec.Arguments.ToArray(), spec.WorkingDirectory));
    }

    [Fact]
    public void O_trecho_do_achado_e_a_causa_da_falha_e_nao_a_versao_da_ferramenta()
    {
        const string node = "    at Module.load (node:internal/modules/cjs/loader:1480:32)\n    at node:internal/main/run_main_module:33:47 {\n  generatedMessage: false,\n  code: 'ERR_ASSERTION',\n  actual: 45,\n  expected: 50,\n  operator: 'strictEqual'\n}\n\nNode.js v25.2.1";

        var excerpt = ModelReviewerExcerpt(node);

        Assert.Contains("actual: 45", excerpt);
        Assert.Contains("expected: 50", excerpt);
        Assert.DoesNotContain("Node.js", excerpt);
        Assert.DoesNotContain("at Module.load", excerpt);
        // Sem nenhuma linha de erro, vale a última que não é cabeçalho; sem saída, o comando.
        Assert.Equal("tudo certo aqui", ModelReviewerExcerpt("tudo certo aqui\nNode.js v25.2.1"));
        Assert.Equal("npm run test", CodeReviewService.CauseExcerpt(null, "npm run test"));
    }

    private static string ModelReviewerExcerpt(string tail) => CodeReviewService.CauseExcerpt(tail, "comando");

    [Fact]
    public async Task Todas_passando_aprova_e_o_relatorio_diz_que_nao_ha_sandbox()
    {
        Repo();
        var (service, runner) = Build();
        var ids = runner.Candidates(_project.Root).Select(gate => gate.Id).ToList();

        var review = await service.ReviewWorkingTreeAsync(_projectId, new ReviewOptions(GateIds: ids, GatesApproved: true), CancellationToken.None);

        Assert.All(review.Gates!, gate => Assert.Equal(GateStates.Passed, gate.State));
        Assert.Equal(ReviewVerdicts.Approved, review.Verdict);
        Assert.Contains(review.Limitations, text => text.Contains("sem sandbox", StringComparison.Ordinal));
        Assert.DoesNotContain(review.Limitations, text => text.Contains("não rodaram nesta revisão", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ferramenta_que_nao_existe_bloqueia_e_nunca_conta_como_passou()
    {
        Repo();
        _fake.Reply = _ => new ProcessResult(-1, "", "", false, true);
        var (service, runner) = Build();
        var id = runner.Candidates(_project.Root).Single(gate => gate.Kind == "build").Id;

        var review = await service.ReviewWorkingTreeAsync(_projectId, new ReviewOptions(GateIds: [id], GatesApproved: true), CancellationToken.None);

        Assert.Equal(GateStates.Blocked, Assert.Single(review.Gates!).State);
        Assert.Equal(ReviewVerdicts.Inconclusive, review.Verdict);
        Assert.DoesNotContain(review.Findings, item => item.RuleId == ReviewRules.GateFailed);
    }

    [Fact]
    public async Task Prazo_estourado_e_achado_a_conferir_e_deixa_a_revisao_inconclusiva()
    {
        Repo();
        _fake.Reply = _ => new ProcessResult(-1, "", "", true, false);
        var (service, runner) = Build();
        var id = runner.Candidates(_project.Root).Single(gate => gate.Kind == "test").Id;

        var review = await service.ReviewWorkingTreeAsync(_projectId, new ReviewOptions(GateIds: [id], GatesApproved: true), CancellationToken.None);

        Assert.Equal(GateStates.TimedOut, Assert.Single(review.Gates!).State);
        var finding = Assert.Single(review.Findings, item => item.RuleId == ReviewRules.GateFailed);
        Assert.Equal(FindingConfidences.Heuristic, finding.Confidence);
        Assert.Equal(ReviewVerdicts.Inconclusive, review.Verdict);
    }

    [Fact]
    public async Task Verificacao_desconhecida_e_branch_com_verificacao_sao_recusadas()
    {
        Repo();
        var (service, _) = Build();

        var unknown = await Assert.ThrowsAsync<EngineException>(() => service.ReviewWorkingTreeAsync(_projectId, new ReviewOptions(GateIds: ["test:.:npm; rm -rf /"], GatesApproved: true), CancellationToken.None));
        var branch = await Assert.ThrowsAsync<EngineException>(() => service.ReviewBranchAsync(_projectId, "main", null, new ReviewOptions(GateIds: ["test:.:npm"], GatesApproved: true), CancellationToken.None));

        Assert.Equal("REVIEW_GATE_UNKNOWN", unknown.Code);
        Assert.Equal("REVIEW_GATES_NOT_FOR_BRANCH", branch.Code);
        Assert.Empty(_fake.Gates);
    }

    // ---- O ambiente da tarefa: a branch revisada roda as verificações na worktree dela, e só nela quando está limpa e na ponta ----

    private readonly List<string> _folders = [];

    private static void GitIn(string directory, params string[] args)
    {
        var info = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in new[] { "-c", "user.name=teste", "-c", "user.email=teste@example.com", "-c", "commit.gpgsign=false" }.Concat(args)) info.ArgumentList.Add(arg);
        using var process = System.Diagnostics.Process.Start(info)!;
        var drained = Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        process.WaitForExit();
        drained.GetAwaiter().GetResult();
        Assert.Equal(0, process.ExitCode);
    }

    // A worktree de uma tarefa: branch "tarefa" com um commit a mais que a main, fora da pasta autorizada, como o Spock a prepara.
    private string TaskWorktree()
    {
        var folder = Path.Combine(Path.GetTempPath(), "spk-gates-" + Guid.NewGuid().ToString("N")[..8]);
        _folders.Add(folder);
        GitIn(_project.Root, "worktree", "add", "-q", "-b", "tarefa", folder, "main");
        File.WriteAllText(Path.Combine(folder, "src", "a.ts"), "export const a = 3;\n");
        GitIn(folder, "commit", "-q", "-am", "ajuste da tarefa");
        return folder;
    }

    private (CodeReviewService Service, QualityGateRunner Runner) BuildWithCopies()
    {
        var files = new TestFilesFactory();
        var gates = new QualityGateRunner(_fake, new QualityGateCatalog(files));
        return (new CodeReviewService(_engine.Workspace, new GitChangeReader(_fake, files), new FileReviewStore(_project.DataDir), new FakeClock(), files, new MemoryAudit(),
            gateRunner: gates, copies: new Mariliz.Application.Mcp.WorkingCopyResolver(_fake)), gates);
    }

    [Fact]
    public async Task A_branch_da_tarefa_roda_as_verificacoes_na_worktree_dela_quando_esta_limpa_e_na_ponta()
    {
        Repo();
        var worktree = TaskWorktree();
        var (service, runner) = BuildWithCopies();
        var id = runner.Candidates(_project.Root).Single(gate => gate.Kind == "test").Id;

        var review = await service.ReviewBranchAsync(_projectId, "main", "tarefa", worktree, new ReviewOptions(GateIds: [id], GatesApproved: true), CancellationToken.None);

        var spec = Assert.Single(_fake.Gates);
        Assert.Equal(Path.GetFullPath(worktree).TrimEnd('\\', '/'), Path.GetFullPath(spec.WorkingDirectory!).TrimEnd('\\', '/'), ignoreCase: true);
        Assert.Equal(GateStates.Passed, Assert.Single(review.Gates!).State);
        Assert.Equal(ReviewModes.Branch, review.Mode);
        Assert.Contains(review.Limitations, text => text.Contains("ambiente da tarefa", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Worktree_com_alteracao_fora_de_commit_recusa_as_verificacoes_e_nada_roda()
    {
        Repo();
        var worktree = TaskWorktree();
        File.WriteAllText(Path.Combine(worktree, "src", "a.ts"), "export const a = 99;\n");
        var (service, runner) = BuildWithCopies();
        var id = runner.Candidates(_project.Root).Single(gate => gate.Kind == "test").Id;

        var error = await Assert.ThrowsAsync<EngineException>(() => service.ReviewBranchAsync(_projectId, "main", "tarefa", worktree, new ReviewOptions(GateIds: [id], GatesApproved: true), CancellationToken.None));

        Assert.Equal("REVIEW_TASK_WORKTREE_DIRTY", error.Code);
        Assert.Empty(_fake.Gates);
    }

    [Fact]
    public async Task Worktree_noutra_ponta_que_a_branch_revisada_recusa_as_verificacoes()
    {
        Repo();
        var worktree = TaskWorktree();
        GitIn(_project.Root, "branch", "outra", "main");
        var (service, runner) = BuildWithCopies();
        var id = runner.Candidates(_project.Root).Single(gate => gate.Kind == "test").Id;

        var error = await Assert.ThrowsAsync<EngineException>(() => service.ReviewBranchAsync(_projectId, "main", "outra", worktree, new ReviewOptions(GateIds: [id], GatesApproved: true), CancellationToken.None));

        Assert.Equal("REVIEW_TASK_WORKTREE_NOT_AT_HEAD", error.Code);
        Assert.Empty(_fake.Gates);
    }

    [Fact]
    public async Task Pasta_que_nao_e_worktree_do_projeto_nunca_recebe_as_verificacoes()
    {
        Repo();
        TaskWorktree();
        var stranger = Path.Combine(Path.GetTempPath(), "spk-gates-" + Guid.NewGuid().ToString("N")[..8]);
        _folders.Add(stranger);
        Directory.CreateDirectory(stranger);
        GitIn(stranger, "init", "-q", "-b", "main");
        var (service, runner) = BuildWithCopies();
        var id = runner.Candidates(_project.Root).Single(gate => gate.Kind == "test").Id;

        var error = await Assert.ThrowsAsync<EngineException>(() => service.ReviewBranchAsync(_projectId, "main", "tarefa", stranger, new ReviewOptions(GateIds: [id], GatesApproved: true), CancellationToken.None));

        Assert.Equal("REVIEW_TASK_WORKTREE_INVALID", error.Code);
        Assert.Empty(_fake.Gates);
    }

    [Fact]
    public async Task Sem_autorizacao_a_branch_da_tarefa_nao_roda_nada_mesmo_com_o_ambiente()
    {
        Repo();
        var worktree = TaskWorktree();
        var (service, runner) = BuildWithCopies();
        var id = runner.Candidates(_project.Root).Single(gate => gate.Kind == "test").Id;

        var review = await service.ReviewBranchAsync(_projectId, "main", "tarefa", worktree, new ReviewOptions(GateIds: [id], GatesApproved: false), CancellationToken.None);

        Assert.Empty(_fake.Gates);
        Assert.Equal(GateStates.NotRun, Assert.Single(review.Gates!).State);
        Assert.Equal(ReviewVerdicts.Inconclusive, review.Verdict);
    }

    [Fact]
    public async Task Cancelar_no_meio_marca_a_verificacao_como_cancelada_e_as_outras_como_nao_rodadas()
    {
        Repo();
        using var cts = new CancellationTokenSource();
        _fake.Reply = _ => { cts.Cancel(); throw new OperationCanceledException(cts.Token); };
        var (_, runner) = Build();
        var ids = runner.Candidates(_project.Root).Select(gate => gate.Id).ToList();

        var results = await runner.RunAsync(_project.Root, ids, approved: true, cts.Token);

        Assert.Equal([GateStates.Cancelled, GateStates.NotRun, GateStates.NotRun], results.Select(result => result.State));
    }

    [Fact]
    public async Task Rodando_de_verdade_um_script_node_que_passa_e_outro_que_falha_com_o_codigo_de_saida()
    {
        _project.Write("package.json", "{\"scripts\":{\"test\":\"node -e \\\"console.log('tudo certo')\\\"\",\"build\":\"node -e \\\"console.error('quebrou aqui'); process.exit(3)\\\"\"}}");
        _project.Write("src/a.ts", "export const a = 1;\n");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        _projectId = _engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        _project.Write("src/a.ts", "export const a = 2;\n");
        var (service, runner) = Build(new SystemProcessRunner(), TimeSpan.FromSeconds(60));
        var ids = runner.Candidates(_project.Root).Select(gate => gate.Id).ToList();

        var review = await service.ReviewWorkingTreeAsync(_projectId, new ReviewOptions(GateIds: ids, GatesApproved: true), CancellationToken.None);

        var test = review.Gates!.Single(gate => gate.Kind == "test");
        var build = review.Gates!.Single(gate => gate.Kind == "build");
        Assert.Equal((GateStates.Passed, 0), (test.State, test.ExitCode));
        Assert.Contains("tudo certo", test.LogTail);
        Assert.Equal((GateStates.Failed, 3), (build.State, build.ExitCode));
        Assert.Contains("quebrou aqui", build.LogTail);
        Assert.Equal(ReviewVerdicts.Rejected, review.Verdict);
    }
}
