using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Conformance;
using Mariliz.Application.TaskEnvironments;

namespace Mariliz.Application.Tests;

// BP-23, fatias 5b e 5b2: a linha do harness do projeto. Só o lint do harness, rodado com autorização, mede alguma coisa; "seguido" não existe.
public sealed class HarnessFollowLineTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static ReviewRecord Record(ProjectHarnessReport? report) =>
        new(ReviewContract.Version, "rev-000000000001", "p-1", ReviewModes.WorkingTree, "main", null, null, null, At, At, ReviewVerdicts.Approved, "Resumo.",
            new ReviewCounts(1, 1, 0, 0, 0, 0, new Dictionary<string, int>()), [], [], [], [], [], [], [], null, null, null, null, null, null, report);

    private static ProjectHarness Harness(string state = "configured", bool specCycle = true, params string[] gates) =>
        new("p-1", state, state == "absent" ? [] : ["CLAUDE.md"], ["tlc"], ["verificador"], ["dotnet"], gates, false, specCycle, false);

    private static ReviewFile File(string path, string status = FileStatuses.Modified, string? oldPath = null) =>
        new(path, oldPath, status, 1, 0, true, null);

    private static string All(HarnessFollowLine line) => string.Join(' ', [line.Headline, .. line.Details, line.Notice]);

    private static void AssertNeverFollowed(HarnessFollowLine line)
    {
        var text = All(line);
        Assert.DoesNotContain("seguido", line.Headline.Replace("não seguido", "", StringComparison.OrdinalIgnoreCase), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("conferido", line.Headline, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(text, c => c is (char)0x2014 or (char)0x2013);
    }

    [Fact]
    public void Projeto_com_harness_e_nada_medido_e_nao_medido_e_diz_que_nao_rodou_os_gates()
    {
        var report = ProjectHarnessReport.Measure(Harness(gates: ["scripts/check_commit.py"]), [File("src/A.cs")]);

        var line = HarnessFollowLine.Of(Record(report));

        Assert.Equal(HarnessFollowStates.NotMeasured, line.State);
        Assert.Contains("não medido", line.Headline);
        var text = All(line);
        Assert.Contains("não rodou 1 gate do projeto (scripts/check_commit.py)", text);
        Assert.Contains("O diff não alterou nenhuma peça do harness", text);
        Assert.Contains("não alterou", text);
        Assert.Contains("não quer dizer que o harness do projeto foi seguido", line.Notice);
        AssertNeverFollowed(line);
    }

    [Fact]
    public void Apagar_uma_peca_do_harness_e_nao_seguido()
    {
        var report = ProjectHarnessReport.Measure(Harness(), [File("scripts/check_commit.py", FileStatuses.Deleted), File("src/A.cs")]);

        var line = HarnessFollowLine.Of(Record(report));

        Assert.Equal(HarnessFollowStates.NotFollowed, line.State);
        Assert.Contains("não seguido", line.Headline);
        Assert.Contains("scripts/check_commit.py", All(line));
        AssertNeverFollowed(line);
    }

    [Fact]
    public void Renomear_uma_peca_para_fora_do_harness_conta_como_apagada()
    {
        var report = ProjectHarnessReport.Measure(Harness(), [File("docs/antigo.md", FileStatuses.Renamed, oldPath: ".claude/rules/dotnet.md")]);

        Assert.Equal([".claude/rules/dotnet.md"], report.Removed);
        Assert.Equal(HarnessFollowStates.NotFollowed, HarnessFollowLine.Of(Record(report)).State);
    }

    [Fact]
    public void Editar_instrucao_ou_gate_e_dito_mas_nao_vira_nao_seguido()
    {
        var report = ProjectHarnessReport.Measure(Harness(), [File(".claude/CLAUDE.md"), File("tools/check_commit.py")]);

        var line = HarnessFollowLine.Of(Record(report));

        Assert.Equal(HarnessFollowStates.NotMeasured, line.State);
        Assert.Contains("alterou 2 peças do harness", All(line));
        Assert.Contains("o resultado dele não vale como medida", All(line));
    }

    [Fact]
    public void Ciclo_de_especificacao_diz_se_o_diff_deixou_rastro()
    {
        var with = HarnessFollowLine.Of(Record(ProjectHarnessReport.Measure(Harness(), [File(".specs/feat/spec.md", FileStatuses.Added)])));
        var without = HarnessFollowLine.Of(Record(ProjectHarnessReport.Measure(Harness(), [File("src/A.cs")])));

        Assert.Contains("deixou rastro em .specs/", All(with));
        Assert.Contains("não há rastro do ciclo de especificação", All(without));
        Assert.DoesNotContain(".specs/", All(HarnessFollowLine.Of(Record(ProjectHarnessReport.Measure(Harness(specCycle: false), [File("src/A.cs")])))));
    }

    [Fact]
    public void Projeto_sem_harness_diz_que_nao_ha_o_que_seguir()
    {
        var line = HarnessFollowLine.Of(Record(ProjectHarnessReport.Measure(Harness("absent", specCycle: false), [File("src/A.cs")])));

        Assert.Equal(HarnessFollowStates.NoHarness, line.State);
        Assert.Contains("não tem harness", line.Headline);
    }

    [Fact]
    public void Revisao_sem_a_leitura_do_harness_e_nao_medida()
    {
        var line = HarnessFollowLine.Of(Record(null));

        Assert.Equal(HarnessFollowStates.NotMeasured, line.State);
        Assert.Contains("não leu o harness do projeto", All(line));
        AssertNeverFollowed(line);
    }

    private static GateResult HarnessGate(string state, string script = "scripts/harness_lint.py") =>
        new($"harness:{script}", GateKinds.Harness, "python", $"python {script}", ".", "gate de lint do harness do projeto", state,
            state == GateStates.Passed ? 0 : state == GateStates.Failed ? 1 : null, 800, state switch
            {
                GateStates.Passed => "Terminou sem erro em 0,8 s.",
                GateStates.Failed => "Terminou com código 1 em 0,8 s.",
                _ => "Não rodou: faltou a sua autorização para executar o comando do projeto."
            }, null);

    private static ReviewRecord WithGates(ProjectHarnessReport report, params GateResult[] gates) => Record(report) with { Gates = gates };

    [Fact]
    public void Gate_do_harness_que_rodou_e_passou_e_o_unico_que_aparece_como_conferido_e_diz_o_que_ficou_sem_medir()
    {
        var report = ProjectHarnessReport.Measure(Harness(gates: ["scripts/harness_lint.py", "scripts/check_commit.py"]), [File("src/A.cs")]);

        var line = HarnessFollowLine.Of(WithGates(report, HarnessGate(GateStates.Passed)));

        Assert.Equal(HarnessFollowStates.GatesPassed, line.State);
        Assert.Contains("o gate de lint do harness passou", line.Headline);
        Assert.Contains("O resto não foi medido", line.Headline);
        var text = All(line);
        Assert.Contains("`python scripts/harness_lint.py` rodou com a sua autorização e passou", text);
        Assert.Contains("não rodou 1 gate do projeto (scripts/check_commit.py)", text);
        Assert.DoesNotContain("não rodou 2 gates", text);
        Assert.Contains("não quer dizer que o harness do projeto foi seguido", line.Notice);
        Assert.DoesNotContain(text, c => c is (char)0x2014 or (char)0x2013);
    }

    private const string Validator = ".claude/skills/tlc-spec-driven/scripts/validate_spec.py";

    private static GateResult SpecGate(string state) =>
        new("spec:pagamento", GateKinds.Spec, "python", $"python {Validator} .specs/features/pagamento", ".", "validação da especificação", state,
            state == GateStates.Passed ? 0 : state == GateStates.Failed ? 1 : null,
            800, state == GateStates.Passed ? "Terminou sem erro em 0,8 s." : state == GateStates.Failed ? "Terminou com código 1 em 0,8 s." : "Não rodou: faltou a sua autorização para executar o comando do projeto.", null);

    [Fact]
    public void Validacao_da_especificacao_que_passou_conta_como_gate_e_tira_o_validador_da_lista_de_nao_rodados()
    {
        var report = ProjectHarnessReport.Measure(Harness(gates: [Validator, "scripts/check_commit.py"]), [File("src/A.cs")]);

        var line = HarnessFollowLine.Of(WithGates(report, SpecGate(GateStates.Passed)));

        Assert.Equal(HarnessFollowStates.GatesPassed, line.State);
        Assert.Contains("a validação da especificação (validate_spec) passou", line.Headline);
        Assert.DoesNotContain("o gate de lint", line.Headline);
        var text = All(line);
        Assert.Contains("A validação da especificação `python", text);
        Assert.Contains("não rodou 1 gate do projeto (scripts/check_commit.py)", text);
        Assert.DoesNotContain(Validator + ")", text.Replace("`python " + Validator, ""));
        Assert.DoesNotContain(text, c => c is (char)0x2014 or (char)0x2013);
    }

    [Fact]
    public void Lint_e_especificacao_que_passaram_aparecem_juntos()
    {
        var report = ProjectHarnessReport.Measure(Harness(gates: ["scripts/harness_lint.py", Validator]), [File("src/A.cs")]);

        var line = HarnessFollowLine.Of(WithGates(report, HarnessGate(GateStates.Passed), SpecGate(GateStates.Passed)));

        Assert.Equal(HarnessFollowStates.GatesPassed, line.State);
        Assert.Contains("o gate de lint do harness e a validação da especificação (validate_spec) passaram", line.Headline);
    }

    [Fact]
    public void Especificacao_que_falhou_e_nao_seguido_mesmo_com_o_lint_passando()
    {
        var report = ProjectHarnessReport.Measure(Harness(gates: ["scripts/harness_lint.py", Validator]), [File("src/A.cs")]);

        var line = HarnessFollowLine.Of(WithGates(report, HarnessGate(GateStates.Passed), SpecGate(GateStates.Failed)));

        Assert.Equal(HarnessFollowStates.NotFollowed, line.State);
        Assert.Contains("a especificação não passou no validate_spec", line.Headline);
        Assert.Contains("falhou: Terminou com código 1", All(line));
    }

    [Fact]
    public void Especificacao_que_nao_rodou_nao_e_aprovacao()
    {
        var report = ProjectHarnessReport.Measure(Harness(gates: [Validator]), [File("src/A.cs")]);

        var line = HarnessFollowLine.Of(WithGates(report, SpecGate(GateStates.NotRun)));

        Assert.Equal(HarnessFollowStates.NotMeasured, line.State);
    }

    [Fact]
    public void Gate_do_harness_que_falhou_e_nao_seguido_com_o_motivo()
    {
        var report = ProjectHarnessReport.Measure(Harness(gates: ["scripts/harness_lint.py"]), [File("src/A.cs")]);

        var line = HarnessFollowLine.Of(WithGates(report, HarnessGate(GateStates.Failed)));

        Assert.Equal(HarnessFollowStates.NotFollowed, line.State);
        Assert.Contains("o gate de lint do harness falhou", line.Headline);
        Assert.Contains("falhou: Terminou com código 1", All(line));
        Assert.DoesNotContain("não rodou 1 gate do projeto", All(line));
    }

    [Theory]
    [InlineData(GateStates.NotRun)]
    [InlineData(GateStates.Blocked)]
    [InlineData(GateStates.Cancelled)]
    public void Gate_do_harness_que_nao_rodou_nao_e_aprovacao(string state)
    {
        var report = ProjectHarnessReport.Measure(Harness(gates: ["scripts/harness_lint.py"]), [File("src/A.cs")]);

        var line = HarnessFollowLine.Of(WithGates(report, HarnessGate(state)));

        Assert.Equal(HarnessFollowStates.NotMeasured, line.State);
        Assert.Contains("não rodou: Não rodou", All(line));
    }

    [Fact]
    public void Apagar_parte_do_harness_vale_mais_que_o_gate_ter_passado()
    {
        var report = ProjectHarnessReport.Measure(Harness(gates: ["scripts/harness_lint.py"]), [File(".claude/rules/dotnet.md", FileStatuses.Deleted)]);

        var line = HarnessFollowLine.Of(WithGates(report, HarnessGate(GateStates.Passed)));

        Assert.Equal(HarnessFollowStates.NotFollowed, line.State);
        Assert.Contains("a entrega apagou parte dele", line.Headline);
    }

    [Fact]
    public void Gate_que_nao_e_do_harness_nao_muda_a_linha()
    {
        var report = ProjectHarnessReport.Measure(Harness(), [File("src/A.cs")]);
        var test = new GateResult("test:.:dotnet", GateKinds.Test, "dotnet", "dotnet test", ".", "solução", GateStates.Passed, 0, 10, "ok", null);

        Assert.Equal(HarnessFollowStates.NotMeasured, HarnessFollowLine.Of(WithGates(report, test)).State);
    }

    [Theory]
    [InlineData(".claude/agents/a.md", true)]
    [InlineData(".claude/settings.local.json", false)]
    [InlineData(".claude/worktrees/x/y.md", false)]
    [InlineData("CLAUDE.md", true)]
    [InlineData(".husky/pre-commit", true)]
    [InlineData("scripts/harness-lint.py", true)]
    [InlineData(".specs/STATE.md", false)]
    [InlineData("src/Program.cs", false)]
    public void Quais_arquivos_sao_peca_do_harness(string path, bool expected) =>
        Assert.Equal(expected, ProjectHarnessDetector.IsHarnessFile(path));
}
