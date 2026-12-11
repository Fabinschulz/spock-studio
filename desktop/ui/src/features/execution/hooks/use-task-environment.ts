import type { EngineClient } from '@/shared/api';
import type { TaskEnvironment } from '@/shared/schema';
import { useCallback, useEffect, useState } from 'react';

import { readTaskEnvironment } from '../service/execution-api';

export type TaskEnvironmentState =
  { status: 'unknown' } | { status: 'absent' } | { status: 'ready'; environment: TaskEnvironment };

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
  const [state, setState] = useState<TaskEnvironmentState>({ status: 'unknown' });
  const [reads, setReads] = useState(0);

  useEffect(() => {
    if (!enabled || projectId === null) return;
    let active = true;
    readTaskEnvironment(client, projectId, branch).then(
      (environment) => {
        if (active) setState(environment.state === 'ready' ? { status: 'ready', environment } : { status: 'absent' });
      },
      () => {
        if (active) setState({ status: 'absent' });
      }
    );
    return () => {
      active = false;
    };
  }, [client, projectId, branch, enabled, reads]);

  const reload = useCallback(() => setReads((count) => count + 1), []);

  return { state, reload };
}
