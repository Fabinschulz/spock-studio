import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import type { ProjectHarness } from '@/shared/schema';
import { useEffect, useMemo } from 'react';

import { readProjectHarness } from '../service/execution-api';

// Nunca resolve: desligado, o harness fica nulo sem perguntar nada ao motor.
const NEVER = () => new Promise<ProjectHarness>(() => undefined);

/**
 * O harness que o projeto já tem, lido quando a pessoa abre a entrega. Falhar ao ler vale como "não sei" (nulo), nunca como
 * "não tem": o pedido ao agente trata os dois casos de modo diferente.
 *
 * A leitura inclui a conferência de que o harness está na base, e a pessoa a muda por fora (commita na branch principal).
 * Por isso relê ao voltar à janela e a pedido (`reload`); na releitura o valor de antes fica até o novo chegar.
 */
export function useProjectHarness(
  client: EngineClient,
  projectId: string | null,
  enabled: boolean
): { harness: ProjectHarness | null; reload: () => void } {
  const load = useMemo(
    () => (enabled && projectId !== null ? () => readProjectHarness(client, projectId) : NEVER),
    [client, projectId, enabled]
  );
  const resource = useAsyncResource(load, { keepPrevious: true });
  const { reload } = resource;

  useEffect(() => {
    if (!enabled || projectId === null) return;
    window.addEventListener('focus', reload);
    return () => window.removeEventListener('focus', reload);
  }, [enabled, projectId, reload]);

  return { harness: resource.status === 'ready' ? resource.value : null, reload };
}
