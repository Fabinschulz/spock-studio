import { z } from 'zod';

import { snapshotOf } from './run';

export const gitIgnoreStateSchema = z.enum(['ok', 'create', 'complement', 'blocked']);

/** O que o git já versiona e devia estar ignorado: uma pasta inteira vira uma linha (com barra no fim). */
export const gitIgnoreTrackedSchema = z.object({
  path: z.string(),
  rule: z.string(),
  kind: z.enum(['generated', 'secret', 'local']),
  files: z.number()
});

/** O `.gitignore` como ele vai ficar; aprovar é mandar este `planId` de volta. `planId` vazio: não há o que gravar. */
export const gitIgnorePlanSchema = z.object({
  planId: z.string(),
  path: z.string(),
  state: gitIgnoreStateSchema,
  message: z.string(),
  stacks: z.array(z.object({ id: z.string(), label: z.string(), directories: z.array(z.string()) })),
  added: z.array(z.string()),
  change: z
    .object({
      path: z.string(),
      op: z.string(),
      diff: z.string(),
      truncated: z.boolean(),
      beforeHash: z.string().nullable(),
      afterHash: z.string()
    })
    .nullable(),
  tracked: z.array(gitIgnoreTrackedSchema),
  /** `false`: o git não respondeu, e uma lista vazia não prova nada. */
  trackedRead: z.boolean(),
  /** Só para a pessoa copiar: o Spock nunca roda isto. */
  removeCommand: z.string().nullable()
});

export const gitIgnoreResultSchema = z.object({
  runId: z.string(),
  kind: z.string(),
  outcome: z.string(),
  files: z.array(z.object({ path: z.string(), op: z.string(), status: z.string() })),
  error: z.string().nullable()
});

export const gitIgnoreSnapshotSchema = snapshotOf(gitIgnoreResultSchema);

export type GitIgnoreState = z.infer<typeof gitIgnoreStateSchema>;
export type GitIgnoreTracked = z.infer<typeof gitIgnoreTrackedSchema>;
export type GitIgnorePlan = z.infer<typeof gitIgnorePlanSchema>;
export type GitIgnoreResult = z.infer<typeof gitIgnoreResultSchema>;
