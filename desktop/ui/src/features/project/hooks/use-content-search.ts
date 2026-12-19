import { errorMessage, type EngineClient } from '@/shared/api';
import { useEffect, useState } from 'react';

import type { KnowledgeSearchCounts, KnowledgeSearchHit } from '@/shared/schema';

import { searchKnowledge } from '../service/project-api';

/** O texto mínimo para ir ao motor: duas letras casam com o projeto inteiro. */
export const CONTENT_MIN_LENGTH = 3;
/** O teto de trechos que o motor devolve (o `SEARCH_MAX_LIMIT` da busca do índice): não há página seguinte, só um texto mais específico. */
export const CONTENT_HIT_LIMIT = 10;
const DEBOUNCE_MS = 400;

export type ContentSearchState =
  | { status: 'idle' }
  | { status: 'loading' }
  | {
      status: 'ready';
      hits: readonly KnowledgeSearchHit[];
      withheld: number;
      languageNote: string | null;
      /** A contagem por área do índice; nula quando a busca não pediu áreas. */
      counts: KnowledgeSearchCounts | null;
    }
  | { status: 'unavailable' }
  | { status: 'notIndexed' }
  | { status: 'error'; message: string };

const IDLE: ContentSearchState = { status: 'idle' };

/**
 * A busca por conteúdo do mapa: só pergunta ao motor quando está ligada e o texto tem o mínimo, depois de a pessoa parar de
 * digitar. Cada pergunta nova descarta a resposta da anterior; ligar de novo ou mudar o texto nunca mostra o resultado de outro texto.
 * `token` é a chave do índice: quando ele muda, a resposta de antes não vale mais. `areas` (um valor fixo, nunca criado a cada
 * render) pede também trechos que não são arquivo: o motor procura só nessas áreas, antes do corte dos melhores, e devolve quantos candidatos
 * achou em cada uma. Sem ele, só arquivos, escolhidos entre os melhores do índice inteiro.
 */
export function useContentSearch(
  client: EngineClient,
  projectId: string,
  query: string,
  enabled: boolean,
  token: string,
  areas?: readonly string[]
): ContentSearchState {
  const text = query.trim();
  const active = enabled && text.length >= CONTENT_MIN_LENGTH;
  const [answer, setAnswer] = useState<{ key: string; state: ContentSearchState } | null>(null);
  const key = `${token}\u0000${text}\u0000${areas?.join(',') ?? ''}`;

  useEffect(() => {
    if (!active) return;
    let cancelled = false;
    const timer = window.setTimeout(() => {
      searchKnowledge(client, projectId, text, areas)
        .then((result) => {
          if (cancelled) return;
          const state: ContentSearchState =
            result.state === 'read'
              ? {
                  status: 'ready',
                  hits: result.hits,
                  withheld: result.withheld,
                  languageNote: result.languageNote,
                  counts: result.counts ?? null
                }
              : { status: result.state };
          setAnswer({ key, state });
        })
        .catch((cause) => {
          if (!cancelled)
            setAnswer({ key, state: { status: 'error', message: errorMessage(cause, 'A busca no conteúdo falhou.') } });
        });
    }, DEBOUNCE_MS);
    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [active, areas, client, projectId, text, key]);

  if (!active) return IDLE;
  return answer?.key === key ? answer.state : { status: 'loading' };
}
