import type { useBoot } from '@/features/boot';
import type { UseConversation } from '@/features/conversation-state';
import type { useConversationTurn } from '@/features/conversation-turn';
import type { useWorkspaceSession } from '@/features/workspace-session';

import { environmentSignature, useAlreadySaid } from './use-already-said';
import { explainedAnswerIdOf, pendingRequestOf, trailingKindOf } from '../domain/spoken-trailing';

interface SpokenTurnOptions {
  turn: ReturnType<typeof useConversationTurn>;
  boot: ReturnType<typeof useBoot>;
  session: ReturnType<typeof useWorkspaceSession>;
  conversation: UseConversation;
  sessionId: string;
  /** O que o motor sabe do ambiente: quando muda, os avisos já ditos podem voltar. */
  environment: Parameters<typeof environmentSignature>[0];
}

/** A vez atual do Spock na conversa: o que mostra no fim, o pedido que ainda não foi guardado e o que já foi dito. */
export function useSpokenTurn({ turn, boot, session, conversation, sessionId, environment }: SpokenTurnOptions) {
  const messages = session.messages;
  const kind = trailingKindOf(turn.state, boot.state);
  const lastRequestText = [...messages].reverse().find((message) => message.role === 'user')?.text ?? null;
  // O motor refaz os avisos de ambiente a cada pedido; o que a conversa já disse aparece recolhido, não de novo à vista.
  const alreadySaid = useAlreadySaid(
    conversation,
    sessionId,
    boot.state.status === 'ready' ? boot.state.record : null,
    environmentSignature(environment)
  );

  return {
    kind,
    lastRequestText,
    alreadySaid,
    pendingRequest: pendingRequestOf(turn.state, boot.state, messages, lastRequestText),
    // O resultado do pedido que está à vista fica sempre no mesmo lugar, antes e depois de a sessão guardar a mensagem dela.
    resultBootId: boot.state.status === 'ready' ? boot.state.record.id : null,
    explainedAnswerId: explainedAnswerIdOf(kind, messages)
  };
}
