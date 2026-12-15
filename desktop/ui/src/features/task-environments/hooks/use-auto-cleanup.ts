import { errorMessage, type EngineClient } from '@/shared/api';
import type { AutoCleanupState } from '@/shared/schema';
import { useCallback, useEffect, useState } from 'react';

import { configureAutoCleanup, readAutoCleanup } from '../service/auto-cleanup-api';

/** A escolha da limpeza automática e o que ela fez da última vez. Cada mudança vale na hora e volta com o estado que o motor guardou. */
export function useAutoCleanup(client: EngineClient) {
  const [state, setState] = useState<AutoCleanupState | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let current = true;
    readAutoCleanup(client).then(
      (read) => current && setState(read),
      (cause) => current && setError(errorMessage(cause, 'Não foi possível ler a limpeza automática.'))
    );
    return () => {
      current = false;
    };
  }, [client]);

  const change = useCallback(
    async (next: { enabled?: boolean; minIdleDays?: number }) => {
      setBusy(true);
      setError(null);
      try {
        setState(await configureAutoCleanup(client, next));
      } catch (cause) {
        setError(errorMessage(cause, 'Não foi possível salvar a escolha.'));
      } finally {
        setBusy(false);
      }
    },
    [client]
  );

  return { state, error, busy, change };
}
