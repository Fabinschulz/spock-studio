import type { EngineClient } from '@/shared/api';
import { permissionRuleListSchema, permissionRuleRevokeResultSchema, type PermissionRule } from '@/shared/schema';

/** Só as regras ativas: o motor não lista as revogadas nem as que saíram da política. */
export async function readPermissionRules(client: EngineClient, projectId: string): Promise<PermissionRule[]> {
  const { rules } = await client.request('permission.rule.list', { projectId }, permissionRuleListSchema);
  return rules;
}

/** Vale para as próximas pausas e também para a que a regra já aprovou e ainda não executou. */
export async function revokePermissionRule(client: EngineClient, projectId: string, ruleId: string): Promise<void> {
  await client.request('permission.rule.revoke', { projectId, ruleId }, permissionRuleRevokeResultSchema);
}
