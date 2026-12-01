using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Evaluation;

namespace Mariliz.Application.Tests;

public class ReviewScoringTests
{
    private static MeasuredFinding Det(string path, int? line, string rule = "QR-REL-002", string mode = "warning") => new(rule, path, line, mode, "deterministic");

    private static MeasuredFinding Model(string path, int? line) => new("QR-MOD-001", path, line, "warning", "model");

    private static MeasuredCase Defect(string id, string verdict, DefectLocation[] defects, params MeasuredFinding[] findings) =>
        new(id, false, defects, findings, verdict, 0, 0, null);

    private static MeasuredCase Control(string id, string verdict, params MeasuredFinding[] findings) =>
        new(id, true, [], findings, verdict, 0, 0, null);

    [Fact]
    public void Recall_conta_a_linha_exata_a_proxima_e_o_arquivo_separadamente()
    {
        var report = ReviewScoring.Score(
        [
            Defect("a", ReviewVerdicts.Rejected, [new("src/a.cs", 10)], Det("src/a.cs", 10)),
            Defect("b", ReviewVerdicts.ApprovedWithWarnings, [new("src/b.cs", 20)], Det("src/b.cs", 22)),
            Defect("c", ReviewVerdicts.ApprovedWithWarnings, [new("src/c.cs", 30)], Det("src/c.cs", 90)),
            Defect("d", ReviewVerdicts.Approved, [new("src/d.cs", 5)])
        ]);

        var all = report.Recall[0];
        Assert.Equal((4, 1, 2, 3), (all.Cases, all.LineHits, all.NearHits, all.FileHits));
        Assert.Equal((4, 1), (all.Defects, all.DefectsHit));
        Assert.Equal(1, report.DefectCasesRejected);
    }

    [Fact]
    public void Um_commit_com_varios_defeitos_conta_um_acerto_no_commit_e_cada_defeito_apontado()
    {
        var report = ReviewScoring.Score([Defect("a", ReviewVerdicts.Rejected, [new("x.cs", 1), new("x.cs", 50), new("y.cs", 7)], Det("x.cs", 50), Det("y.cs", 7))]);

        var all = report.Recall[0];
        Assert.Equal((1, 1), (all.Cases, all.LineHits));
        Assert.Equal((3, 2), (all.Defects, all.DefectsHit));
    }

    [Fact]
    public void Achado_informativo_nao_conta_como_apontamento()
    {
        var report = ReviewScoring.Score([Defect("a", ReviewVerdicts.Approved, [new("x.cs", 3)], Det("x.cs", 3, mode: "informative"))]);

        Assert.Equal((0, 0), (report.Recall[0].LineHits, report.Recall[0].FileHits));
        Assert.Equal(0, report.PointedInDefectCases);
    }

    [Fact]
    public void Separa_o_que_o_modelo_apontou_do_que_so_os_detectores_apontaram()
    {
        var report = ReviewScoring.Score(
        [
            Defect("a", ReviewVerdicts.ApprovedWithWarnings, [new("x.cs", 3)], Model("x.cs", 3)),
            Defect("b", ReviewVerdicts.ApprovedWithWarnings, [new("y.cs", 9)], Det("y.cs", 9))
        ]);

        Assert.Equal(2, report.Recall[0].LineHits);
        Assert.Equal(1, report.Recall[1].LineHits);
        Assert.Equal(1, report.Recall[2].LineHits);
    }

    [Fact]
    public void Precisao_historica_e_um_piso_e_so_conta_apontamentos_nos_commits_com_defeito()
    {
        var report = ReviewScoring.Score(
        [
            Defect("a", ReviewVerdicts.Rejected, [new("x.cs", 3)], Det("x.cs", 3), Det("x.cs", 40), Det("z.cs", null)),
            Control("c", ReviewVerdicts.ApprovedWithWarnings, Det("w.cs", 1))
        ]);

        Assert.Equal((3, 1), (report.PointedInDefectCases, report.PointedOnDefectLine));
    }

    [Fact]
    public void Controles_medem_o_alarme_e_a_reprovacao_sem_misturar_com_o_recall()
    {
        var report = ReviewScoring.Score(
        [
            Control("c1", ReviewVerdicts.Approved),
            Control("c2", ReviewVerdicts.ApprovedWithWarnings, Det("a.cs", 1)),
            Control("c3", ReviewVerdicts.Rejected, Det("b.cs", 2, rule: "QR-SEC-001", mode: "blocking")),
            Control("c4", ReviewVerdicts.Approved, Det("c.cs", 3, mode: "informative"))
        ]);

        var row = report.ControlFlags[0];
        Assert.Equal((4, 2, 1), (row.Controls, row.Flagged, row.Rejected));
        Assert.Equal(0, report.DefectCases);
        Assert.Equal(0, report.Recall[0].Cases);
    }

    [Fact]
    public void Revisao_que_nao_rodou_fica_fora_das_taxas_e_aparece_contada()
    {
        var failed = new MeasuredCase("raiz", false, [new("x.cs", 1)], [], null, 0, 0, "REVIEW_ROOT_COMMIT");

        var report = ScoreWith(failed, Defect("a", ReviewVerdicts.Rejected, [new("x.cs", 3)], Det("x.cs", 3)));

        Assert.Equal((1, 1), (report.DefectCases, report.NotRun));
        Assert.Equal(1, report.Recall[0].Cases);
    }

