import { z } from 'zod';

/**
 * Registro de entregas de contexto (`context.deliveries.*`): com base em quê a IDE e o fluxo de engenharia responderam. O motor nunca guardou o
 * texto entregue; cada item traz só a origem, a classificação, a atualidade e o hash.
 * Tudo é string no motor: uma intenção, um canal ou uma classificação que a tela ainda não conhece aparece como veio.
 */

export const contextDeliverySourceSchema = z.object({
  section: z.string(),
  source: z.string(),
  ref: z.string(),
  hash: z.string(),
  classification: z.string(),
  freshness: z.string(),
  observedAt: z.string().nullable()
});

/** Um item que ficou de fora do pacote: o código é estável (budget, limit, duplicate, ide_closed, outside_role, withheld); o motivo é o texto. */
export const contextDeliveryOmissionSchema = z.object({
  section: z.string(),
  ref: z.string(),
  code: z.string(),
  reason: z.string()
});

/** Peça da política de contexto: used/skipped/empty. */
export const contextDeliverySelectionEntrySchema = z.object({
  piece: z.string(),
  state: z.string(),
  reason: z.string().nullable().optional(),
  itemCount: z.number().int().optional(),
  omittedCount: z.number().int().optional()
});

export const contextDeliverySchema = z.object({
  id: z.string(),
  deliveredAt: z.string(),
  intent: z.string(),
  focus: z.object({ kind: z.string(), value: z.string() }).nullable(),
  channel: z.string(),
  client: z.string().nullable(),
  consumer: z.string(),
  contextVersion: z.string(),
  indexGeneration: z.string().nullable(),
  budgetTokens: z.number().int(),
  usedTokens: z.number().int(),
  tokenMethod: z.string(),
  composedAt: z.string(),
  reused: z.boolean(),
  packageHash: z.string(),
  sources: z.array(contextDeliverySourceSchema),
  omitted: z.number().int(),
  // Os registros anteriores à tarefa e ao motivo não têm estes campos: valem como sem execução, implementer e sem a lista dos omitidos.
  runId: z.string().nullable().default(null),
  taskKey: z.string().nullable().default(null),
  role: z.string().default('implementer'),
  omittedItems: z.array(contextDeliveryOmissionSchema).default([]),
  selection: z.array(contextDeliverySelectionEntrySchema).default([])
});

export const contextDeliveryListSchema = z.object({ deliveries: z.array(contextDeliverySchema) });
export const contextDeliveryResultSchema = z.object({ delivery: contextDeliverySchema });

const effectGroupSchema = z.object({
  runs: z.number(),
  completed: z.number(),
  completedWithLimitations: z.number(),
  failed: z.number(),
  /** Em andamento, esperando a pessoa ou canceladas: ainda não são, ou nunca foram, um resultado. */
  open: z.number()
});

/**
 * Como terminaram as execuções que receberam contexto e as outras do mesmo tipo (`context.deliveries.effect`). Relação observada, nunca causa:
 * `since` é o começo do registro de entregas e `kinds` os tipos de execução que receberam contexto; só entram na comparação execuções destes tipos
 * e a partir dali. `runs` traz o estado da execução de cada entrega.
 */
export const contextDeliveryEffectSchema = z.object({
  projectId: z.string(),
  since: z.string().nullable(),
  minimumClosedRuns: z.number(),
  kinds: z.array(z.string()),
  withContext: effectGroupSchema,
  withoutContext: effectGroupSchema,
  runs: z.array(z.object({ runId: z.string(), kind: z.string(), state: z.string() }))
});

export type ContextDelivery = z.infer<typeof contextDeliverySchema>;
export type ContextDeliveryEffect = z.infer<typeof contextDeliveryEffectSchema>;
export type ContextDeliveryOmission = z.infer<typeof contextDeliveryOmissionSchema>;
