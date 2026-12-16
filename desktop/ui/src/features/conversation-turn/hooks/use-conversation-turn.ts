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
  // O modelo respondeu com erro (chave recusada, prazo): a tela segue com o Boot e diz por quê, em uma linha.
  | { status: 'fell-back'; errorCode: string | null };

let progressCounter = 0;
const newProgressId = () => `turn-${Date.now().toString(36)}-${(progressCounter += 1)}`;

/**
 * Um turno de conversa por vez. Devolve `null` quando quem chama deve seguir com o Boot: sem modelo configurado, motor que
 * não conhece o método ou turno que falhou. Só o turno respondido fica na tela; a resposta já está na sessão do projeto.
 */
export function useConversationTurn(api: ConversationApi | null) {
  const [state, setState] = useState<ConversationTurnState>({ status: 'idle' });
  const running = useRef(false);

  const ask = useCallback(
    async (projectId: string, text: string): Promise<ConversationTurn | null> => {
      if (!api || running.current) return null;
      running.current = true;
      const progressId = newProgressId();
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
        const turn = await api.turn(projectId, text, progressId);
        if (turn.state === 'answered') {
          setState({ status: 'answered', text, turn });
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
      }
    },
    [api]
  );

  const reset = useCallback(() => setState({ status: 'idle' }), []);

  return { state, ask, reset, isRunning: () => running.current, available: api !== null };
}
