import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import { useCallback } from 'react';

import type { PeriodId } from '../domain/usage-period';
import { periodRange } from '../domain/usage-period';
import { readUsage } from '../service/usage-api';

/**
 * Trocar o período ou o projeto lê de novo e volta a "lendo". O período é contado a partir do momento de cada leitura,
 * então "Tentar de novo" também recalcula as datas.
 */
export function useUsage(client: EngineClient, { period, projectId }: { period: PeriodId; projectId: string | null }) {
  const load = useCallback(
    () => readUsage(client, { projectId, range: periodRange(period, new Date()) }),
    [client, period, projectId]
  );
  return useAsyncResource(load);
}
