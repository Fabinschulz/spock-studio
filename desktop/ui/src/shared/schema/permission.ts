import { z } from 'zod';

/**
 * Uma regra "sempre permitir" vale por projeto e por tipo de ação, até a pessoa revogá-la. O motor decide o que pode virar regra
 * (hoje só `file.write` em `decision-record`), então `kind` e `scope` chegam como texto: um tipo novo não muda esta tela.
 * O projeto e a versão da política ficam no motor.
 */
export const permissionRuleSchema = z.object({
  id: z.string(),
  kind: z.string(),
  scope: z.string(),
  createdAt: z.string()
});

/** `permission.rule.list`: só as regras ativas. */
export const permissionRuleListSchema = z.object({ rules: z.array(permissionRuleSchema) });

/** `permission.rule.add`: criar de novo o mesmo tipo devolve a regra que já existe. */
export const permissionRuleAddResultSchema = z.object({ rule: permissionRuleSchema });

export const permissionRuleRevokeResultSchema = z.object({ revoked: z.literal(true) });

/** O evento `approval.auto_granted` no lugar de `approval.required`; espelha contracts/schemas/ai/approval.auto_granted.data.schema.json */
export const approvalAutoGrantedDataSchema = z.object({
  approvalId: z.string(),
  executionId: z.string(),
  ruleIds: z.array(z.string()).min(1),
  actionIds: z.array(z.string()).min(1),
  at: z.string()
});

export type PermissionRule = z.infer<typeof permissionRuleSchema>;
export type ApprovalAutoGrantedData = z.infer<typeof approvalAutoGrantedDataSchema>;
