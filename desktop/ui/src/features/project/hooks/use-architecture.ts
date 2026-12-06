import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import { readArchitecture, readModernization } from '../service/project-api';

/**
 * A arquitetura e o plano de modernização são lidos uma vez na área de trabalho: a lista lateral diz o que há em cada um e o
 * painel mostra o detalhe. "Ler de novo" mantém o resultado anterior na tela até o novo chegar.
 */
export function useArchitecture(client: EngineClient, projectId: string) {
  return useAsyncResource(
    useCallback(() => readArchitecture(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
}

export function useModernization(client: EngineClient, projectId: string) {
  return useAsyncResource(
    useCallback(() => readModernization(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
}

export type ArchitectureResource = ReturnType<typeof useArchitecture>;
export type ModernizationResource = ReturnType<typeof useModernization>;
