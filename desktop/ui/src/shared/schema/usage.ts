import { z } from 'zod';

/**
 * Espelha `RunUsageSummary` no motor e é conferido contra `contracts/fixtures/runs/run-usage.json`. Só tokens: o motor não
 * tem tabela de preços, então `costUsd` é sempre nulo.
 */

/** Uso de um modelo. Provedor e modelo nulos são o uso de um diário de antes de o modelo ser gravado. */
export const modelUsageSchema = z.object({
  provider: z.string().nullable(),
  model: z.string().nullable(),
  /** Para que finalidades o modelo foi chamado; vazio no grupo sem modelo gravado. */
  purposes: z.array(z.string()),
  calls: z.number(),
  inputTokens: z.number(),
  outputTokens: z.number()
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
  byModel: z.array(modelUsageSchema)
});

export const runUsageSchema = z.object({
  /** Cada pergunta ao portfólio conta uma vez: o total pode ser menor que a soma dos projetos. */
  totals: z.object({
    runs: z.number(),
    calls: z.number(),
    inputTokens: z.number(),
    outputTokens: z.number(),
    runsWithoutBreakdown: z.number()
  }),
  byProject: z.array(projectUsageSchema),
  byModel: z.array(modelUsageSchema),
  costUsd: z.null()
});

export type ModelUsage = z.infer<typeof modelUsageSchema>;
export type ProjectUsage = z.infer<typeof projectUsageSchema>;
export type RunUsage = z.infer<typeof runUsageSchema>;
