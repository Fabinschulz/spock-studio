import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import { listPairs, readParity } from '../service/project-api';

/** Os pares de modernização e os projetos autorizados. São de todos os projetos: a tela mostra os do projeto aberto. */
export function usePairs(client: EngineClient) {
  return useAsyncResource(
    useCallback(() => listPairs(client), [client]),
    { keepPrevious: true }
  );
}

/**
 * Os estados de paridade do par escolhido. Sem par legível (nenhum par, ou um lado fora das pastas autorizadas) nada é pedido
 * ao motor: a leitura resolve em nulo e a tela diz o motivo.
 */
export function useParity(client: EngineClient, pairId: string | null) {
  return useAsyncResource(
    useCallback(() => (pairId ? readParity(client, pairId) : Promise.resolve(null)), [client, pairId]),
    { keepPrevious: true }
  );
}

export type PairsResource = ReturnType<typeof usePairs>;
export type ParityResource = ReturnType<typeof useParity>;
