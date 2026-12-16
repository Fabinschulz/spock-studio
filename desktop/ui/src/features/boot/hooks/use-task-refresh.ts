import { useCallback, useEffect, useRef, useState } from 'react';

import { providerLabel } from '../domain/boot-labels';
import { needsSync, oldestSyncedAt, taskSources } from '../domain/task-freshness';
import type { BootApi } from '../service/boot-api';

export const POLL_MS = 1500;
export const MAX_WAIT_MS = 90_000;

/** `checking`: as fontes ainda estão sendo lidas para saber se a lista precisa sincronizar. */
export type TaskRefreshPhase = 'checking' | 'idle' | 'syncing' | 'failed';

export interface TaskRefresh {
  phase: TaskRefreshPhase;
  /** Quando as fontes sincronizaram pela última vez (a mais antiga); nulo se alguma nunca sincronizou ou não se sabe. */
  syncedAt: string | null;
  /** "Jira", "GitHub" ou os dois: de quem as tarefas vêm. Vazio quando não se sabe. */
  sourceLabel: string;
  /** Sincroniza as fontes agora, mesmo com a leitura recente. */
  refresh: () => void;
}

const sleep = (ms: number, signal: AbortSignal) =>
  new Promise<void>((resolve) => {
    const timer = setTimeout(resolve, ms);
    signal.addEventListener(
      'abort',
      () => {
        clearTimeout(timer);
        resolve();
      },
      { once: true }
    );
  });

/**
 * Mantém a lista de tarefas perto do que está no Jira. O motor só lê o que já foi sincronizado e só sincroniza quando alguém
 * pede, então a lista abre sincronizando as fontes quando a última leitura passou do prazo, e o botão força a leitura.
 * Quando termina, `onSynced` recarrega a lista. Falhar ao ler as fontes nunca esconde a lista: ela segue com o que já havia.
 */
export function useTaskRefresh(api: BootApi, projectId: string, onSynced: () => void): TaskRefresh {
  const [phase, setPhase] = useState<TaskRefreshPhase>('checking');
  const [syncedAt, setSyncedAt] = useState<string | null>(null);
  const [sourceLabel, setSourceLabel] = useState('');
  const onSyncedRef = useRef(onSynced);
  const controller = useRef<AbortController | null>(null);

  useEffect(() => {
    onSyncedRef.current = onSynced;
  });

  const read = useCallback(async () => taskSources(await api.taskSources.list(projectId)), [api, projectId]);

  const show = useCallback((sources: Awaited<ReturnType<typeof read>>) => {
    setSyncedAt(oldestSyncedAt(sources));
    setSourceLabel([...new Set(sources.map((source) => providerLabel(source.provider)))].join(' e '));
  }, []);

  const run = useCallback(
    async (signal: AbortSignal, initial: Awaited<ReturnType<typeof read>>) => {
      setPhase('syncing');
      let failed = false;
      try {
        const asked = initial.filter((source) => source.connectionStatus === 'connected' && !source.syncing);
        const results = await Promise.allSettled(asked.map((source) => api.taskSources.sync(projectId, source.id)));
        let sources = await read();
        // Todas recusadas e nada em curso: o pedido não chegou a rodar. Recusa com a fonte já sincronizando é só outra
        // sincronização na frente (a do clique anterior, por exemplo), e basta esperá-la.
        if (results.length > 0 && results.every((r) => r.status === 'rejected') && !sources.some((s) => s.syncing))
          failed = true;

        const deadline = Date.now() + MAX_WAIT_MS;
        while (sources.some((source) => source.syncing)) {
          if (signal.aborted) return;
          if (Date.now() >= deadline) {
            failed = true;
            break;
          }
          await sleep(POLL_MS, signal);
          if (signal.aborted) return;
          sources = await read();
        }
        if (signal.aborted) return;
        failed ||= sources.some(
          (source) => source.connectionStatus === 'connected' && source.lastSync?.status === 'failed'
        );
        show(sources);
      } catch {
        failed = true;
      }
      if (signal.aborted) return;
      setPhase(failed ? 'failed' : 'idle');
      onSyncedRef.current();
    },
    [api, projectId, read, show]
  );

  useEffect(() => {
    const own = new AbortController();
    controller.current = own;
    read().then(
      async (sources) => {
        if (own.signal.aborted) return;
        show(sources);
        if (needsSync(sources, Date.now()) || sources.some((source) => source.syncing)) await run(own.signal, sources);
        else setPhase('idle');
      },
      // Sem ler as fontes a tela não sabe a idade da lista, mas a lista continua valendo: nada é dito além do que o motor deu.
      () => {
        if (!own.signal.aborted) setPhase('idle');
      }
    );
    return () => own.abort();
  }, [read, run, show]);

  const refresh = useCallback(() => {
    const signal = controller.current?.signal;
    if (!signal || signal.aborted) return;
    void read().then(
      (sources) => run(signal, sources),
      () => setPhase('failed')
    );
  }, [read, run]);

  return { phase, syncedAt, sourceLabel, refresh };
}
