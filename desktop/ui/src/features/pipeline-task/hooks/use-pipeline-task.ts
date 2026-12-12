import type { EngineClient } from '@/shared/api';
import { errorMessage } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import type { PipelineSyncResult } from '@/shared/schema/pipeline';
import { useCallback, useEffect } from 'react';

import { syncCycleTask } from '../service/pipeline-task-api';

export type PipelineTaskState =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'absent' }
  | { status: 'error'; message: string }
  | { status: 'ready'; result: PipelineSyncResult };

/**
 * O estado da tarefa do ciclo. Cada leitura pede ao motor que sincronize os adaptadores (nada fica rodando em segundo plano):
 * ao abrir, ao voltar à janela e quando a pessoa pede. `refreshing` marca a leitura nova enquanto a anterior continua na tela.
 */
export function usePipelineTask(
  client: EngineClient,
  projectId: string | null,
  key: string | null,
  branch: string
): { state: PipelineTaskState; refreshing: boolean; refresh: () => Promise<void> } {
  const load = useCallback(
    async () => (projectId && key ? await syncCycleTask(client, projectId, key, branch) : null),
    [client, projectId, key, branch]
  );
  const resource = useAsyncResource(load, { keepPrevious: true });
  const { reload } = resource;

  useEffect(() => {
    if (!projectId || !key) return;
    window.addEventListener('focus', reload);
    return () => window.removeEventListener('focus', reload);
  }, [projectId, key, reload]);

  const refresh = useCallback(async () => reload(), [reload]);

  let state: PipelineTaskState;
  if (!projectId || !key) state = { status: 'idle' };
  else if (resource.status === 'loading') state = { status: 'loading' };
  else if (resource.status === 'error')
    state = { status: 'error', message: errorMessage(resource.error, 'Não consegui ler a tarefa do ciclo agora.') };
  else state = resource.value ? { status: 'ready', result: resource.value } : { status: 'absent' };
  return { state, refreshing: resource.refreshing, refresh };
}
