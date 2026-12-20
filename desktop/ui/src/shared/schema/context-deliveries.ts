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
 * Uma célula do detalhamento: as contagens do grupo mais o veredito das execuções terminadas, uma contagem por status. O status é texto: vale a régua
 * da fonte do tipo (`verdictSource`), e `none` é "aplica, mas a execução não tem". Tipo sem veredito vem com a lista vazia.
 */
const breakdownCellSchema = effectGroupSchema.extend({
  verdicts: z.array(z.object({ status: z.string(), count: z.number() }))
});

/**
 * O efeito aberto por dois eixos, por tipo de execução (cada tipo tem a sua fonte de veredito, que nunca se soma com a outra). `quality` é
 * `complete` (nenhum item de fora por falta de espaço e nenhuma fonte velha), `degraded` ou `unknown` (sem sinal); `size` é `few`, `many` ou
 * `unknown`, pelo número de arquivos que o impacto do workflow cita (`impactManyFilesFrom` é o primeiro número de "muitos"). Tudo é texto no motor:
 * um valor que a tela ainda não conhece aparece como veio.
 */
export const contextDeliveryBreakdownSchema = z.object({
  /** Quantas entregas do registro entraram na leitura; o registro guarda no máximo `retentionLimit` por projeto. */
  deliveriesRead: z.number(),
  retentionLimit: z.number(),
  impactManyFilesFrom: z.number(),
  kinds: z.array(
    z.object({
      kind: z.string(),
      /** Nulo: o tipo não tem veredito. */
      verdictSource: z.string().nullable(),
      byQuality: z.array(z.object({ quality: z.string(), cell: breakdownCellSchema })),
      bySize: z.array(
        z.object({ size: z.string(), withContext: breakdownCellSchema, withoutContext: breakdownCellSchema })
      ),
      byQualityAndSize: z.array(z.object({ quality: z.string(), size: z.string(), cell: breakdownCellSchema }))
    })
  )
});

/**
 * Como terminaram as execuções que receberam contexto e as outras do mesmo tipo (`context.deliveries.effect`). Relação observada, nunca causa:
 * `since` é o começo do registro de entregas e `kinds` os tipos de execução que receberam contexto; só entram na comparação execuções destes tipos
 * e a partir dali. `runs` traz o estado da execução de cada entrega. `breakdown` é aditivo: motor anterior a ele não o traz.
 */
export const contextDeliveryEffectSchema = z.object({
  projectId: z.string(),
  since: z.string().nullable(),
  minimumClosedRuns: z.number(),
  kinds: z.array(z.string()),
  withContext: effectGroupSchema,
  withoutContext: effectGroupSchema,
  runs: z.array(z.object({ runId: z.string(), kind: z.string(), state: z.string() })),
  breakdown: contextDeliveryBreakdownSchema.optional()
});

export type ContextDelivery = z.infer<typeof contextDeliverySchema>;
export type ContextDeliveryEffect = z.infer<typeof contextDeliveryEffectSchema>;
export type ContextDeliveryOmission = z.infer<typeof contextDeliveryOmissionSchema>;
export type ContextDeliveryBreakdown = z.infer<typeof contextDeliveryBreakdownSchema>;
