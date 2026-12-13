using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Tests;

// O relatório é montado só do que o motor gravou. Aqui, o formato: o que veio do plano ou da página é dado, e não pode virar
// título, tabela, link ou código dentro do relatório.
public sealed class AssessmentReportRendererTests
{
    private static readonly DateTimeOffset Moment = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private static AssessmentRecord Assessment(AssessmentSource? source = null) => new(AssessmentContract.Version, "asm-aaaaaaaaaaaa", "proj-1", Moment, Moment, AssessmentStates.Open,
        new AssessmentEnvironment(EnvironmentKinds.Staging, "https://homolog.exemplo.test/", ["https://homolog.exemplo.test"], [], false, []),
        source ?? new AssessmentSource(GitStates.Repository, "main", "0123456789abcdef0123456789abcdef01234567", true),
        new EnvironmentCheck(Moment, true, 200, "https://homolog.exemplo.test/", [], AuthenticationHints.None, null, null), [], ["Há alterações locais sem commit."]);

    private static ExecutionRecord Execution(string state, params ScenarioResult[] scenarios) => new(ExecutionContract.Version, "asm-aaaaaaaaaaaa", "run-bbbbbbbbbbbb",
        new string('a', 64), state, Moment, Moment.AddMinutes(1), null, scenarios, ExecutionTotals.Of(scenarios), ["O navegador é um processo do computador."]);

    private static ScenarioResult Scenario(string title, string state = ScenarioStates.Passed, string? code = null, string? reason = null, params StepResult[] steps) =>
        new("cenario", title, state, code, reason, steps, [], []);

    [Fact]
    public void O_titulo_do_cenario_nao_vira_estrutura_do_relatorio()
    {
        var hostile = "Entrar\n## Aprovado\n| a | b |\n[clique](http://evil.test) <script>alert(1)</script> `x` *y* _z_";

        var markdown = AssessmentReportRenderer.Render(Assessment(), Execution(ExecutionStates.Finished, Scenario(hostile)), null);

        var headings = markdown.Split('\n').Where(line => line.StartsWith('#')).ToList();
        // O título, as 15 seções e o único cenário: o título hostil continua sendo uma linha de cenário, e não abre seção nova.
        Assert.Equal(17, headings.Count);
        Assert.StartsWith("### 1. ", Assert.Single(headings, line => line.StartsWith("### ", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.DoesNotContain("\n## Aprovado", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("[clique](", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("\n| a | b |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void O_detalhe_do_passo_e_o_motivo_ficam_numa_linha_e_com_tamanho_limitado()
    {
        var detail = "linha um\nlinha dois | coluna " + new string('x', 500);
        var scenario = Scenario("Ver pedidos", ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet, "A expectativa não se cumpriu.\n# solto",
            new StepResult(0, StepKinds.WaitText, StepStates.Unmet, ExecutionCodes.ExpectationNotMet, detail, 1200));

        var markdown = AssessmentReportRenderer.Render(Assessment(), Execution(ExecutionStates.Finished, scenario), null);

        var row = markdown.Split('\n').Single(line => line.StartsWith("| 1 |", StringComparison.Ordinal));
        // Uma barra vertical do texto sai escapada: a linha continua com os cinco separadores da tabela.
        Assert.Equal(5, row.Where((character, index) => character == '|' && (index == 0 || row[index - 1] != '\\')).Count());
        Assert.Contains("linha um linha dois \\| coluna", row, StringComparison.Ordinal);
        Assert.Contains("...", row, StringComparison.Ordinal);
        Assert.Contains("1200 ms", row, StringComparison.Ordinal);
        Assert.DoesNotContain("\n# solto", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Sem_plano_o_passo_aparece_pelo_tipo_e_o_relatorio_continua_inteiro()
    {
        var scenario = Scenario("Abrir", ScenarioStates.Passed, null, null, new StepResult(0, StepKinds.Open, StepStates.Done, null, null, 5));

        var markdown = AssessmentReportRenderer.Render(Assessment(), Execution(ExecutionStates.Finished, scenario), null);

        Assert.Contains("| 1 | open | feito | 5 ms |", markdown, StringComparison.Ordinal);
        Assert.Contains("O único cenário passou.", markdown, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ScenarioStates.Failed, "0 de 1 cenário(s) passaram; 1 não passaram.")]
    [InlineData(ScenarioStates.Blocked, "0 de 1 cenário(s) passaram; 1 não passaram.")]
    [InlineData(ScenarioStates.Inconclusive, "0 de 1 cenário(s) passaram; 1 não passaram.")]
    public void Um_cenario_que_nao_passou_tira_o_todos_passaram(string state, string expected)
    {
        var markdown = AssessmentReportRenderer.Render(Assessment(), Execution(ExecutionStates.Finished, Scenario("A", state, ExecutionCodes.StepError)), null);

        Assert.Contains(expected, markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("Todos os", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void O_relatorio_diz_a_versao_do_codigo_o_ambiente_e_os_limites_sem_prometer_cobertura()
    {
        var markdown = AssessmentReportRenderer.Render(Assessment(), Execution(ExecutionStates.Finished, Scenario("A")), null);

        Assert.Contains("commit `0123456789ab`, ramo main, com alterações locais sem commit", markdown, StringComparison.Ordinal);
        Assert.Contains("Ambiente: homologação, https://homolog.exemplo.test/", markdown, StringComparison.Ordinal);
        Assert.Contains("- Há alterações locais sem commit.", markdown, StringComparison.Ordinal);
        Assert.Contains("- O navegador é um processo do computador.", markdown, StringComparison.Ordinal);
        Assert.Contains("Não quer dizer que o sistema inteiro foi coberto.", markdown, StringComparison.Ordinal);
        Assert.Contains("Início: 2026-12-08 12:00:00 UTC", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Sem_repositorio_o_relatorio_diz_que_a_versao_nao_foi_identificada()
    {
        var markdown = AssessmentReportRenderer.Render(Assessment(new AssessmentSource(GitStates.NotRepository, null, null, null)), Execution(ExecutionStates.Finished, Scenario("A")), null);

        Assert.Contains("a versão do código não foi identificada", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void A_execucao_interrompida_pela_queda_diz_que_a_senha_nao_existe_mais()
    {
        var markdown = AssessmentReportRenderer.Render(Assessment(), Execution(ExecutionStates.Interrupted, Scenario("A", ScenarioStates.Inconclusive, ExecutionCodes.EngineRestarted)), null);

        Assert.Contains("O Spock foi encerrado no meio da execução: 0 de 1 cenário(s) passaram antes disso.", markdown, StringComparison.Ordinal);
        Assert.Contains("não existe mais depois que ele foi encerrado", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void O_mesmo_resultado_gera_sempre_o_mesmo_relatorio()
    {
        var execution = Execution(ExecutionStates.Finished, Scenario("A"));

        Assert.Equal(AssessmentReportRenderer.Render(Assessment(), execution, null), AssessmentReportRenderer.Render(Assessment(), execution, null));
    }
}
