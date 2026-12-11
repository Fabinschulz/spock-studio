import { errorMessage, type EngineClient } from '@/shared/api';
import type { TaskEnvironment } from '@/shared/schema';
import { useCallback, useEffect, useState } from 'react';

import { prepareTaskEnvironment, readTaskEnvironment } from '../service/execution-api';

export type TaskEnvironmentState =
  | { status: 'unknown' }
  | { status: 'absent' }
  | { status: 'preparing' }
  | { status: 'ready'; environment: TaskEnvironment }
  | { status: 'failed'; message: string };

/**
 * O ambiente isolado da tarefa. Só pergunta se ele já existe quando a pessoa abre a entrega (`enabled`); criar é sempre um
 * gesto dela (`prepare`), nunca um efeito de abrir a tela. Falhar ao perguntar vale como "ainda não há": a tela oferece
 * preparar, e o motor recusa o que não puder.
 */
export function useTaskEnvironment(
  client: EngineClient,
  projectId: string | null,
  branch: string,
  enabled: boolean
): {
  state: TaskEnvironmentState;
  prepare: (briefFor: (workspacePath: string | null) => string) => Promise<void>;
  /** Relê o ambiente: usado quando outro caminho (a preparação do projeto) o criou. */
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

  const prepare = useCallback(
    async (briefFor: (workspacePath: string | null) => string) => {
      if (projectId === null) return;
      setState({ status: 'preparing' });
      try {
        let environment = await prepareTaskEnvironment(client, projectId, branch, briefFor(null));
        if (environment.worktreePath !== null) {
          // O caminho só existe depois de criar: o pedido guardado ao lado da pasta passa a mandar trabalhar nela, em vez de
          // mandar criar a branch. Repetir o preparo só regrava o pedido; se falhar, o ambiente continua pronto.
          environment = await prepareTaskEnvironment(
            client,
            projectId,
            branch,
            briefFor(environment.worktreePath)
          ).catch(() => environment);
        }
        setState({ status: 'ready', environment });
      } catch (cause) {
        setState({ status: 'failed', message: errorMessage(cause, 'Não foi possível preparar o ambiente.') });
      }
    },
    [client, projectId, branch]
  );

  const reload = useCallback(() => setReads((count) => count + 1), []);

  return { state, prepare, reload };
}
