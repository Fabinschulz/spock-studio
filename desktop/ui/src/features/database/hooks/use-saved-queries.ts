import { useCallback, useState } from 'react';

import { readSavedQueries, removeQuery, saveQuery, writeSavedQueries, type SavedQuery } from '../domain/saved-queries';

/** As consultas que a pessoa guardou neste projeto, neste computador. */
export function useSavedQueries(projectId: string) {
  const [saved, setSaved] = useState<SavedQuery[]>(() => readSavedQueries(projectId));

  const update = useCallback(
    (change: (current: readonly SavedQuery[]) => SavedQuery[]) => {
      setSaved((current) => {
        const next = change(current);
        writeSavedQueries(projectId, next);
        return next;
      });
    },
    [projectId]
  );

  const save = useCallback((name: string, sql: string) => update((current) => saveQuery(current, name, sql)), [update]);
  const remove = useCallback((name: string) => update((current) => removeQuery(current, name)), [update]);

  return { saved, save, remove };
}
