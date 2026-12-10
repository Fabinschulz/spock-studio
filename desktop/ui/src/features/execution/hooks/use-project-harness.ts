import type { EngineClient } from '@/shared/api';
import type { ProjectHarness } from '@/shared/schema';
import { useEffect, useState } from 'react';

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
  const [harness, setHarness] = useState<ProjectHarness | null>(null);

  useEffect(() => {
    if (!enabled || projectId === null) return;
    let active = true;
    readProjectHarness(client, projectId).then(
      (found) => {
        if (active) setHarness(found);
      },
      () => {
        if (active) setHarness(null);
      }
    );
    return () => {
      active = false;
    };
  }, [client, projectId, enabled]);

  return harness;
}
