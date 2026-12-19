using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Permissions;

/// <param name="Approvals">Quantas aprovações a regra deu sozinha (uma linha permission_rule.used por pausa).</param>
/// <param name="Actions">Quantas ações essas aprovações cobriram.</param>
/// <param name="LastUsedAt">O uso mais recente; nulo se a regra não foi usada no que foi lido.</param>
/// <param name="Skipped">Ações que a regra aprovou e que não executaram porque ela foi revogada antes.</param>
public sealed record PermissionRuleUsage(int Approvals, int Actions, DateTimeOffset? LastUsedAt, int Skipped);

/// <param name="Since">O registro mais antigo que a leitura alcançou; nulo se a auditoria estava vazia.</param>
/// <param name="Complete">Falso quando a leitura começou depois do primeiro registro (limite de linhas lidas ou arquivos antigos podados): a contagem vale só desde <paramref name="Since"/>.</param>
public sealed record PermissionRuleUsageReport(IReadOnlyDictionary<string, PermissionRuleUsage> ByRule, DateTimeOffset? Since, bool Complete);

// Conta o uso das regras a partir da auditoria que o motor já grava; não grava nada. Só entram as regras pedidas, do projeto pedido:
// o id da regra é único, mas o projeto confere de novo para que um registro de outro projeto nunca some aqui.
public static class PermissionRuleUsageCounter
{
    public static PermissionRuleUsageReport Count(IReadOnlyList<AuditRecord> records, string projectId, IReadOnlyCollection<string> ruleIds)
    {
        var wanted = ruleIds.ToHashSet(StringComparer.Ordinal);
        var counts = wanted.ToDictionary(id => id, _ => new Tally(), StringComparer.Ordinal);
        foreach (var record in records)
        {
            if (record.Action is not (AuditActions.PermissionRuleUsed or AuditActions.PermissionRuleSkipped)) continue;
            if (JsonRead.Text(record.Detail, "projectId") != projectId) continue;
            if (JsonRead.Text(record.Detail, "ruleId") is not { } ruleId || !counts.TryGetValue(ruleId, out var tally)) continue;
            if (record.Action == AuditActions.PermissionRuleUsed)
            {
                tally.Approvals++;
                tally.Actions += (record.Detail["actionIds"] as JsonArray)?.Count ?? 0;
                if (tally.LastUsedAt is null || record.At > tally.LastUsedAt) tally.LastUsedAt = record.At;
            }
            else
            {
                tally.Skipped++;
            }
        }

        var byRule = counts.ToDictionary(pair => pair.Key, pair => new PermissionRuleUsage(pair.Value.Approvals, pair.Value.Actions, pair.Value.LastUsedAt, pair.Value.Skipped),
            StringComparer.Ordinal);
        if (records.Count == 0) return new PermissionRuleUsageReport(byRule, null, true);
        var oldest = records.MinBy(record => record.Line)!;
        return new PermissionRuleUsageReport(byRule, oldest.At, oldest.Line <= 1);
    }

    private sealed class Tally
    {
        public int Approvals;
        public int Actions;
        public DateTimeOffset? LastUsedAt;
        public int Skipped;
    }
}
