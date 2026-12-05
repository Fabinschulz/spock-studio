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
  omitted: z.number().int()
});

export const contextDeliveryListSchema = z.object({ deliveries: z.array(contextDeliverySchema) });
export const contextDeliveryResultSchema = z.object({ delivery: contextDeliverySchema });

export type ContextDelivery = z.infer<typeof contextDeliverySchema>;
export type ContextDeliverySource = z.infer<typeof contextDeliverySourceSchema>;
