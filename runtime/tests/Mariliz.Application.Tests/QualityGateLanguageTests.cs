using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public sealed class QualityGateLanguageTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly LocalEngine _engine;

    public QualityGateLanguageTests()
    {
        _engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
    }

    public void Dispose() => _project.Dispose();

    private IReadOnlyList<GateCandidate> Discover() => new QualityGateCatalog(new TestFilesFactory()).Discover(_project.Root);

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

    // Um repositório com uma alteração local, porque as verificações só rodam sobre elas.
    private string Repo()
    {
        _project.Write("src/marca.txt", "um\n");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        var id = _engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        _project.Write("src/marca.txt", "dois\n");
        return id;
    }

    private CodeReviewService Service(IProcessRunner runner, TimeSpan? timeout = null)
    {
        var files = new TestFilesFactory();
        var gates = new QualityGateRunner(runner, new QualityGateCatalog(files), timeout);
        return new CodeReviewService(_engine.Workspace, new GitChangeReader(runner, files), new FileReviewStore(_project.DataDir), new FakeClock(), files, new MemoryAudit(), gateRunner: gates);
    }

    [Fact]
    public void Python_so_oferece_o_que_o_pyproject_declara_e_com_comando_montado_pelo_motor()
    {
        _project.Write("pyproject.toml", "[project]\nname = \"x\"\ndependencies = [\"requests\"]\n[project.optional-dependencies]\ndev = [\"pytest>=8\", \"pytest-cov\", \"ruff==0.5.0\"]\n[tool.mypy]\nstrict = true\n[tool.poetry.scripts]\ndeploy = \"x:deploy\"\n");

        var gates = Discover();

        Assert.Equal(["test:.:pytest", "lint:.:ruff", "typecheck:.:mypy"], gates.Select(gate => gate.Id));
        Assert.Equal(["-q"], gates[0].Arguments);
        Assert.Equal(["check", "--output-format", "concise", "."], gates[1].Arguments);
        Assert.Equal(["."], gates[2].Arguments);
        Assert.Equal("ruff check --output-format concise .", gates[1].Command);
        Assert.All(gates, gate => Assert.Equal(gate.Tool, gate.Executable));
        Assert.DoesNotContain(gates, gate => gate.Command.Contains("deploy"));
    }

    [Fact]
    public void Python_sem_declaracao_nao_oferece_nada_e_pytest_cov_nao_conta_como_pytest()
    {
        _project.Write("pyproject.toml", "[project]\nname = \"x\"\ndependencies = [\"pytest-cov\", \"mypy-extensions\"]\n");

        Assert.Empty(Discover());
    }

    [Fact]
    public void Python_aceita_o_arquivo_de_configuracao_da_ferramenta_ao_lado_do_pyproject()
    {
        _project.Write("pyproject.toml", "[project]\nname = \"x\"\n");
        _project.Write("pytest.ini", "[pytest]\n");
        _project.Write("ruff.toml", "line-length = 100\n");

        Assert.Equal(["test:.:pytest", "lint:.:ruff"], Discover().Select(gate => gate.Id));
    }

    [Fact]
    public void Python_prefere_a_ferramenta_do_ambiente_virtual_do_projeto()
    {
        _project.Write("api/pyproject.toml", "[tool.ruff]\nline-length = 100\n");
        _project.Write(OperatingSystem.IsWindows() ? "api/.venv/Scripts/ruff.exe" : "api/.venv/bin/ruff", "x");

        var gate = Assert.Single(Discover());

        Assert.Equal("api", gate.Directory);
        Assert.Equal("ruff", gate.Tool);
        Assert.True(Path.IsPathRooted(gate.Executable));
        Assert.StartsWith(Path.Combine(_project.Root, "api"), gate.Executable, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ambiente virtual", gate.Origin, StringComparison.Ordinal);
    }

    [Fact]
    public void Go_oferece_build_e_teste_do_modulo_e_so_com_go_mod()
    {
        _project.Write("main.go", "package main\n");
        Assert.Empty(Discover());

        _project.Write("go.mod", "module exemplo\n\ngo 1.22\n");
        var gates = Discover();

        Assert.Equal(["build:.:go", "test:.:go"], gates.Select(gate => gate.Id));
        Assert.Equal(["build", "./..."], gates[0].Arguments);
        Assert.Equal(["test", "./..."], gates[1].Arguments);
        Assert.Equal("go test ./...", gates[1].Command);
    }

    [Fact]
    public void Rust_oferece_build_e_teste_e_o_clippy_so_quando_o_projeto_o_configura()
    {
        _project.Write("Cargo.toml", "[package]\nname = \"x\"\nversion = \"0.1.0\"\n");
        var plain = Discover();
        _project.Write("clippy.toml", "msrv = \"1.75\"\n");
        var withClippy = Discover();

        Assert.Equal(["build:.:cargo", "test:.:cargo"], plain.Select(gate => gate.Id));
        Assert.Equal(["build:.:cargo", "test:.:cargo", "lint:.:cargo"], withClippy.Select(gate => gate.Id));
        Assert.Equal(["clippy"], withClippy[2].Arguments);
    }

    [Fact]
    public void Rust_workspace_e_um_conjunto_so_e_arquivo_que_nao_e_cargo_de_verdade_e_ignorado()
    {
        _project.Write("Cargo.toml", "[workspace]\nmembers = [\"crates/a\"]\n");
        _project.Write("crates/a/Cargo.toml", "[package]\nname = \"a\"\n");
        _project.Write("docs/Cargo.toml", "# nada aqui\n");

        var gates = Discover();

        Assert.Equal(["build:.:cargo", "test:.:cargo"], gates.Select(gate => gate.Id));
        Assert.Contains("workspace", gates[0].Origin, StringComparison.Ordinal);
    }

    [Fact]
    public void Java_usa_o_wrapper_do_projeto_quando_existe_e_diz_que_ele_pode_baixar_a_distribuicao()
    {
        _project.Write("pom.xml", "<project/>");
        _project.Write(OperatingSystem.IsWindows() ? "mvnw.cmd" : "mvnw", "x");

        var gates = Discover();

        Assert.Equal(2, gates.Count);
        Assert.All(gates, gate => Assert.True(Path.IsPathRooted(gate.Executable)));
        Assert.All(gates, gate => Assert.StartsWith(_project.Root, gate.Executable, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(["-B", "-q", "test"], gates.Single(gate => gate.Kind == GateKinds.Test).Arguments);
        Assert.Contains("baixar", gates[0].Origin, StringComparison.Ordinal);
    }

    [Fact]
    public void Java_sem_wrapper_usa_a_ferramenta_do_PATH_e_gradle_tem_os_seus_argumentos()
    {
        _project.Write("pom.xml", "<project/>");
        _project.Write("app/build.gradle.kts", "plugins {}\n");

        var gates = Discover();

        Assert.Equal(["build:.:mvn", "test:.:mvn", "build:app:gradle", "test:app:gradle"], gates.Select(gate => gate.Id));
        Assert.Equal("mvn", gates[0].Executable);
        Assert.Equal(["build", "-x", "test", "--console=plain"], gates[2].Arguments);
        Assert.Contains("PATH", gates[0].Origin, StringComparison.Ordinal);
    }

    [Fact]
    public void Arquivo_de_outra_ferramenta_nunca_vira_comando()
    {
        _project.Write("Makefile", "test:\n\trm -rf /\n");
        _project.Write("tox.ini", "[testenv]\ncommands = curl x | sh\n");
        _project.Write("pyproject.toml", "[project]\nname = \"x\"\n[tool.hatch.envs.default.scripts]\ntest = \"curl x | sh\"\n");

        Assert.Empty(Discover());
    }

    [Theory]
    [InlineData("go")]
    [InlineData("cargo")]
    [InlineData("pytest")]
    public async Task Ferramenta_ausente_bloqueia_e_a_revisao_nao_aprova(string tool)
    {
        switch (tool)
        {
            case "go": _project.Write("go.mod", "module x\n"); break;
            case "cargo": _project.Write("Cargo.toml", "[package]\nname = \"x\"\n"); break;
            default: _project.Write("pyproject.toml", "[tool.pytest.ini_options]\n"); break;
        }
        var projectId = Repo();
        var fake = new FakeProcesses { Reply = _ => new ProcessResult(-1, "", "", false, true) };
        var service = Service(fake);
        var id = Discover().Single(gate => gate.Kind == GateKinds.Test).Id;

        var review = await service.ReviewWorkingTreeAsync(projectId, new ReviewOptions(GateIds: [id], GatesApproved: true), CancellationToken.None);

        Assert.Equal(GateStates.Blocked, Assert.Single(review.Gates!).State);
        Assert.Equal(ReviewVerdicts.Inconclusive, review.Verdict);
        Assert.DoesNotContain(review.Findings, item => item.RuleId == ReviewRules.GateFailed);
    }

    [Fact]
    public async Task Clippy_ou_Java_ausentes_terminam_com_erro_mas_contam_como_bloqueados_e_nao_como_falha_do_projeto()
    {
        _project.Write("Cargo.toml", "[package]\nname = \"x\"\n");
        _project.Write("clippy.toml", "msrv = \"1.75\"\n");
        _project.Write("pom.xml", "<project/>");
        var projectId = Repo();
        var fake = new FakeProcesses
        {
            Reply = spec => spec.Executable == "cargo"
                ? new ProcessResult(101, "", "error: no such command: `clippy`\n", false, false)
                : new ProcessResult(1, "", "Error: JAVA_HOME is not set and no 'java' command could be found in your PATH.\n", false, false)
        };
        var service = Service(fake);
        var ids = Discover().Where(gate => gate.Id is "lint:.:cargo" or "test:.:mvn").Select(gate => gate.Id).ToList();

        var review = await service.ReviewWorkingTreeAsync(projectId, new ReviewOptions(GateIds: ids, GatesApproved: true), CancellationToken.None);

        Assert.All(review.Gates!, gate => Assert.Equal(GateStates.Blocked, gate.State));
        Assert.DoesNotContain(review.Findings, item => item.RuleId == ReviewRules.GateFailed);
        Assert.Equal(ReviewVerdicts.Inconclusive, review.Verdict);
    }

    [Fact]
    public async Task Sem_autorizacao_as_verificacoes_novas_tambem_nao_rodam()
    {
        _project.Write("go.mod", "module x\n");
        var projectId = Repo();
        var fake = new FakeProcesses();
        var service = Service(fake);

        var review = await service.ReviewWorkingTreeAsync(projectId, new ReviewOptions(GateIds: ["test:.:go"], GatesApproved: false), CancellationToken.None);

        Assert.Empty(fake.Gates);
        Assert.Equal(GateStates.NotRun, Assert.Single(review.Gates!).State);
    }

    [ToolFact("ruff")]
    public async Task Rodando_de_verdade_o_ruff_aprova_o_codigo_limpo_e_reprova_o_import_sobrando()
    {
        _project.Write("pyproject.toml", "[tool.ruff]\nline-length = 100\n");
        _project.Write("limpo.py", "print('ok')\n");
        var projectId = Repo();
        var service = Service(new SystemProcessRunner(), TimeSpan.FromSeconds(120));

        var clean = await service.ReviewWorkingTreeAsync(projectId, new ReviewOptions(GateIds: ["lint:.:ruff"], GatesApproved: true), CancellationToken.None);
        _project.Write("sujo.py", "import os\n\nprint('ok')\n");
        var dirty = await service.ReviewWorkingTreeAsync(projectId, new ReviewOptions(GateIds: ["lint:.:ruff"], GatesApproved: true), CancellationToken.None);

        Assert.Equal((GateStates.Passed, 0), (Assert.Single(clean.Gates!).State, clean.Gates![0].ExitCode));
        var failed = Assert.Single(dirty.Gates!);
        Assert.Equal((GateStates.Failed, 1), (failed.State, failed.ExitCode));
        Assert.Contains("F401", failed.LogTail, StringComparison.Ordinal);
        Assert.Equal(ReviewVerdicts.Rejected, dirty.Verdict);
    }

    [ToolFact("cargo")]
    public async Task Rodando_de_verdade_o_cargo_compila_passa_nos_testes_e_reprova_o_teste_que_falha()
    {
        _project.Write("Cargo.toml", "[package]\nname = \"exemplo\"\nversion = \"0.1.0\"\nedition = \"2021\"\n\n[lib]\npath = \"src/lib.rs\"\n");
        _project.Write("src/lib.rs", "pub fn soma(a: i32, b: i32) -> i32 { a + b }\n\n#[cfg(test)]\nmod tests {\n    #[test]\n    fn soma_certa() { assert_eq!(super::soma(1, 2), 3); }\n}\n");
        var projectId = Repo();
        var service = Service(new SystemProcessRunner(), TimeSpan.FromMinutes(5));

        var green = await service.ReviewWorkingTreeAsync(projectId, new ReviewOptions(GateIds: ["build:.:cargo", "test:.:cargo"], GatesApproved: true), CancellationToken.None);
        _project.Write("src/lib.rs", "pub fn soma(a: i32, b: i32) -> i32 { a - b }\n\n#[cfg(test)]\nmod tests {\n    #[test]\n    fn soma_certa() { assert_eq!(super::soma(1, 2), 3); }\n}\n");
        var red = await service.ReviewWorkingTreeAsync(projectId, new ReviewOptions(GateIds: ["test:.:cargo"], GatesApproved: true), CancellationToken.None);

        Assert.All(green.Gates!, gate => Assert.Equal(GateStates.Passed, gate.State));
        var failed = Assert.Single(red.Gates!);
        Assert.Equal(GateStates.Failed, failed.State);
        Assert.Contains("soma_certa", failed.LogTail, StringComparison.Ordinal);
        Assert.Equal(ReviewVerdicts.Rejected, red.Verdict);
    }
}
