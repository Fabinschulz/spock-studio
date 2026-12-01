import { errorMessage } from '@/shared/api';
import { useReloadable } from '@/shared/hooks';
import { useCallback, useMemo, useState } from 'react';

import { buildEntries, recheckable, type HubEntry } from '../domain/hub-entry';
import type { HubApi } from '../service/hub-api';

export interface RecheckProgress {
  done: number;
  total: number;
}

export function useConnectionsHub(api: HubApi) {
  const load = useCallback(() => api.load(), [api]);
  const hub = useReloadable(load);
  const [progress, setProgress] = useState<RecheckProgress | null>(null);
  const [checking, setChecking] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);

  // A hora é a da leitura: relida, os "há N dias" são recalculados junto com os dados.
  const now = useMemo(() => new Date(), [hub.value]); // eslint-disable-line react-hooks/exhaustive-deps
  const entries = useMemo(() => (hub.value ? buildEntries(hub.value.sources, now) : []), [hub.value, now]);

  const recheck = useCallback(
    async (entry: HubEntry) => {
      if (!entry.recheck) return;
      setChecking(entry.id);
      setMessage(null);
      try {
        await api.recheck(entry.recheck);
      } catch (cause) {
        setMessage(errorMessage(cause, `Não foi possível conferir ${entry.name}.`));
      } finally {
        setChecking(null);
        hub.reload();
      }
    },
    [api, hub]
  );

  const recheckAll = useCallback(async () => {
    const targets = recheckable(entries);
    if (targets.length === 0) return;
    setMessage(null);
    let failed = 0;
    setProgress({ done: 0, total: targets.length });
    for (const [index, entry] of targets.entries()) {
      try {
        // `recheck` existe: é o que `recheckable` garante.
        await api.recheck(entry.recheck!);
      } catch {
        failed += 1;
      }
      setProgress({ done: index + 1, total: targets.length });
    }
    setProgress(null);
    if (failed > 0)
      setMessage(
        failed === 1
          ? 'Uma conexão não pôde ser conferida agora. As outras foram atualizadas.'
          : `${failed} conexões não puderam ser conferidas agora. As outras foram atualizadas.`
      );
    hub.reload();
  }, [api, entries, hub]);

  return {
    hub,
    now,
    entries,
    unavailable: hub.value?.unavailable ?? [],
    busy: progress !== null || checking !== null,
    progress,
    checking,
    message,
    recheck,
    recheckAll
  };
}
