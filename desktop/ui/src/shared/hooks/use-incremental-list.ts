import { useCallback, useState } from 'react';

export interface IncrementalList<T> {
  visible: readonly T[];
  /** Quantos ainda não aparecem. */
  hidden: number;
  /** Mostra mais um lote. */
  showMore: () => void;
}

/**
 * Lista longa revelada aos poucos, sem montar tudo de uma vez. Trocar `resetKey` (um filtro novo, outra ordenação) volta ao
 * primeiro lote: o que estava aberto antes não vale para a lista nova.
 */
export function useIncrementalList<T>(
  items: readonly T[],
  { initial, step = initial }: { initial: number; step?: number },
  resetKey: string = ''
): IncrementalList<T> {
  const [state, setState] = useState({ key: resetKey, count: initial });
  const count = state.key === resetKey ? state.count : initial;
  const showMore = useCallback(
    () =>
      setState((previous) => ({
        key: resetKey,
        count: (previous.key === resetKey ? previous.count : initial) + step
      })),
    [resetKey, initial, step]
  );
  return { visible: items.slice(0, count), hidden: Math.max(0, items.length - count), showMore };
}
