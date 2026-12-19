import type { EngineClient } from '@/shared/api';
import { usePagedRead } from '@/shared/hooks';
import type { RunDuration, RunItem, RunList } from '@/shared/schema';
import { useCallback, useMemo, useRef } from 'react';

import { listRuns, type RunFilters } from '../service/runs-api';

export type RunListState =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | {
      status: 'ready';
      runs: RunItem[];
      summary: RunList['summary'];
      /** Tempo típico por projeto e tipo; vazio num motor sem o campo. */
      durations: RunDuration[];
      nextCursor: string | null;
      loadingMore: boolean;
      moreError: string | null;
    };

const MESSAGES = {
  failure: 'Não foi possível ler as execuções.',
  more: 'Não foi possível carregar mais execuções.'
};

const idOf = (run: RunItem) => run.runId;

/**
 * A paginação e o descarte da página que chega depois da troca de filtro são do `usePagedRead`; aqui só os nomes que a
 * tela de execuções usa.
 */
export function useRunList(client: EngineClient, filters: RunFilters) {
  const { projectId, kinds, state } = filters;
  // A lista de tipos é nova a cada render; a chave a torna estável para o `useCallback`.
  const kindsKey = kinds.join(',');
  // Só a primeira página traz o tempo típico; as seguintes o herdam daqui para o retrato do conjunto não se perder.
  const durationsRef = useRef<RunDuration[]>([]);
  const read = useCallback(
    async (before: string | null) => {
      const page = await listRuns(
        client,
        { projectId, kinds: kindsKey === '' ? [] : kindsKey.split(','), state },
        before
      );
      if (before === null) durationsRef.current = page.durations ?? [];
      return {
        items: page.runs,
        next: page.nextCursor,
        extra: { summary: page.summary, durations: durationsRef.current }
      };
    },
    [client, projectId, kindsKey, state]
  );
  const paged = usePagedRead(read, idOf, MESSAGES);

  const value = useMemo<RunListState>(() => {
    const current = paged.state;
    if (current.status !== 'ready') return current;
    return {
      status: 'ready',
      runs: current.items,
      summary: current.extra.summary,
      durations: current.extra.durations,
      nextCursor: current.next,
      loadingMore: current.loadingMore,
      moreError: current.moreError
    };
  }, [paged.state]);

  return { state: value, loadMore: paged.loadMore, reload: paged.reload };
}
