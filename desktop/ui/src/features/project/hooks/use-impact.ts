import { errorMessage, type EngineClient } from '@/shared/api';
import { useEffect, useState } from 'react';

import type { KnowledgeReachReport } from '@/shared/schema';

import { readKnowledgeReach } from '../service/project-api';

export type ImpactState =
  | { status: 'loading' }
  | { status: 'ready'; report: KnowledgeReachReport }
  | { status: 'unavailable' }
  | { status: 'notIndexed' }
  | { status: 'error'; message: string };

const LOADING: ImpactState = { status: 'loading' };

/**
 * O impacto de um arquivo, perguntado ao motor. Cada pergunta nova (outro arquivo, outra profundidade ou `token` novo) descarta a resposta da
 * anterior: nunca se mostra o impacto de um arquivo no painel de outro. `token` é a chave do índice mais as tentativas de refazer; quando
 * muda, a resposta de antes não vale mais.
 */
export function useImpact(
  client: EngineClient,
  projectId: string,
  path: string,
  depth: number,
  token: string
): ImpactState {
  const [answer, setAnswer] = useState<{ key: string; state: ImpactState } | null>(null);
  const key = `${token}\u0000${path}\u0000${depth}`;

  useEffect(() => {
    let cancelled = false;
    readKnowledgeReach(client, projectId, path, depth)
      .then((result) => {
        if (cancelled) return;
        const state: ImpactState =
          result.state === 'read' && result.report
            ? { status: 'ready', report: result.report }
            : { status: result.state === 'notIndexed' ? 'notIndexed' : 'unavailable' };
        setAnswer({ key, state });
      })
      .catch((cause) => {
        if (!cancelled)
          setAnswer({ key, state: { status: 'error', message: errorMessage(cause, 'O impacto não pôde ser lido.') } });
      });
    return () => {
      cancelled = true;
    };
  }, [client, projectId, path, depth, key]);

  return answer?.key === key ? answer.state : LOADING;
}
