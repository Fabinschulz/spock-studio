import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import { readConnections, readData } from '../service/data-api';

/** Os dados de teste da avaliação. Ler de novo mantém o que estava na tela até o novo estado chegar. */
export function useTestData(client: EngineClient, projectId: string, assessmentId: string) {
  return useAsyncResource(
    useCallback(() => readData(client, projectId, assessmentId), [client, projectId, assessmentId]),
    { keepPrevious: true }
  );
}

export function useConnections(client: EngineClient, projectId: string) {
  return useAsyncResource(
    useCallback(() => readConnections(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
}
