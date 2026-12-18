import { z } from 'zod';

/** Uma leitura que o modelo pediu e o motor executou (ou recusou) durante o turno. */
export const conversationToolUseSchema = z.object({
  capabilityId: z.string(),
  name: z.string(),
  status: z.enum(['completed', 'failed', 'denied']),
  headline: z.string().nullish(),
  errorCode: z.string().nullish(),
  /** Os filtros com que a leitura rodou (`assignee: ['me']`), para a tela abrir a lista do mesmo jeito. */
  filters: z.record(z.string(), z.array(z.string())).nullish(),
  /** O texto que o modelo procurou, quando a leitura é uma busca no projeto. */
  query: z.string().nullish()
});

/**
 * O turno de conversa (ADR-0020). `model_unavailable` quer dizer que não há modelo configurado: a tela segue com o Boot.
 * `boot_work`: o pedido é trabalho do Boot (revisão, ação, tela), e a tela segue com ele sem gastar uma chamada ao modelo.
 * `limited` diz que o motor parou num limite e respondeu com o que já tinha lido. `cancelled`: a pessoa parou, e nada foi gravado.
 */
export const conversationTurnSchema = z.object({
  state: z.enum(['answered', 'model_unavailable', 'boot_work', 'failed', 'cancelled']),
  answer: z.string().nullish(),
  tools: z.array(conversationToolUseSchema),
  model: z.string().nullish(),
  inputTokens: z.number().int().nonnegative(),
  outputTokens: z.number().int().nonnegative(),
  errorCode: z.string().nullish(),
  limited: z.boolean()
});

export const conversationTurnResponseSchema = z.object({ turn: conversationTurnSchema });

export const conversationProgressSchema = z.discriminatedUnion('type', [
  z.object({
    type: z.literal('conversation.state'),
    data: z.object({ stage: z.enum(['thinking', 'tool', 'answering']) })
  }),
  z.object({ type: z.literal('conversation.tool'), data: conversationToolUseSchema }),
  // O texto do modelo até agora, já sem segredo: o trecho inteiro, não a diferença.
  z.object({ type: z.literal('conversation.text'), data: z.object({ text: z.string() }) })
]);

export type ConversationToolUse = z.infer<typeof conversationToolUseSchema>;
export type ConversationTurn = z.infer<typeof conversationTurnSchema>;
export type ConversationProgressEvent = z.infer<typeof conversationProgressSchema>;