    private static MeasurementReport ScoreWith(params MeasuredCase[] cases) => ReviewScoring.Score(cases);

    [Fact]
    public void Por_regra_mostra_quantos_apontamentos_e_quantos_cairam_em_linha_corrigida_depois()
    {
        var report = ReviewScoring.Score(
        [
            Defect("a", ReviewVerdicts.Rejected, [new("x.cs", 3)], Det("x.cs", 3, rule: "QR-REL-001"), Det("x.cs", 70, rule: "QR-REL-001"), Det("x.cs", 3, rule: "QR-REL-002")),
            Control("c", ReviewVerdicts.ApprovedWithWarnings, Det("w.cs", 1, rule: "QR-REL-001"))
        ]);

        var first = report.Rules[0];
        Assert.Equal(("QR-REL-001", 3, 1), (first.RuleId, first.Pointed, first.OnDefectLine));
        Assert.Equal(("QR-REL-002", 1, 1), (report.Rules[1].RuleId, report.Rules[1].Pointed, report.Rules[1].OnDefectLine));
    }

    [Fact]
    public void Caminho_com_barra_invertida_vale_o_mesmo_e_o_custo_do_modelo_soma()
    {
        var report = ReviewScoring.Score(
        [
            new("a", false, [new("src/a.cs", 4)], [Det("src\\a.cs", 4)], ReviewVerdicts.Rejected, 100, 20, null),
            new("b", true, [], [], ReviewVerdicts.Approved, 50, 5, null)
        ]);

        Assert.Equal(1, report.Recall[0].LineHits);
        Assert.Equal((150, 25), (report.InputTokens, report.OutputTokens));
    }

    [Fact]
    public void Sem_nenhum_caso_as_taxas_dizem_nao_disponivel_em_vez_de_dividir_por_zero()
    {
        var report = ReviewScoring.Score([]);

        Assert.Equal("n/d", ReviewScoring.Percent(report.Recall[0].LineHits, report.Recall[0].Cases));
        Assert.Contains("n/d", ReviewScoring.ToMarkdown(report, "Medição"), StringComparison.Ordinal);
    }

    [Fact]
    public void O_relatorio_em_texto_traz_as_tres_medidas_com_o_que_cada_uma_significa()
    {
        var report = ReviewScoring.Score(
        [
            Defect("a", ReviewVerdicts.Rejected, [new("x.cs", 3)], Det("x.cs", 3)),
            Control("c", ReviewVerdicts.Approved)
        ]);

        var markdown = ReviewScoring.ToMarkdown(report, "Medição da revisão");

        Assert.Contains("## Recall", markdown, StringComparison.Ordinal);
        Assert.Contains("## Precisão histórica (piso)", markdown, StringComparison.Ordinal);
        Assert.Contains("## Alarme em controles (teto de falso positivo)", markdown, StringComparison.Ordinal);
        Assert.Contains("| todos os achados | 1 | 1 (100%)", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Diz_em_quantas_revisoes_o_modelo_rodou_e_por_que_nao_rodou_nas_outras()
    {
        var report = ReviewScoring.Score(
        [
            new("a", false, [new("x.cs", 1)], [], ReviewVerdicts.ApprovedWithWarnings, 10, 5, null, "used"),
            new("b", false, [new("y.cs", 1)], [], ReviewVerdicts.ApprovedWithWarnings, 0, 0, null, "MODEL_TIMEOUT"),
            new("c", true, [], [], ReviewVerdicts.ApprovedWithWarnings, 0, 0, null, "MODEL_TIMEOUT"),
            new("d", true, [], [], ReviewVerdicts.Approved, 0, 0, null)
        ]);

        Assert.Equal((3, 1), (report.ModelRequested, report.ModelUsed));
        Assert.Equal(("MODEL_TIMEOUT", 2), (report.ModelFailures![0].Code, report.ModelFailures[0].Cases));
        var markdown = ReviewScoring.ToMarkdown(report, "Medição");
        Assert.Contains("O modelo rodou em 1 de 3 revisões", markdown, StringComparison.Ordinal);
        Assert.Contains("MODEL_TIMEOUT em 2", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Se_o_modelo_nao_rodou_em_nenhuma_o_relatorio_avisa_que_os_numeros_nao_dizem_nada_sobre_ele()
    {
        var report = ReviewScoring.Score([new("a", false, [new("x.cs", 1)], [], ReviewVerdicts.ApprovedWithWarnings, 0, 0, null, "MODEL_UNAVAILABLE")]);

        var markdown = ReviewScoring.ToMarkdown(report, "Medição");

        Assert.Equal(0, report.ModelUsed);
        Assert.Contains("Nenhuma revisão usou o modelo", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Sem_modelo_pedido_o_relatorio_nao_fala_do_modelo()
    {
        var markdown = ReviewScoring.ToMarkdown(ReviewScoring.Score([new("a", false, [new("x.cs", 1)], [], ReviewVerdicts.Approved, 0, 0, null)]), "Medição");

        Assert.DoesNotContain("O modelo rodou", markdown, StringComparison.Ordinal);
    }
}