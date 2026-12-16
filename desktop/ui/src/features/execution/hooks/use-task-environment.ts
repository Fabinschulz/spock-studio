import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import type { TaskEnvironment } from '@/shared/schema';
import { useMemo } from 'react';

import { readTaskEnvironment } from '../service/execution-api';

export type TaskEnvironmentState =
  { status: 'unknown' } | { status: 'absent' } | { status: 'ready'; environment: TaskEnvironment };

// Nunca resolve: desligado, o estado fica "unknown" sem perguntar nada ao motor.
const NEVER = () => new Promise<TaskEnvironment>(() => undefined);

/**
 * O ambiente isolado da tarefa, só para ler. Só pergunta se ele já existe quando a pessoa abre a entrega (`enabled`); quem o
 * cria é o cartão Preparação do projeto (`repo.prepare`), que depois pede `reload`. Falhar ao perguntar vale como "ainda não
 * há": o cartão oferece preparar, e o motor recusa o que não puder.
 */
export function useTaskEnvironment(
  client: EngineClient,
  projectId: string | null,
  branch: string,
  enabled: boolean
): {
  state: TaskEnvironmentState;
  /** Relê o ambiente: usado quando a preparação do projeto o criou. */
  reload: () => void;
} {
  const load = useMemo(
    () => (enabled && projectId !== null ? () => readTaskEnvironment(client, projectId, branch) : NEVER),
    [client, projectId, branch, enabled]
  );
  // Na releitura o estado de antes fica na tela até o novo chegar, como o cartão de preparação espera.
  const resource = useAsyncResource(load, { keepPrevious: true });

  const state: TaskEnvironmentState =
    resource.status === 'loading'
      ? { status: 'unknown' }
      : resource.status === 'ready' && resource.value.state === 'ready'
        ? { status: 'ready', environment: resource.value }
        : { status: 'absent' };

  return { state, reload: resource.reload };
}
