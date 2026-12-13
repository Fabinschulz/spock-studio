import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import { prepareQaHandoff } from '../service/qa-handoff-api';

/**
 * Lê a worktree da tarefa ao abrir e de novo a pedido (`reload`). É só leitura (git, arquivos de modelo, mapa de rotas, ticket sincronizado):
 * a primeira leitura pode levar alguns segundos por causa do mapa de rotas, então a tela mostra que está lendo em vez de um cartão vazio.
 */
export function useQaHandoff(client: EngineClient, projectId: string, branch: string) {
  const load = useCallback(() => prepareQaHandoff(client, { projectId, branch }), [client, projectId, branch]);
  return useAsyncResource(load, { keepPrevious: true });
}
