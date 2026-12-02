using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Permissions;

namespace Mariliz.Application.Workflows;

// A ponte entre as regras "sempre permitir" e as pausas de aprovação. Toda falha ao ler as regras vale como "sem regra":
// a pausa fica para a pessoa e a ação não executa.
internal sealed class RuleApproval(IPermissionRuleStore? rules, IAuditLog? audit)
{
    public RuleMatch? Find(RunJournal journal)
    {
        if (rules is null) return null;
        try
        {
            return RuleMatcher.Match(journal.ProjectId, journal.Actions, rules.List(journal.ProjectId));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    public void RecordUse(RunJournal journal, RuleMatch match)
    {
        foreach (var ruleId in match.RuleIds)
        {
            audit?.Record(AuditActions.PermissionRuleUsed, new JsonObject
            {
                ["projectId"] = journal.ProjectId,
                ["runId"] = journal.RunId,
                ["ruleId"] = ruleId,
                ["actionIds"] = new JsonArray(match.RuleByAction.Where(pair => pair.Value == ruleId).Select(pair => (JsonNode)pair.Key).ToArray())
            });
        }
    }

    // Conferida de novo na hora de executar: a regra pode ter sido revogada entre a aprovação e a escrita.
    public bool StillAllowed(RunJournal journal, JournalAction action)
    {
        if (action.ApprovedBy != ApprovalOrigins.Rule) return true;
        if (IsStillCovering(journal.ProjectId, action)) return true;
        audit?.Record(AuditActions.PermissionRuleSkipped, new JsonObject
        {
            ["projectId"] = journal.ProjectId,
            ["runId"] = journal.RunId,
            ["ruleId"] = action.RuleId,
            ["actionId"] = action.Id
        });
        return false;
    }

    private bool IsStillCovering(string projectId, JournalAction action)
    {
        if (rules is null || action.RuleId is null) return false;
        try
        {
            return RuleMatcher.RuleFor(projectId, action, [.. rules.List(projectId).Where(rule => rule.Id == action.RuleId)]) is not null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }
}
