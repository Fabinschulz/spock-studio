import type { EngineClient } from '@/shared/api';
import { useAction, useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import { refreshNotice } from '../domain/knowledge-text';
import { readKnowledge, readKnowledgeMap, refreshKnowledge } from '../service/project-api';
import { useRefreshProgress } from './use-refresh-progress';

/**
 * O índice de conhecimento do projeto: o que os agentes podem ler, o mapa de quem usa quem e a atualização do índice (com o
 * acompanhamento quando ela segue em segundo plano). Vive acima das áreas para elas dividirem a mesma leitura.
 */
export function useKnowledgeIndex(client: EngineClient, projectId: string) {
  const knowledge = useAsyncResource(
    useCallback(() => readKnowledge(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
  // O mapa é um acréscimo: se a leitura dele falha, só a área dele diz isso.
  const map = useAsyncResource(
    useCallback(() => readKnowledgeMap(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
  const { reload: reloadKnowledge } = knowledge;
  const { reload: reloadMap } = map;
  const reload = useCallback(() => {
    reloadKnowledge();
    reloadMap();
  }, [reloadKnowledge, reloadMap]);
  const action = useAction(reload);
  const { progress, follow } = useRefreshProgress(client, projectId, reload);
  const refreshing = action.busy || progress !== null;
  const refresh = () =>
    void action.run(
      async () => {
        const result = await refreshKnowledge(client, projectId);
        if (result.outcome === 'running') follow();
        return result;
      },
      'Não foi possível atualizar o índice do projeto.',
      { success: refreshNotice }
    );

  return { knowledge, map, reload, action, progress, refreshing, refresh };
}

export type KnowledgeIndex = ReturnType<typeof useKnowledgeIndex>;
