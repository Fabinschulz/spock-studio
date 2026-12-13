import type { EngineClient } from '@/shared/api';
import { useAsyncResource, type Resource } from '@/shared/hooks';
import { useCallback, useEffect } from 'react';

import { readCycle, type CycleSnapshot } from '../service/cycle-api';

export type CycleResource = Resource<CycleSnapshot | null> & { reload: () => void; refreshing: boolean };

/**
 * A tarefa do ciclo e as decisões dela. Como na Execução, cada leitura sincroniza os adaptadores: ao abrir, ao voltar à janela e a
 * pedido. O que está na tela fica até a leitura nova chegar, e `null` quer dizer "a tarefa ainda não entrou no ciclo" (não é erro).
 */
export function useCycle(client: EngineClient, projectId: string, key: string): CycleResource {
  const load = useCallback(() => readCycle(client, projectId, key), [client, projectId, key]);
  const resource = useAsyncResource(load, { keepPrevious: true });
  const { reload } = resource;
  useEffect(() => {
    window.addEventListener('focus', reload);
    return () => window.removeEventListener('focus', reload);
  }, [reload]);
  return resource;
}
