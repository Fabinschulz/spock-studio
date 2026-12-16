import type { EngineClient } from '@/shared/api';
import { useQuietRead } from '@/shared/hooks';
import type { ProjectHarness } from '@/shared/schema';
import { useMemo } from 'react';

import { readProjectHarness } from '../service/execution-api';

/**
 * O harness que o projeto já tem, lido quando a pessoa abre a entrega. Falhar ao ler vale como "não sei" (nulo), nunca como
 * "não tem": o pedido ao agente trata os dois casos de modo diferente.
 */
export function useProjectHarness(
  client: EngineClient,
  projectId: string | null,
  enabled: boolean
): ProjectHarness | null {
  const load = useMemo(
    () => (enabled && projectId !== null ? () => readProjectHarness(client, projectId) : null),
    [client, projectId, enabled]
  );
  return useQuietRead(load);
}
