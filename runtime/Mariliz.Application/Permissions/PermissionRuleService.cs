using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;

namespace Mariliz.Application.Permissions;

// A pessoa cria e revoga as regras "sempre permitir" de um projeto. Só o que a política deixa permitir (PermissionPolicy) vira regra,
// e só a partir de uma aprovação que ela está vendo.
public sealed class PermissionRuleService(
    WorkspaceAuthorizer workspace, IPermissionRuleStore store, IClock clock, WorkflowService workflows, IAuditLog? audit = null, IAuditReader? auditReader = null)
{
    public const string ApprovalNotPending = "PERMISSION_APPROVAL_NOT_PENDING";

    // Só as que valem agora: revogadas e linhas fora da política não aparecem. O uso vem da auditoria; sem ela, ou se a leitura falhar,
    // a lista segue e o uso fica sem dado em vez de virar zero.
    public PermissionRuleListing List(string projectId)
    {
        EnsureAuthorized(projectId);
        var rules = store.List(projectId).Where(PermissionPolicy.Applies).OrderBy(rule => rule.CreatedAt).ToList();
        var report = ReadUsage(projectId, rules);
        return new PermissionRuleListing(
            [.. rules.Select(rule => new PermissionRuleView(rule, report?.ByRule.GetValueOrDefault(rule.Id)))],
            report?.Since, report?.Complete ?? true);
    }

    private PermissionRuleUsageReport? ReadUsage(string projectId, List<PermissionRule> rules)
    {
        if (auditReader is null) return null;
        try
        {
            return PermissionRuleUsageCounter.Count(auditReader.ReadAll(), projectId, [.. rules.Select(rule => rule.Id)]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    // Idempotente: o mesmo tipo já permitido neste projeto devolve a regra que existe.
    public PermissionRule Add(string projectId, string runId, string approvalId, string kind)
    {
        EnsureAuthorized(projectId);
        var scope = PermissionPolicy.ScopeFor(kind)
            ?? throw new EngineException(ProtocolErrorCodes.InvalidParams, "Este tipo de ação não pode ser sempre permitido.");
        var pending = workflows.PendingActions(projectId, runId, approvalId)
            ?? throw new EngineException(ApprovalNotPending, "Não há uma aprovação aberta com este identificador para esta execução.");
        if (!pending.Any(action => action.Status == JournalAction.Proposed && action.Kind == kind && PermissionPolicy.ScopeOf(action) == scope))
            throw new EngineException(ApprovalNotPending, "A aprovação aberta não tem uma ação deste tipo.");

        var candidate = new PermissionRule(Ids.New("rul-"), projectId, kind, scope, PermissionPolicy.CurrentVersion, clock.UtcNow, null);
        var (rule, created) = store.Activate(candidate);
        if (created)
        {
            audit?.Record(AuditActions.PermissionRuleCreated, new JsonObject
            {
                ["projectId"] = projectId, ["ruleId"] = rule.Id, ["kind"] = rule.Kind, ["scope"] = rule.Scope, ["runId"] = runId, ["approvalId"] = approvalId
            });
        }
        return rule;
    }

    // Vale para as próximas pausas e também para a que já foi aprovada pela regra e ainda não executou.
    public void Revoke(string projectId, string ruleId)
    {
        EnsureAuthorized(projectId);
        var revoked = store.Revoke(projectId, ruleId, clock.UtcNow)
            ?? throw new EngineException(ProtocolErrorCodes.InvalidParams, "Não há uma regra ativa com este identificador neste projeto.");
        audit?.Record(AuditActions.PermissionRuleRevoked, new JsonObject
        {
            ["projectId"] = projectId, ["ruleId"] = revoked.Id, ["kind"] = revoked.Kind, ["scope"] = revoked.Scope
        });
    }

    private void EnsureAuthorized(string projectId)
    {
        if (!workspace.IsAuthorized(projectId))
            throw EngineErrors.ProjectNotAuthorized();
    }
}
