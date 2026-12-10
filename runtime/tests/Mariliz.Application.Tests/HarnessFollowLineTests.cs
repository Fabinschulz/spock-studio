using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Conformance;
using Mariliz.Application.TaskEnvironments;

namespace Mariliz.Application.Tests;

// BP-23, fatia 5b: a linha do harness do projeto. "Seguido" não existe aqui: o Spock não roda os gates do projeto.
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
