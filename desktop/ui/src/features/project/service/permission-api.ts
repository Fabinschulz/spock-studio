import type { EngineClient } from '@/shared/api';
import {
  permissionRuleListSchema,
  permissionRuleRevokeResultSchema,
  type PermissionRuleListing
} from '@/shared/schema';

/** Só as regras ativas: o motor não lista as revogadas nem as que saíram da política. Cada uma traz o uso contado na auditoria. */
export async function readPermissionRules(client: EngineClient, projectId: string): Promise<PermissionRuleListing> {
  return client.request('permission.rule.list', { projectId }, permissionRuleListSchema);
}

/** Vale para as próximas pausas e também para a que a regra já aprovou e ainda não executou. */
export async function revokePermissionRule(client: EngineClient, projectId: string, ruleId: string): Promise<void> {
  await client.request('permission.rule.revoke', { projectId, ruleId }, permissionRuleRevokeResultSchema);
}
