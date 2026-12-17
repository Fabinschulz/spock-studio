import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import { readBlockers } from '../service/blockers-api';

/** Lê ao abrir e de novo a pedido (`reload`), deixando na tela o que já estava lido enquanto a nova leitura não chega. */
export function useBlockers(client: EngineClient, projectId: string) {
  const load = useCallback(() => readBlockers(client, projectId), [client, projectId]);
  return useAsyncResource(load, { keepPrevious: true });
}
