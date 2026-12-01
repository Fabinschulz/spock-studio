import { Button, TextField } from '@mariliz/ui-kit';

import { KIND_LABEL_PLURAL, type HubEntry, type HubKind } from '../domain/hub-entry';
import { applyScope, countByKind, countByStatus, STATUS_FILTERS, type HubFilters } from '../domain/hub-filter';
import styles from '../connections-hub-page.module.scss';

interface HubToolbarProps {
  entries: readonly HubEntry[];
  filters: HubFilters;
  onChange: (filters: HubFilters) => void;
}

const KINDS: readonly (HubKind | 'all')[] = ['all', 'service', 'cloud', 'model'];

export function HubToolbar({ entries, filters, onChange }: HubToolbarProps) {
  // Cada grupo de chips conta o que a escolha do outro grupo e a busca deixam: o número é o que a pessoa veria ao clicar.
  const statusCounts = countByStatus(applyScope(entries, filters));
  const kindCounts = countByKind(applyScope(entries, { query: filters.query, kind: 'all' }));
  const set = (patch: Partial<HubFilters>) => onChange({ ...filters, ...patch });

  return (
    <div className={styles.toolbar}>
      <TextField
        label="Buscar conexões"
        type="search"
        size="small"
        fullWidth
        value={filters.query}
        onChange={(event) => set({ query: event.target.value })}
        placeholder="Nome, ferramenta, conta ou estado"
      />
      <div className={styles.chips} role="group" aria-label="Filtrar por estado">
        {STATUS_FILTERS.map((filter) => (
          <Chip
            key={filter.id}
            label={filter.label}
            count={statusCounts[filter.id]}
            pressed={filters.status === filter.id}
            onClick={() => set({ status: filter.id })}
          />
        ))}
      </div>
      <div className={styles.chips} role="group" aria-label="Filtrar por tipo">
        {KINDS.map((kind) => (
          <Chip
            key={kind}
            label={kind === 'all' ? 'Todos os tipos' : KIND_LABEL_PLURAL[kind]}
            count={kindCounts[kind]}
            pressed={filters.kind === kind}
            onClick={() => set({ kind })}
          />
        ))}
      </div>
    </div>
  );
}

function Chip({
  label,
  count,
  pressed,
  onClick
}: {
  label: string;
  count: number;
  pressed: boolean;
  onClick: () => void;
}) {
  return (
    <Button
      type="button"
      size="small"
      variant={pressed ? 'contained' : 'outlined'}
      aria-pressed={pressed}
      onClick={onClick}
    >
      {label} ({count})
    </Button>
  );
}
