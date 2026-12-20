import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback, useState } from 'react';

import { readReadiness } from '../service/task-readiness-api';

export interface ReadinessBlock {
  /** Quantas perguntas obrigatórias seguem sem resposta; zero quando a tarefa não está impedida ou nunca foi avaliada. */
  blockingOpen: number;
  /** A tarefa já esteve impedida nesta tela: o painel segue à vista depois da última resposta, para a pessoa ler que a tarefa foi liberada. */
  wasBlocked: boolean;
  reload: () => void;
}

/**
 * Só lê a última avaliação gravada (não avalia nem grava nada) para a tela esconder o que o motor já recusaria. Se a leitura falha, a tela não inventa
 * impedimento: quem barra de verdade é o motor, que recusa o pedido ao agente com `TASK_BLOCKED`.
 */
export function useReadinessBlock(
  client: EngineClient,
  projectId: string | null,
  taskKey: string | null,
  enabled: boolean
): ReadinessBlock {
  const load = useCallback(
    () => (enabled && projectId && taskKey ? readReadiness(client, projectId, taskKey) : Promise.resolve(null)),
    [client, projectId, taskKey, enabled]
  );
  const resource = useAsyncResource(load, { keepPrevious: true });
  const view = resource.status === 'ready' ? resource.value : null;
  const blockingOpen =
    view?.state === 'blocked'
      ? (view.round?.questions ?? []).filter((question) => question.blocking && question.status === 'open').length
      : 0;
  const [wasBlocked, setWasBlocked] = useState(false);
  if (blockingOpen > 0 && !wasBlocked) setWasBlocked(true);
  return { blockingOpen, wasBlocked, reload: resource.reload };
}
