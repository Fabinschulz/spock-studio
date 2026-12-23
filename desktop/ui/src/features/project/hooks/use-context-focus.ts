import { errorMessage, type EngineClient } from '@/shared/api';
import { useEffect, useState } from 'react';

import type { ContextFocus } from '@/shared/schema';

import type { AskRegion } from '../domain/brain/brain-ask';
import { readContextFocus } from '../service/project-api';

export type FocusState =
  | { status: 'loading' }
  | { status: 'ready'; focus: ContextFocus; text: string }
  | { status: 'unavailable' }
  | { status: 'notIndexed' }
  | { status: 'error'; message: string };

const LOADING: FocusState = { status: 'loading' };

function stateOf(focus: ContextFocus): FocusState {
  if (focus.state === 'read' && focus.text !== null) return { status: 'ready', focus, text: focus.text };
  return { status: focus.state === 'notIndexed' ? 'notIndexed' : 'unavailable' };
}

/**
 * O texto de uma região, pedido ao motor só quando `asking`. Cada pedido novo (outra região, índice mudado ou nova tentativa) descarta a resposta
 * do anterior: nunca se leva a pergunta de um arquivo com o texto de outro.
 */
export function useContextFocus(
  client: EngineClient,
  projectId: string,
  region: AskRegion,
  asking: boolean,
  token: string
): FocusState {
  const [answer, setAnswer] = useState<{ key: string; state: FocusState } | null>(null);
  const { kind, target } = region;
  const key = `${token}\u0000${kind}\u0000${target}`;

  useEffect(() => {
    if (!asking) return;
    let cancelled = false;
    readContextFocus(client, projectId, { kind, target })
      .then((focus) => {
        if (!cancelled) setAnswer({ key, state: stateOf(focus) });
      })
      .catch((cause) => {
        if (!cancelled)
          setAnswer({ key, state: { status: 'error', message: errorMessage(cause, 'O texto não pôde ser montado.') } });
      });
    return () => {
      cancelled = true;
    };
  }, [client, projectId, kind, target, asking, key]);

  return answer?.key === key ? answer.state : LOADING;
}
