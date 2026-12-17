import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import { readQaFlow } from '../service/qa-handoff-api';

/** Lê o andamento dos testes de interface só quando a pessoa abre o fluxo: o cartão em si não custa uma leitura a mais. */
export function useQaFlow(client: EngineClient, projectId: string, assessmentId: string | null) {
  const load = useCallback(() => readQaFlow(client, { projectId, assessmentId }), [client, projectId, assessmentId]);
  return useAsyncResource(load, { keepPrevious: true });
}
