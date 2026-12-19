import { z } from 'zod';

/**
 * Uma regra "sempre permitir" vale por projeto e por tipo de ação, até a pessoa revogá-la. O motor decide o que pode virar regra
 * (hoje só `file.write` em `decision-record`), então `kind` e `scope` chegam como texto: um tipo novo não muda esta tela.
 * O projeto e a versão da política ficam no motor.
 */
export const permissionRuleUsesSchema = z.object({
  /** Aprovações que a regra deu sozinha (uma por pausa). */
  approvals: z.number().int(),
  /** Ações cobertas por essas aprovações. */
  actions: z.number().int(),
  lastUsedAt: z.string().nullable().default(null),
  /** Ações que a regra aprovou e que não executaram porque ela foi revogada antes. */
  skipped: z.number().int()
});

/**
 * `uses` só vem em `permission.rule.list`: é contado na auditoria. `null` quando a auditoria não pôde ser lida (a tela diz "Sem dado")
 * ou quando o motor é anterior à contagem; `permission.rule.add` não manda `uses`, porque a regra criada pode ser uma que já existia.
 */
export const permissionRuleSchema = z.object({
  id: z.string(),
  kind: z.string(),
  scope: z.string(),
  createdAt: z.string(),
  uses: permissionRuleUsesSchema.nullable().default(null)
});

/**
 * `permission.rule.list`: só as regras ativas. A contagem vale desde `usesSince` (o registro mais antigo lido); `usesComplete` falso
 * quer dizer que a auditoria guarda só os registros mais recentes, então nunca é um total.
 */
export const permissionRuleListSchema = z.object({
  rules: z.array(permissionRuleSchema),
  usesSince: z.string().nullable().default(null),
  usesComplete: z.boolean().default(true)
});

export type PermissionRuleListing = z.infer<typeof permissionRuleListSchema>;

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
export type PermissionRuleUses = z.infer<typeof permissionRuleUsesSchema>;
