import { z } from 'zod';

/**
 * As operações no provedor Git que a pessoa pede pelo Spock (`management.pullrequest.prepare`, `.confirm` e `.cancel`). Escrever no provedor tem
 * sempre duas etapas: o motor prepara e devolve exatamente o que será enviado, as pré-condições e uma confirmação de uso único; só depois a pessoa
 * confirma. Aprovar a avaliação do Spock, aprovar o pull request e mesclar são três coisas diferentes, cada uma com a própria confirmação.
 */

export const prActionSchema = z.enum(['create', 'update', 'comment', 'approve', 'request_changes', 'merge']);
export const prMergeMethodSchema = z.enum(['squash', 'merge', 'rebase']);
export const prPreconditionStatusSchema = z.enum(['ok', 'pending', 'blocked']);

export const prPreconditionSchema = z.object({
  id: z.string(),
  label: z.string(),
  status: prPreconditionStatusSchema,
  detail: z.string()
});

export const prTargetSchema = z.object({
  number: z.number().nullable(),
  url: z.string().nullable(),
  head: z.string().nullable(),
  base: z.string().nullable(),
  title: z.string().nullable(),
  state: z.string().nullable()
});

export const prContentSchema = z.object({
  title: z.string().nullable(),
  text: z.string().nullable(),
  draft: z.boolean(),
  mergeMethod: prMergeMethodSchema.nullable()
});

export const prChecksSummarySchema = z.object({
  total: z.number(),
  passed: z.number(),
  failed: z.number(),
  pending: z.number(),
  read: z.boolean(),
  failing: z.array(z.string()),
  waiting: z.array(z.string())
});

export const prMergeSummarySchema = z.object({
  base: z.string(),
  head: z.string(),
  headSha: z.string(),
  method: prMergeMethodSchema,
  allowedMethods: z.array(prMergeMethodSchema),
  mergeableState: z.string(),
  checks: prChecksSummarySchema,
  approvals: z.array(z.string()),
  changesRequested: z.array(z.string())
});

export const prProposalSchema = z.object({
  action: prActionSchema,
  level: z.literal('always'),
  provider: z.string(),
  repository: z.string(),
  integrationId: z.string(),
  taskId: z.string().nullable(),
  target: prTargetSchema,
  content: prContentSchema,
  contentHash: z.string(),
  generated: z.boolean(),
  preconditions: z.array(prPreconditionSchema),
  canConfirm: z.boolean(),
  confirmationId: z.string().nullable(),
  expiresAt: z.string().nullable(),
  effect: z.string(),
  distinction: z.string(),
  headSha: z.string().nullable(),
  mergeSummary: prMergeSummarySchema.nullable()
});

export const prCycleLinkSchema = z.object({
  taskId: z.string(),
  registered: z.boolean(),
  stepAdvanced: z.boolean(),
  note: z.string().nullable()
});

export const prResultSchema = z.object({
  action: prActionSchema,
  repository: z.string(),
  number: z.number(),
  url: z.string().nullable(),
  state: z.string(),
  mergeSha: z.string().nullable(),
  taskId: z.string().nullable(),
  cycle: prCycleLinkSchema.nullable()
});

export const prPrepareResultSchema = z.object({ proposal: prProposalSchema });
export const prConfirmResultSchema = z.object({ result: prResultSchema });
export const prCancelResultSchema = z.object({ revoked: z.boolean() });

export type PrAction = z.infer<typeof prActionSchema>;
export type PrMergeMethod = z.infer<typeof prMergeMethodSchema>;
export type PrPrecondition = z.infer<typeof prPreconditionSchema>;
export type PrProposal = z.infer<typeof prProposalSchema>;
export type PrResult = z.infer<typeof prResultSchema>;
