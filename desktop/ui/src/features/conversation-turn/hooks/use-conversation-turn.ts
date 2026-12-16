import type { ConversationToolUse, ConversationTurn } from '@/shared/schema';
import { useCallback, useRef, useState } from 'react';

import type { ConversationApi } from '../service/conversation-api';

export type ConversationStage = 'thinking' | 'tool' | 'answering';

export type ConversationTurnState =
  | { status: 'idle' }
  | {
      status: 'running';
      text: string;
      stage: ConversationStage;
      tools: readonly ConversationToolUse[];
      /** O que o modelo já escreveu nesta chamada; some quando ele para para ler dados, porque aquilo não era a resposta. */
      preview: string;
    }
  | { status: 'answered'; text: string; turn: ConversationTurn }
  // A pessoa parou: nada foi gravado, e o Boot não responde no lugar.
  | { status: 'cancelled'; text: string }
  // O modelo respondeu com erro (chave recusada, prazo): a tela segue com o Boot e diz por quê, em uma linha.
  | { status: 'fell-back'; errorCode: string | null };

let progressCounter = 0;
const newProgressId = () => `turn-${Date.now().toString(36)}-${(progressCounter += 1)}`;

/**
 * Um turno de conversa por vez. Devolve `null` quando quem chama deve seguir com o Boot: sem modelo configurado, motor que
 * não conhece o método ou turno que falhou. Respondido ou parado, devolve o turno: a resposta já está na sessão do projeto, e o
 * turno parado não grava nada.
 */
export function useConversationTurn(api: ConversationApi | null) {
  const [state, setState] = useState<ConversationTurnState>({ status: 'idle' });
  const running = useRef(false);
  const progress = useRef<string | null>(null);

  const ask = useCallback(
    async (projectId: string, text: string, sessionId?: string): Promise<ConversationTurn | null> => {
      if (!api || running.current) return null;
      running.current = true;
      const progressId = newProgressId();
      progress.current = progressId;
      let stopListening: (() => void) | null = null;
      setState({ status: 'running', text, stage: 'thinking', tools: [], preview: '' });
      try {
        stopListening = await api.onProgress(progressId, (event) => {
          setState((previous) => {
            if (previous.status !== 'running') return previous;
            switch (event.type) {
              case 'conversation.state':
                return {
                  ...previous,
                  stage: event.data.stage,
                  preview: event.data.stage === 'tool' ? '' : previous.preview
                };
              case 'conversation.tool':
                return { ...previous, tools: [...previous.tools, event.data] };
              case 'conversation.text':
                return { ...previous, preview: event.data.text };
            }
          });
        });
        const turn = await api.turn(projectId, text, progressId, sessionId);
        if (turn.state === 'answered') {
          setState({ status: 'answered', text, turn });
          return turn;
        }
        if (turn.state === 'cancelled') {
          setState({ status: 'cancelled', text });
          return turn;
        }
        setState(
          turn.state === 'failed' ? { status: 'fell-back', errorCode: turn.errorCode ?? null } : { status: 'idle' }
        );
        return null;
      } catch {
        // Um motor anterior a este método, ou o pedido que caiu: o Boot responde do jeito de sempre.
        setState({ status: 'idle' });
        return null;
      } finally {
        stopListening?.();
        running.current = false;
        progress.current = null;
      }
    },
    [api]
  );

  const reset = useCallback(() => setState({ status: 'idle' }), []);

  /** Pede ao motor para parar o turno em andamento; a resposta do turno (`cancelled`) é que muda a tela. */
  const cancel = useCallback(async () => {
    const id = progress.current;
    if (!api || !id) return false;
    try {
      return await api.cancel(id);
    } catch {
      return false;
    }
  }, [api]);

  return { state, ask, reset, cancel, isRunning: () => running.current, available: api !== null };
}
