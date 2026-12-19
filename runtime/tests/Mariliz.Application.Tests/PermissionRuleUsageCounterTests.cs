using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Integrations;
using Mariliz.Application.Permissions;

namespace Mariliz.Application.Tests;

public class PermissionRuleUsageCounterTests
{
    private const string Project = "p-aaaaaaaaaaaa";
    private const string Rule = "rul-000000000001";
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static AuditRecord Used(int line, int days, string project = Project, string rule = Rule, params string[] actions) =>
        new(line, T0.AddDays(days), AuditActions.PermissionRuleUsed, new JsonObject
        {
            ["projectId"] = project, ["runId"] = "run-000000000001", ["ruleId"] = rule, ["actionIds"] = new JsonArray([.. actions.Select(id => (JsonNode)id)])
        });

    private static AuditRecord Skipped(int line, int days, string project = Project, string rule = Rule) =>
        new(line, T0.AddDays(days), AuditActions.PermissionRuleSkipped, new JsonObject
        {
            ["projectId"] = project, ["runId"] = "run-000000000001", ["ruleId"] = rule, ["actionId"] = "act-1"
        });

    private static PermissionRuleUsage UsageOf(PermissionRuleUsageReport report, string rule = Rule) => report.ByRule[rule];

    [Fact]
    public void Conta_aprovacoes_acoes_e_o_uso_mais_recente_da_regra()
    {
        var report = PermissionRuleUsageCounter.Count(
            [Used(1, 1, actions: ["a1"]), Used(2, 5, actions: ["a2", "a3"]), Used(3, 3, actions: ["a4"])], Project, [Rule]);

        Assert.Equal(new PermissionRuleUsage(3, 4, T0.AddDays(5), 0), UsageOf(report));
    }

    [Fact]
    public void Conta_as_puladas_por_revogacao_a_parte_dos_usos()
    {
        var report = PermissionRuleUsageCounter.Count([Used(1, 1, actions: ["a1"]), Skipped(2, 2), Skipped(3, 3)], Project, [Rule]);

        Assert.Equal(new PermissionRuleUsage(1, 1, T0.AddDays(1), 2), UsageOf(report));
    }

    [Fact]
    public void Nao_mistura_projetos_nem_regras_que_nao_foram_pedidas()
    {
        var report = PermissionRuleUsageCounter.Count(
            [Used(1, 1, "p-bbbbbbbbbbbb", Rule, "a1"), Used(2, 2, Project, "rul-000000000002", "a2"), Skipped(3, 3, "p-bbbbbbbbbbbb")], Project, [Rule]);

        Assert.Equal(new PermissionRuleUsage(0, 0, null, 0), UsageOf(report));
        Assert.Equal([Rule], report.ByRule.Keys);
    }

    [Fact]
    public void Ignora_outras_acoes_da_auditoria_e_linha_sem_lista_de_acoes_conta_a_aprovacao()
    {
        var odd = new AuditRecord(2, T0, AuditActions.PermissionRuleUsed, new JsonObject { ["projectId"] = Project, ["ruleId"] = Rule });
        var other = new AuditRecord(3, T0, AuditActions.PermissionRuleCreated, new JsonObject { ["projectId"] = Project, ["ruleId"] = Rule });

        var report = PermissionRuleUsageCounter.Count([Used(1, 0, actions: ["a1"]), odd, other], Project, [Rule]);

        Assert.Equal(new PermissionRuleUsage(2, 1, T0, 0), UsageOf(report));
    }

    [Fact]
    public void Cobertura_completa_quando_a_leitura_comeca_na_primeira_linha()
    {
        var report = PermissionRuleUsageCounter.Count([Used(1, 2, actions: ["a1"]), Used(2, 4, actions: ["a2"])], Project, [Rule]);

        Assert.True(report.Complete);
        Assert.Equal(T0.AddDays(2), report.Since);
    }

    [Fact]
    public void Cobertura_incompleta_quando_a_leitura_comeca_depois_da_primeira_linha()
    {
        var report = PermissionRuleUsageCounter.Count([Used(40, 7, actions: ["a1"]), Used(41, 9, actions: ["a2"])], Project, [Rule]);

        Assert.False(report.Complete);
        Assert.Equal(T0.AddDays(7), report.Since);
        Assert.Equal(2, UsageOf(report).Approvals);
    }

    [Fact]
    public void Auditoria_vazia_nao_tem_desde_quando_e_conta_zero()
    {
        var report = PermissionRuleUsageCounter.Count([], Project, [Rule]);

        Assert.Null(report.Since);
        Assert.True(report.Complete);
        Assert.Equal(new PermissionRuleUsage(0, 0, null, 0), UsageOf(report));
    }

    [Fact]
    public void O_desde_quando_vem_do_registro_mais_antigo_lido_de_qualquer_acao()
    {
        var unrelated = new AuditRecord(1, T0.AddDays(-3), AuditActions.PermissionRuleCreated, new JsonObject());

        var report = PermissionRuleUsageCounter.Count([unrelated, Used(2, 1, actions: ["a1"])], Project, [Rule]);

        Assert.Equal(T0.AddDays(-3), report.Since);
    }
}
