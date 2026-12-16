import { useCallback, useState } from 'react';

import { DEFAULT_FILTERS, type TaskFilters } from '../domain/task-filters';

/** `initial` vale só na abertura (o pedido "minhas"); Limpar volta ao padrão, não a ele. */
export function useTaskFilters(initial?: Partial<TaskFilters>) {
  const [filters, setFilters] = useState<TaskFilters>(() => ({ ...DEFAULT_FILTERS, ...initial }));
  const update = useCallback((patch: Partial<TaskFilters>) => setFilters((current) => ({ ...current, ...patch })), []);
  const clear = useCallback(() => setFilters(DEFAULT_FILTERS), []);
  return { filters, update, clear };
}
