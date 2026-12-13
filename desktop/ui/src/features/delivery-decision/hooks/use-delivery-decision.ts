import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import { listLessons, readIterations, readTaskByKey } from '../service/delivery-decision-api';

/**
 * Lê, de uma vez, a tarefa do ciclo pela chave, as decisões já tomadas e as lições dela. `null` quando a tarefa ainda não entrou no ciclo.
 * Depois de cada ação o painel chama `reload`, e o que estava na tela fica até a leitura nova chegar.
 */
export function useDeliveryDecision(client: EngineClient, projectId: string, taskKey: string | null) {
  const load = useCallback(async () => {
    if (!taskKey) return null;
    const task = await readTaskByKey(client, projectId, taskKey);
    if (!task) return null;
    const [iterations, lessons] = await Promise.all([
      readIterations(client, projectId, task.taskId),
      listLessons(client, projectId, task.taskId)
    ]);
    return { task, iterations, lessons: lessons.lessons };
  }, [client, projectId, taskKey]);
  return useAsyncResource(load, { keepPrevious: true });
}
