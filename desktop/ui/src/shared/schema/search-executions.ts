import { z } from 'zod';

/**
 * Registro das buscas por texto (`search.executions.*`, `search.preferences.*`): o que foi pedido, como o índice resolveu e o que
 * chegou a quem pediu. O motor nunca guarda o corpo dos trechos, e um trecho retido vem sem caminho, título e linha.
 * Origem, desfecho, tipo e nível são string no motor: um valor que a tela ainda não conhece aparece como veio.
 */

const count = z.number().int().nonnegative();

const lexicalChannelSchema = z.object({ rank: count, bm25: z.number(), rrf: z.number() });
const symbolChannelSchema = z.object({ rank: count, tier: z.string(), rrf: z.number() });

/** Como o trecho se saiu numa rodada. Trecho que entrou pelo mapa não tem canal, cobertura nem peso. */
export const searchTracePassSchema = z.object({
  round: z.string(),
  rank: count,
  // Só na fusão entre rodadas: a parcela desta rodada na nota final.
  rrf: z.number().nullable(),
  score: z.number(),
  lexical: lexicalChannelSchema.nullable(),
  symbol: symbolChannelSchema.nullable(),
  coverage: z.object({ matched: count, total: count, bonus: z.number() }).nullable(),
  // Ausente quando o texto da consulta não pôde ser guardado.
  matchedTerms: z.array(z.string()).optional(),
  weights: z.object({ test: z.number(), comment: z.number() }).nullable(),
  relation: z.object({ injectedBy: z.string().nullable().optional(), gain: z.number().optional() }).nullable()
});

export const searchTraceResultSchema = z.object({
  position: count,
  // Os quatro saem quando o trecho foi retido, e `withheld` entra.
  chunkId: z.string().optional(),
  filePath: z.string().optional(),
  heading: z.string().optional(),
  startLine: z.number().int().optional(),
  withheld: z.boolean().optional(),
  score: z.number(),
  fusion: z.string(),
  passes: z.array(searchTracePassSchema)
});

export const searchTraceRoundSchema = z.object({
  kind: z.string(),
  // Os quatro saem da consulta: ausentes quando o texto dela não pôde ser guardado.
  terms: z.array(z.string()).optional(),
  added: z.array(z.string()).optional(),
  symbolNames: z.array(z.string()).optional(),
  symbolStems: z.array(z.string()).optional(),
  candidates: z.object({ lexical: count, symbol: count, fused: count, injected: count }),
  dropped: z.object({ technology: count, perFile: count, beyondLimit: count }),
  returned: count,
  timingsMs: z.record(z.string(), z.number())
});

export const searchTraceSchema = z.object({
  strategy: z.object({
    expansion: z.boolean(),
    mentionRound: z.boolean(),
    relations: z.boolean(),
    scoped: z.boolean()
  }),
  parameters: z.object({
    limit: count,
    rrfK: z.number(),
    candidatesPerChannel: count,
    perFile: count,
    bm25Weights: z.object({ body: z.number(), terms: z.number() }),
    coverageWeight: z.number(),
    testWeight: z.number(),
    commentWeight: z.number(),
    neighborBoost: z.number(),
    relationSeeds: count,
    relationFactor: z.number()
  }),
  rounds: z.array(searchTraceRoundSchema),
  merge: z.object({ candidates: count, dropped: z.object({ perFile: count, beyondLimit: count }) }).nullable(),
  results: z.array(searchTraceResultSchema),
  candidateScores: z.array(z.number()),
  timingsMs: z.object({ total: z.number() })
});

export const searchExecutionResultSchema = z.object({
  position: count,
  kind: z.string(),
  delivered: z.boolean(),
  path: z.string().nullable(),
  startLine: z.number().int().nullable(),
  heading: z.string().nullable(),
  stale: z.boolean(),
  staleVia: count
});

export const searchExecutionSummarySchema = z.object({
  id: z.string(),
  executedAt: z.string(),
  origin: z.string(),
  client: z.string().nullable(),
  // Nula quando o projeto desligou a guarda do texto.
  query: z.string().nullable(),
  queryRedacted: z.boolean(),
  queryHash: z.string(),
  queryLength: count,
  termCount: count.nullable(),
  limit: count,
  stacks: z.array(z.string()),
  indexGeneration: z.string().nullable(),
  outcome: z.string(),
  error: z.string().nullable(),
  durationMs: z.number(),
  stages: z.object({ runtimeMs: z.number(), verificationMs: z.number() }).nullable(),
  retrieved: count,
  delivered: count,
  withheld: count
});

export const searchExecutionSchema = searchExecutionSummarySchema.extend({
  results: z.array(searchExecutionResultSchema),
  // Um registro vive mais que a versão que o gravou: um rastro de formato antigo vira "sem rastro", em vez de derrubar a leitura da busca.
  trace: searchTraceSchema.nullable().catch(null)
});

const durationsSchema = z.object({ median: z.number(), p95: z.number(), samples: count });

export const searchSummarySchema = z.object({
  executions: count,
  retention: count,
  since: z.string().nullable(),
  until: z.string().nullable(),
  outcomes: z.record(z.string(), count),
  origins: z.array(z.object({ origin: z.string(), executions: count })),
  noResult: z.object({ executions: count, searched: count }),
  // Nulo sem amostra: nenhuma busca do período chegou a consultar um índice.
  durationMs: durationsSchema.nullable(),
  chunks: z.object({ retrieved: count, delivered: count, withheld: count }),
  days: z.array(
    z.object({
      day: z.string(),
      executions: count,
      noResult: count,
      failed: count,
      durationMs: durationsSchema.nullable()
    })
  )
});

export const searchExecutionListSchema = z.object({ executions: z.array(searchExecutionSummarySchema) });
export const searchExecutionResultEnvelopeSchema = z.object({ execution: searchExecutionSchema });
export const searchSummaryResultSchema = z.object({ summary: searchSummarySchema });
export const searchClearResultSchema = z.object({ removed: count });
export const searchPreferencesSchema = z.object({ keepQueryText: z.boolean() });

export type SearchTrace = z.infer<typeof searchTraceSchema>;
export type SearchTracePass = z.infer<typeof searchTracePassSchema>;
export type SearchTraceResult = z.infer<typeof searchTraceResultSchema>;
export type SearchTraceRound = z.infer<typeof searchTraceRoundSchema>;
export type SearchExecutionResult = z.infer<typeof searchExecutionResultSchema>;
export type SearchExecutionSummary = z.infer<typeof searchExecutionSummarySchema>;
export type SearchExecution = z.infer<typeof searchExecutionSchema>;
export type SearchSummary = z.infer<typeof searchSummarySchema>;
export type SearchDurations = z.infer<typeof durationsSchema>;
export type SearchPreferences = z.infer<typeof searchPreferencesSchema>;
