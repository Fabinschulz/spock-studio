import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import type { RunOutcomeSeries } from '@/shared/schema';
import { useCallback } from 'react';

import { periodStart } from '../domain/run-filter';
import type { RunPeriod } from '../domain/runs-view';
import { readRunOutcomes } from '../service/runs-api';

export interface OutcomeScope {
  projectId: string | null;
  kinds: readonly string[];
  period: RunPeriod;
  /** Com um estado escolhido a leitura não serve (todas teriam o mesmo resultado): nada é pedido ao motor e o valor é nulo. */
  enabled: boolean;
}

/**
 * Lê a agregação do motor para o mesmo recorte da lista (projeto, tipo e período). O período conta a partir do momento de
 * cada leitura, então "Atualizar" também recalcula "hoje" e "últimos 7 dias"; trocar o recorte volta a "lendo".
 */
export function useRunOutcomes(client: EngineClient, scope: OutcomeScope) {
  const { projectId, period, enabled } = scope;
  // A lista de tipos é nova a cada render; a chave a torna estável para o `useCallback`.
  const kindsKey = scope.kinds.join(',');
  const load = useCallback(async (): Promise<RunOutcomeSeries | null> => {
    if (!enabled) return null;
    const since = periodStart(period, Date.now());
    return readRunOutcomes(client, {
      projectId,
      kinds: kindsKey === '' ? [] : kindsKey.split(','),
      from: since === null ? null : new Date(since).toISOString()
    });
  }, [client, projectId, kindsKey, period, enabled]);
  return useAsyncResource(load, { keepPrevious: true });
}
