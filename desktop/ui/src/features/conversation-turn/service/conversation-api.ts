import type { EngineClient } from '@/shared/api';
import {
  conversationProgressSchema,
  conversationTurnResponseSchema,
  progressCancelResultSchema,
  type ConversationProgressEvent,
  type ConversationTurn
} from '@/shared/schema';

/** O turno de conversa do motor (ADR-0020): a interface só pede e mostra; ler e autorizar cada leitura é do motor. */
export function createConversationApi(client: EngineClient) {
  return {
    /** Sem `sessionId`, o turno vai para a conversa padrão do projeto. */
    turn: async (projectId: string, text: string, progressId?: string, sessionId?: string): Promise<ConversationTurn> =>
      (
        await client.request(
          'conversation.turn',
          { projectId, text, ...(progressId ? { progressId } : {}), ...(sessionId ? { sessionId } : {}) },
          conversationTurnResponseSchema
        )
      ).turn,
    /** Para o turno que usa este `progressId`; o motor responde `cancelled` no próprio turno, sem gravar nada. */
    cancel: async (progressId: string): Promise<boolean> =>
      (await client.request('progress.cancel', { progressId }, progressCancelResultSchema)).cancelled,
    /** O andamento do turno que usa este `progressId`, em ordem e sem repetição. Escute antes de pedir. */
    onProgress: async (
      progressId: string,
      handler: (event: ConversationProgressEvent) => void
    ): Promise<() => void> => {
      let last = 0;
      return client.onEvent((event) => {
        if (event.runId !== progressId || event.seq <= last) return;
        const parsed = conversationProgressSchema.safeParse({ type: event.type, data: event.data });
        if (!parsed.success) return;
        last = event.seq;
        handler(parsed.data);
      });
    }
  };
}

export type ConversationApi = ReturnType<typeof createConversationApi>;
