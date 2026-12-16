import { errorMessage } from '@/shared/api';
import type { WorkspaceSessionSummary } from '@/shared/schema';
import { useCallback, useEffect, useState } from 'react';

import type { WorkspaceSessionApi } from '../service/workspace-session-api';

type ListState =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'ready'; sessions: WorkspaceSessionSummary[] }
  | { status: 'failed'; message: string };

/**
 * As conversas do projeto para a lista lateral. Só lê enquanto `active` (a lista aberta); a busca e o filtro de
 * arquivadas vão ao motor, que procura também no texto das mensagens.
 */
export function useSessionList(
  api: WorkspaceSessionApi | null,
  projectId: string | null,
  active: boolean,
  options: { query: string; includeArchived: boolean; refreshKey?: string | number | null }
) {
  const [state, setState] = useState<ListState>({ status: 'idle' });
  const { query, includeArchived, refreshKey = null } = options;

  const load = useCallback(async () => {
    if (!api || !projectId || !active) return;
    setState((previous) => (previous.status === 'ready' ? previous : { status: 'loading' }));
    try {
      setState({ status: 'ready', sessions: await api.list(projectId, { query, includeArchived }) });
    } catch (cause) {
      setState({ status: 'failed', message: errorMessage(cause, 'Não foi possível listar as conversas.') });
    }
  }, [active, api, includeArchived, projectId, query]);

  useEffect(() => {
    queueMicrotask(() => void load());
  }, [load, refreshKey]);

  return { state, reload: load };
}
