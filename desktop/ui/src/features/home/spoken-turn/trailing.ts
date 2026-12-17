import type { BootState } from '@/features/boot';
import type { ConversationTurnState } from '@/features/conversation-turn';
import type { WorkspaceSessionMessage } from '@/shared/schema';

/** O que a vez atual do Spock mostra no fim da conversa, antes (ou além) da mensagem que a sessão guarda. */
export type TrailingKind =
  'turn-progress' | 'turn-stopped' | 'boot-progress' | 'boot-failed' | 'boot-result' | 'turn-result' | 'none';

export function trailingKindOf(turn: ConversationTurnState, boot: BootState): TrailingKind {
  if (turn.status === 'running') return 'turn-progress';
  if (turn.status === 'cancelled') return 'turn-stopped';
  if (boot.status === 'running') return 'boot-progress';
  if (boot.status === 'failed') return 'boot-failed';
  if (boot.status === 'ready') return 'boot-result';
  return turn.status === 'answered' ? 'turn-result' : 'none';
}

/**
 * O que a pessoa pediu fica na conversa desde o envio até a sessão guardar a mensagem dela, sem piscar entre o andamento e o
 * resultado. Uma retomada já tem o pedido guardado: só a resposta nova entra.
 */
export function pendingRequestOf(
  turn: ConversationTurnState,
  boot: BootState,
  messages: readonly WorkspaceSessionMessage[],
  lastRequestText: string | null
): string | null {
  if (turn.status === 'running' || turn.status === 'cancelled') return turn.text;
  if (turn.status === 'answered' && turn.text !== lastRequestText) return turn.text;
  if (boot.status === 'running') return boot.text ?? null;
  if (
    boot.status === 'ready' &&
    boot.text &&
    boot.text !== lastRequestText &&
    !messages.some((message) => message.bootId === boot.record.id)
  ) {
    return boot.text;
  }
  return null;
}

/**
 * A resposta do turno que acabou de terminar já aparece no fim da conversa, com o modelo e o custo: repetir de onde veio na
 * mensagem seria mostrar a mesma lista duas vezes.
 */
export function explainedAnswerIdOf(kind: TrailingKind, messages: readonly WorkspaceSessionMessage[]) {
  if (kind !== 'turn-result') return undefined;
  return messages
    .slice()
    .reverse()
    .find((message) => message.role === 'assistant' && !message.bootId)?.id;
}
