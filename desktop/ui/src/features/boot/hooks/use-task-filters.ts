import { useCallback, useState } from 'react';

import { DEFAULT_FILTERS, type TaskFilters } from '../domain/task-filters';

export function useTaskFilters() {
  const [filters, setFilters] = useState<TaskFilters>(DEFAULT_FILTERS);
  const update = useCallback((patch: Partial<TaskFilters>) => setFilters((current) => ({ ...current, ...patch })), []);
  const clear = useCallback(() => setFilters(DEFAULT_FILTERS), []);
  return { filters, update, clear };
}
