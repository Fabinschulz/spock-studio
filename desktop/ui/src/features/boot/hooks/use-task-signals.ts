import { useEffect, useState } from 'react';

import { NO_SIGNAL_SOURCES, type TaskSignalSources } from '../domain/task-signals';
import type { BootApi } from '../service/boot-api';

async function attempt<T>(read: () => Promise<T>): Promise<T | null> {
  try {
    return await read();
  } catch {
    // Sem a leitura não há selo daquela origem; a lista de tarefas não depende dela e nada é dito além do que se sabe.
    return null;
  }
}

/** O que o Spock já tem de cada tarefa. Relê quando a lista é relida, porque uma sincronização pode ter achado o pull request. */
export function useTaskSignals(api: BootApi, projectId: string, readAt: unknown): TaskSignalSources {
  const [sources, setSources] = useState<TaskSignalSources>(NO_SIGNAL_SOURCES);

  useEffect(() => {
    let active = true;
    void Promise.all([
      attempt(() => api.signals.workspaces(projectId)),
      attempt(() => api.signals.runs(projectId)),
      attempt(() => api.signals.pipeline(projectId))
    ]).then(([workspaces, runs, pipeline]) => {
      if (active) setSources({ workspaces, runs, pipeline });
    });
    return () => {
      active = false;
    };
  }, [api, projectId, readAt]);

  return sources;
}
