import type { ConversationToolUse, WorkspaceSessionMessage } from '@/shared/schema';

/**
 * As leituras que a conversa já tinha feito antes de uma resposta: as das respostas anteriores a ela. Sem o id (a resposta que acabou
 * de chegar ainda não está na sessão), são as de todas as que a sessão guarda.
 */
export function earlierReads(
  messages: readonly WorkspaceSessionMessage[],
  answerId?: string
): (readonly ConversationToolUse[])[] {
  const at = answerId ? messages.findIndex((message) => message.id === answerId) : -1;
  return (at >= 0 ? messages.slice(0, at) : messages)
    .filter((message) => message.role === 'assistant')
    .map((message) => message.tools);
}

/** A mensagem do turno de conversa que o motor acabou de gravar: a última do Spock que não vem de um Boot. */
export function lastTurnAnswerId(messages: readonly WorkspaceSessionMessage[]): string | undefined {
  return messages
    .slice()
    .reverse()
    .find((message) => message.role === 'assistant' && !message.bootId)?.id;
}
