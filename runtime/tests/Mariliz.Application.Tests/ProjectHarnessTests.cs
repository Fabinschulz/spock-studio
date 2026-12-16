using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// BP-23: o harness que o projeto já tem precisa ser reconhecido pelo que está no disco, sem executar nada dele.
public sealed class ProjectHarnessTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly string _projectId;

    public ProjectHarnessTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
    }

    public void Dispose() => _project.Dispose();

    private ProjectHarness Detect() => ProjectHarnessDetector.Detect(_projectId, new LocalProjectFiles(_project.Root));

    [Fact]
    public void Projeto_sem_nada_e_sem_harness()
    {
        _project.Write("src/Program.cs", "class P {}\n");

        var harness = Detect();

        Assert.Equal("absent", harness.State);
        Assert.Empty(harness.Instructions);
        Assert.False(harness.Hooks);
        Assert.False(harness.SpecCycle);
        Assert.False(harness.ManagedBySpock);
    }

    [Fact]
    public void Projeto_com_instrucoes_skills_agentes_gates_e_ciclo_de_especificacao_esta_configurado()
    {
        _project.Write(".claude/CLAUDE.md", "# Regras do projeto\nSiga o ciclo.\n");
        _project.Write(".claude/skills/tlc-spec-driven/SKILL.md", "---\nname: tlc-spec-driven\n---\n");
        _project.Write(".claude/skills/tlc-spec-driven/scripts/check_commit.py", "print('ok')\n");
        _project.Write(".claude/skills/tlc-spec-driven/scripts/validate_spec.py", "print('ok')\n");
        _project.Write(".claude/skills/tlc-spec-driven/scripts/check-proofs.py", "print('ok')\n");
        _project.Write("scripts/harness_lint.py", "print('ok')\n");
        _project.Write(".claude/agents/verificador.md", "---\nname: verificador\n---\n");
        _project.Write(".claude/agents/README.md", "# Agentes\n");
        _project.Write(".claude/rules/dotnet.md", "Use async.\n");
        _project.Write(".specs/STATE.md", "# Estado\n");
        _project.Write(".claude/settings.json", """{"hooks":{"PreToolUse":[{"matcher":"Bash","hooks":[{"type":"command","command":"x"}]}]}}""");

        var harness = Detect();

        Assert.Equal("configured", harness.State);
        Assert.Equal([".claude/CLAUDE.md"], harness.Instructions);
        Assert.Equal(["tlc-spec-driven"], harness.Skills);
        Assert.Equal(["verificador"], harness.Agents);
        Assert.Equal(["dotnet"], harness.Rules);
        Assert.Equal(
            [".claude/skills/tlc-spec-driven/scripts/check-proofs.py", ".claude/skills/tlc-spec-driven/scripts/check_commit.py",
             ".claude/skills/tlc-spec-driven/scripts/validate_spec.py", "scripts/harness_lint.py"],
            harness.Gates);
        Assert.True(harness.Hooks);
        Assert.True(harness.SpecCycle);
    }

    [Fact]
    public void So_o_arquivo_de_instrucoes_e_minimo()
    {
        _project.Write("AGENTS.md", "Rode os testes antes de commitar.\n");

        var harness = Detect();

        Assert.Equal("minimal", harness.State);
        Assert.Equal(["AGENTS.md"], harness.Instructions);
        Assert.Empty(harness.Gates);
    }

    [Fact]
    public void Arquivo_de_instrucoes_vazio_nao_conta()
    {
        _project.Write("CLAUDE.md", "  \n\n");

        Assert.Equal("absent", Detect().State);
    }

    [Fact]
    public void Peca_solta_sem_instrucoes_e_minimo()
    {
        _project.Write(".claude/skills/uma/SKILL.md", "---\nname: uma\n---\n");

        var harness = Detect();

        Assert.Equal("minimal", harness.State);
        Assert.Equal(["uma"], harness.Skills);
    }

    [Fact]
    public void Settings_com_json_invalido_nao_derruba_a_deteccao()
    {
        _project.Write("CLAUDE.md", "regras\n");
        _project.Write(".claude/settings.json", "{ isto nao e json");

        var harness = Detect();

        Assert.Equal("minimal", harness.State);
        Assert.False(harness.Hooks);
    }

    [Fact]
    public void Hook_de_git_do_projeto_conta_como_gate()
    {
        _project.Write("CLAUDE.md", "regras\n");
        _project.Write(".husky/pre-commit", "npm test\n");

        var harness = Detect();

        Assert.Equal("configured", harness.State);
        Assert.Equal([".husky/pre-commit"], harness.Gates);
    }

    [Fact]
    public void Detectar_nao_escreve_nada_no_projeto()
    {
        _project.Write(".claude/CLAUDE.md", "regras\n");
        _project.Write(".claude/skills/uma/SKILL.md", "x\n");
        var before = _project.Fingerprint();

        Detect();

        Assert.Equal(before, _project.Fingerprint());
    }

    [Fact]
    public async Task O_metodo_do_protocolo_devolve_o_harness_do_projeto()
    {
        _project.Write(".claude/CLAUDE.md", "regras\n");
        var service = new TaskEnvironmentService(_workspace, new SystemProcessRunner(), new LocalProjectFilesFactory(), new LocalFileSystem(), _project.DataDir, new FakeClock());
        var handler = new TaskEnvironmentRequestHandler(service);
        var asked = new System.Text.Json.Nodes.JsonObject { ["projectId"] = _projectId };

        var result = await handler.HandleAsync(ProtocolMethods.TaskEnvironmentHarness, new RequestParams(asked), CancellationToken.None);

        var harness = result["harness"]!;
        Assert.Equal("minimal", (string)harness["state"]!);
        Assert.Equal(".claude/CLAUDE.md", (string)harness["instructions"]![0]!);
    }

    [Fact]
    public async Task Projeto_nao_autorizado_nao_e_lido()
    {
        var service = new TaskEnvironmentService(_workspace, new SystemProcessRunner(), new LocalProjectFilesFactory(), new LocalFileSystem(), _project.DataDir, new FakeClock());
        var handler = new TaskEnvironmentRequestHandler(service);
        var asked = new System.Text.Json.Nodes.JsonObject { ["projectId"] = "p-naoexiste0000" };

        await Assert.ThrowsAnyAsync<Exception>(() => handler.HandleAsync(ProtocolMethods.TaskEnvironmentHarness, new RequestParams(asked), CancellationToken.None));
    }

    [Fact]
    public async Task Fixture_de_contrato_do_harness_do_projeto()
    {
        _project.Write(".claude/CLAUDE.md", "regras\n");
        _project.Write(".claude/skills/tlc-spec-driven/SKILL.md", "x\n");
        _project.Write(".claude/skills/tlc-spec-driven/scripts/check_commit.py", "x\n");
        _project.Write(".claude/agents/verificador.md", "x\n");
        _project.Write(".claude/rules/dotnet.md", "x\n");
        _project.Write(".specs/STATE.md", "x\n");
        var service = new TaskEnvironmentService(_workspace, new SystemProcessRunner(), new LocalProjectFilesFactory(), new LocalFileSystem(), _project.DataDir, new FakeClock());
        var handler = new TaskEnvironmentRequestHandler(service);
        var asked = new System.Text.Json.Nodes.JsonObject { ["projectId"] = _projectId };
        var result = await handler.HandleAsync(ProtocolMethods.TaskEnvironmentHarness, new RequestParams(asked), CancellationToken.None);

        var text = result.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).Replace(_projectId, "p-000000000001").ReplaceLineEndings("\n");

        var path = ContractFiles.Path_("fixtures", "taskenv", "harness.json");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text + "\n");
            return;
        }

        Assert.True(text == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "taskenv.harness: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }
}
