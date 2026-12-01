using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Permissions;

// A pessoa cria e revoga as regras "sempre permitir" de um projeto. Só o que a política deixa permitir (PermissionPolicy) vira regra,
// e só a partir de uma aprovação que ela está vendo.
public sealed class PermissionRuleService(
    WorkspaceAuthorizer workspace, IPermissionRuleStore store, IClock clock, WorkflowService workflows, IAuditLog? audit = null)
{
    public const string ApprovalNotPending = "PERMISSION_APPROVAL_NOT_PENDING";

    // Só as que valem agora: revogadas e linhas fora da política não aparecem.
    public IReadOnlyList<PermissionRule> List(string projectId)
    {
        EnsureAuthorized(projectId);
        return [.. store.List(projectId).Where(PermissionPolicy.Applies).OrderBy(rule => rule.CreatedAt)];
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

        var candidate = new PermissionRule("rul-" + Guid.NewGuid().ToString("N")[..12], projectId, kind, scope, PermissionPolicy.CurrentVersion, clock.UtcNow, null);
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
