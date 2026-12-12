import type { EngineClient } from '@/shared/api';
import type { TaskContext } from '@/shared/schema';
import { useEffect, useState } from 'react';

import { readTaskContext } from '../service/execution-api';

type Task = { key: string | null };

/**
 * O recorte do projeto para a tarefa, lido quando a pessoa abre a entrega ao agente. Falhar ao ler vale como "não sei" (nulo): o pedido então manda o
 * agente buscar o contexto pelas ferramentas do Spock, em vez de fingir que o recorte não tinha nada.
 */
export function useTaskContext(
  client: EngineClient,
  projectId: string | null,
  runId: string,
  goal: string,
  task: Task,
  enabled: boolean
): TaskContext | null {
  const [context, setContext] = useState<TaskContext | null>(null);
  const { key } = task;

  useEffect(() => {
    if (!enabled || projectId === null) return;
    let active = true;
    readTaskContext(client, { projectId, runId, taskKey: key, goal }).then(
      (found) => {
        if (active) setContext(found);
      },
      () => {
        if (active) setContext(null);
      }
    );
    return () => {
      active = false;
    };
  }, [client, projectId, runId, goal, key, enabled]);

  return context;
}
