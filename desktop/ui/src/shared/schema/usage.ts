import { z } from 'zod';

/**
 * Espelha `RunUsageSummary` no motor e é conferido contra `contracts/fixtures/runs/run-usage.json`.
 * `costUsd` é estimativa local; `durationMs` / `failedRuns` são telemetria mínima.
 */

/** Uso de um modelo. Provedor e modelo nulos são o uso de um diário de antes de o modelo ser gravado. */
export const modelUsageSchema = z.object({
  provider: z.string().nullable(),
  model: z.string().nullable(),
  /** Para que finalidades o modelo foi chamado; vazio no grupo sem modelo gravado. */
  purposes: z.array(z.string()),
  calls: z.number(),
  inputTokens: z.number(),
  outputTokens: z.number(),
  /** Estimativa local; ausente em fixtures antigas. */
  costUsd: z.number().nonnegative().optional(),
  /** Soma das latências das chamadas; 0 ou ausente em diários antigos. */
  durationMs: z.number().int().nonnegative().optional()
});

export const projectUsageSchema = z.object({
  projectId: z.string(),
  projectName: z.string(),
  runs: z.number(),
  /** Quantas das execuções são perguntas ao portfólio, que o diário repete inteiras em cada projeto coberto. */
  sharedRuns: z.number(),
  calls: z.number(),
  inputTokens: z.number(),
  outputTokens: z.number(),
  durationMs: z.number().int().nonnegative().optional(),
  failedRuns: z.number().int().nonnegative().optional(),
  byModel: z.array(modelUsageSchema)
});

export const runUsageSchema = z.object({
  /** Cada pergunta ao portfólio conta uma vez: o total pode ser menor que a soma dos projetos. */
  totals: z.object({
    runs: z.number(),
    calls: z.number(),
    inputTokens: z.number(),
    outputTokens: z.number(),
    runsWithoutBreakdown: z.number(),
    durationMs: z.number().int().nonnegative().optional(),
    failedRuns: z.number().int().nonnegative().optional()
  }),
  byProject: z.array(projectUsageSchema),
  byModel: z.array(modelUsageSchema),
  /** Estimativa local somada; 0 se nenhum modelo do período tem preço na tabela. */
  costUsd: z.number().nonnegative()
});

export type ModelUsage = z.infer<typeof modelUsageSchema>;
export type ProjectUsage = z.infer<typeof projectUsageSchema>;
export type RunUsage = z.infer<typeof runUsageSchema>;
