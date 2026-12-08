using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Conformance;

namespace Mariliz.Application.Tests;

// Fatia 3 da conformidade: o texto da linha do relatório para cada estado. Falha e "não rodou" nunca soam como aprovação.
public sealed class ConformanceLineTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private static ReviewRecord Record(ConformanceReport? conformance, IReadOnlyList<ModelRun>? runs = null) =>
        new(ReviewContract.Version, "rev-000000000001", "p-1", ReviewModes.WorkingTree, "main", null, null, null, At, At, ReviewVerdicts.Approved, "Resumo.",
            new ReviewCounts(1, 1, 0, 0, 0, 0, new Dictionary<string, int>()), [], [], [], [], [], [], [], runs, null, null, null, null, conformance);

    private static ModelRun Run(string state, int accepted = 0, int discarded = 0, string? failure = null) =>
        new("conformance", state, state == ModelRunStates.Skipped ? null : "modelo", null, null, 10, 5, accepted, discarded, failure);

    private static ConformanceFinding Found(string rule = "QR-REL-001") =>
        new(rule, "tratada, registrada ou repassada", "src/a.js", 2, "x", "Falha descartada", "O catch descarta o erro.");

    private static ConformanceReport Report(ModelRun run, IReadOnlyList<ConformanceFinding>? findings = null, IReadOnlyList<string>? sent = null, int notApplicable = 0,
        IReadOnlyList<RubricOmission>? omissions = null) =>
        new(run, findings ?? [], sent ?? [], notApplicable, omissions ?? []);

    private static string All(ConformanceLine line) => string.Join(' ', [line.Headline, .. line.Details, line.Notice]);

    private static void AssertNeverApproval(ConformanceLine line)
    {
        var text = All(line);
        Assert.DoesNotContain("conforme", line.Headline, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("aprovad", line.Headline, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(text, c => c is (char)0x2014 or (char)0x2013);
    }

    [Fact]
    public void Sem_a_conformidade_pedida_diz_que_nao_foi_verificada_em_vez_de_omitir()
    {
        var line = ConformanceLine.Of(Record(null));

        Assert.Equal(ConformanceStates.NotChecked, line.State);
        Assert.Contains("não verificada", line.Headline);
        Assert.Contains("não foi pedida nesta revisão", string.Join(' ', line.Details));
        AssertNeverApproval(line);
    }

    [Fact]
    public void Revisao_por_modelo_sem_a_conformidade_pedida_continua_nao_verificada()
    {
        var review = new ModelRun("review", ModelRunStates.Used, "modelo", null, null, 10, 5, 0, 0, null);

        var line = ConformanceLine.Of(Record(null, [review]));

        Assert.Equal(ConformanceStates.NotChecked, line.State);
        Assert.Contains("não foi pedida nesta revisão", string.Join(' ', line.Details));
    }

    [Fact]
    public void Pedida_sem_provedor_configurado_e_nao_rodou_e_diz_o_motivo()
    {
        var line = ConformanceLine.Of(Record(Report(Run(ModelRunStates.Skipped, failure: ConformanceFailureCodes.ModelNotConfigured))));

        Assert.Equal(ConformanceStates.NotRun, line.State);
        Assert.Contains("nenhum provedor de IA está configurado", string.Join(' ', line.Details));
        AssertNeverApproval(line);
    }

    [Fact]
    public void Rodou_sem_achado_conta_as_regras_e_nao_diz_conforme()
    {
        var report = Report(Run(ModelRunStates.Used), sent: ["mariliz.rule.general", "QR-REL-001"]);

        var line = ConformanceLine.Of(Record(report));

        Assert.Equal(ConformanceStates.Ran, line.State);
        Assert.Contains("não apontou quebra", line.Headline);
        Assert.Contains("2 regras ou skills usadas", string.Join(' ', line.Details));
        Assert.Contains("0 achados aceitos e 0 descartados", string.Join(' ', line.Details));
        AssertNeverApproval(line);
    }

    [Fact]
    public void Rodou_com_achados_conta_os_aceitos_e_os_descartados()
    {
        var report = Report(Run(ModelRunStates.Used, accepted: 1, discarded: 3), [Found()], ["QR-REL-001"]);

        var line = ConformanceLine.Of(Record(report));

        Assert.Equal(ConformanceStates.Ran, line.State);
        Assert.Contains("1 possível quebra de regra, a conferir", line.Headline);
        var details = string.Join(' ', line.Details);
        Assert.Contains("1 regra ou skill usada", details);
        Assert.Contains("1 achado aceito e 3 descartados por não citarem a regra ou uma linha adicionada do diff", details);
        AssertNeverApproval(line);
    }

    [Fact]
    public void Falha_do_modelo_e_nao_rodou_e_diz_que_nao_e_aprovacao()
    {
        var report = Report(Run(ModelRunStates.Failed, failure: "MODEL_RESPONSE_INVALID"), sent: ["QR-REL-001"]);

        var line = ConformanceLine.Of(Record(report));

        Assert.Equal(ConformanceStates.NotRun, line.State);
        Assert.Contains("não rodou, o modelo falhou", line.Headline);
        Assert.Contains("MODEL_RESPONSE_INVALID", string.Join(' ', line.Details));
        Assert.Contains("não é aprovação", string.Join(' ', line.Details));
        AssertNeverApproval(line);
    }

    [Fact]
    public void Pulada_por_rubrica_vazia_diz_que_nao_havia_contra_o_que_conferir()
    {
        var report = Report(Run(ModelRunStates.Skipped, failure: ConformanceFailureCodes.RubricEmpty));

        var line = ConformanceLine.Of(Record(report));

        Assert.Equal(ConformanceStates.NotRun, line.State);
        Assert.Contains("não rodou", line.Headline);
        Assert.Contains("não havia contra o que conferir", string.Join(' ', line.Details));
        AssertNeverApproval(line);
    }

    [Fact]
    public void Pulada_por_regras_que_nao_se_aplicam_nao_repete_a_contagem()
    {
        var report = Report(Run(ModelRunStates.Skipped, failure: ConformanceFailureCodes.RubricNotApplicable), notApplicable: 4);

        var line = ConformanceLine.Of(Record(report));

        Assert.Equal(ConformanceStates.NotRun, line.State);
        var details = string.Join(' ', line.Details);
        Assert.Contains("Nenhuma regra ou skill vale para os arquivos alterados", details);
        Assert.DoesNotContain("4 regras", details);
    }

    [Fact]
    public void Regras_fora_da_rubrica_aparecem_separadas_por_quem_editou_e_outros_motivos()
    {
        RubricOmission Omit(string reason) => new("mariliz.rule." + reason, "Regra", ".claude/rules/x.md", reason);
        var report = Report(Run(ModelRunStates.Used), sent: ["QR-REL-001"], notApplicable: 2,
            omissions: [Omit(RubricOmissionReasons.Modified), Omit(RubricOmissionReasons.Kept), Omit(RubricOmissionReasons.Missing)]);

        var details = string.Join(' ', ConformanceLine.Of(Record(report)).Details);

        Assert.Contains("2 regras ou skills não se aplicam aos arquivos alterados", details);
        Assert.Contains("2 regras ou skills do Harness ficaram fora da rubrica porque a pessoa as editou ou manteve a própria versão", details);
        Assert.Contains("1 outra regra ou skill ficou fora da rubrica", details);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ModelRunStates.Used)]
    [InlineData(ModelRunStates.Failed)]
    [InlineData(ModelRunStates.Skipped)]
    public void O_aviso_do_que_a_conformidade_mede_vai_em_todo_estado(string? state)
    {
        var report = state is null ? null : Report(Run(state, failure: state == ModelRunStates.Used ? null : ConformanceFailureCodes.RubricEmpty));

        var notice = ConformanceLine.Of(Record(report)).Notice;

        Assert.Contains("regras e skills do Harness gravadas neste projeto", notice);
        Assert.Contains("as que a pessoa não editou", notice);
        Assert.Contains("regras QR-* que o projeto declarou", notice);
        Assert.Contains("Não mede a qualidade das regras", notice);
        Assert.Contains("não verifica se o agente entendeu o pedido", notice);
        Assert.Contains("hipótese de um modelo conferida contra o diff", notice);
        Assert.Contains("nunca bloqueia o veredito", notice);
    }
}
