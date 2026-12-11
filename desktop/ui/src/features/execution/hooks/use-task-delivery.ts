import type { EngineClient } from '@/shared/api';
import type { ProjectTaskDelivery } from '@/shared/schema';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback, useEffect, useRef, useState } from 'react';

import { readTaskDelivery, refreshTaskSources, syncAndReadTaskDelivery } from '../service/execution-api';

type Task = { key: string | null; branch: string };

/**
 * O PR que o agente abriu para a tarefa. Lê o que o Spock já sincronizou assim que a entrega acontece (`enabled`) e, a pedido
 * da pessoa, sincroniza o GitHub antes de ler de novo. Uma falha vale como "ainda não achei": a tela diz isso e deixa
 * procurar outra vez, em vez de travar a execução.
 *
 * Com o PR da tarefa à vista, pede em segundo plano a sincronização das fontes de tarefas, uma vez por tarefa: assim a lista
 * do Início já mostra o estado que a tarefa tem no Jira depois da entrega.
 */
export function useTaskDelivery(
  client: EngineClient,
  projectId: string | null,
  task: Task,
  enabled: boolean
): { delivery: ProjectTaskDelivery | null; searching: boolean; failed: boolean; search: () => Promise<void> } {
  const { key, branch } = task;
  const load = useCallback(
    async () => (enabled && projectId ? await readTaskDelivery(client, projectId, { key, branch }) : null),
    [client, projectId, key, branch, enabled]
  );
  const initial = useAsyncResource(load);
  const [searched, setSearched] = useState<ProjectTaskDelivery | null>(null);
  const [searching, setSearching] = useState(false);
  const [failed, setFailed] = useState(false);

  const search = useCallback(async () => {
    if (!projectId) return;
    setSearching(true);
    setFailed(false);
    try {
      setSearched(await syncAndReadTaskDelivery(client, projectId, { key, branch }));
    } catch {
      setFailed(true);
    } finally {
      setSearching(false);
    }
  }, [client, projectId, key, branch]);

  const read = initial.status === 'ready' ? initial.value : null;
  const delivery = searched ?? read;

  const refreshed = useRef<string | null>(null);
  const hasPullRequest = (delivery?.pullRequests.length ?? 0) > 0;
  useEffect(() => {
    if (!projectId || !hasPullRequest) return;
    const task = `${projectId}:${branch}`;
    if (refreshed.current === task) return;
    refreshed.current = task;
    void refreshTaskSources(client, projectId);
  }, [client, projectId, branch, hasPullRequest]);

  return { delivery, searching, failed: failed || initial.status === 'error', search };
}
