import { FilterChip, FilterChipRow, FilterToolbar, SearchField } from '@/shared/components';

import { KIND_LABEL_PLURAL, type HubEntry, type HubKind } from '../domain/hub-entry';
import { applyScope, countByKind, countByStatus, STATUS_FILTERS, type HubFilters } from '../domain/hub-filter';
import { useSlashFocusSearch } from '../hooks/use-slash-focus-search';

interface HubToolbarProps {
  entries: readonly HubEntry[];
  filters: HubFilters;
  onChange: (filters: HubFilters) => void;
}

const KINDS: readonly (HubKind | 'all')[] = ['all', 'service', 'cloud', 'model'];
const SEARCH_ID = 'connections-hub-search';

export function HubToolbar({ entries, filters, onChange }: HubToolbarProps) {
  // Cada grupo conta o que o outro filtro e a busca deixam: o número é o que a pessoa veria ao clicar.
  const statusCounts = countByStatus(applyScope(entries, filters));
  const kindCounts = countByKind(applyScope(entries, { query: filters.query, kind: 'all' }));
  const set = (patch: Partial<HubFilters>) => onChange({ ...filters, ...patch });
  useSlashFocusSearch(SEARCH_ID);

  return (
    <FilterToolbar
      layout="inline"
      search={
        <SearchField
          id={SEARCH_ID}
          density="compact"
          label="Buscar conexões"
          placeholder="Buscar conexões"
          shortcut="/"
          value={filters.query}
          onChange={(event) => set({ query: event.target.value })}
        />
      }
    >
      <FilterChipRow aria-label="Filtrar por estado">
        {STATUS_FILTERS.map((filter) => (
          <FilterChip
            key={filter.id}
            label={filter.label}
            count={statusCounts[filter.id]}
            selected={filters.status === filter.id}
            onClick={() => set({ status: filter.id })}
          />
        ))}
      </FilterChipRow>
      <FilterChipRow aria-label="Filtrar por tipo">
        {KINDS.map((kind) => (
          <FilterChip
            key={kind}
            label={kind === 'all' ? 'Todos os tipos' : KIND_LABEL_PLURAL[kind]}
            count={kindCounts[kind]}
            selected={filters.kind === kind}
            onClick={() => set({ kind })}
          />
        ))}
      </FilterChipRow>
    </FilterToolbar>
  );
}
