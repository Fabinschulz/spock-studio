import {
  type ActiveFilter,
  ActiveFilters,
  Disclosure,
  FilterChip,
  FilterChipRow,
  FilterToolbar,
  SearchField,
  SelectInput
} from '@/shared/components';

import { TASK_GROUP_LABEL, type TaskGroupId } from '../../domain/open-items';
import { ALL, NO_ASSIGNEE, PRIORITY_BAND_LABEL, type TaskFacets, type TaskFilters } from '../../domain/task-filters';
import { STALE_AFTER_DAYS, TASK_KIND_LABEL, type TaskSummary } from '../../domain/task-insights';
import styles from './task-toolbar.module.scss';

interface TaskToolbarProps {
  filters: TaskFilters;
  /** As situações que a lista tem, com quantas tarefas cada uma teria sob os demais filtros. */
  statuses: { id: TaskGroupId; count: number }[];
  kinds: TaskSummary['kinds'];
  facets: TaskFacets;
  shown: number;
  total: number;
  /** Quantas tarefas são da pessoa conectada; nulo quando a fonte não diz quem ela é (então o filtro não se oferece). */
  mineCount: number | null;
  onFilter: (patch: Partial<TaskFilters>) => void;
  onClear: () => void;
}

interface FilterSelectProps<T extends string> {
  label: string;
  all: string;
  value: T | null;
  options: { value: T; label: string }[];
  onChange: (value: T | null) => void;
}

function FilterSelect<T extends string>({ label, all, value, options, onChange }: FilterSelectProps<T>) {
  return (
    <SelectInput
      label={label}
      size="small"
      fullWidth={false}
      value={value ?? ALL}
      onChange={(event) => {
        const chosen = String(event.target.value);
        onChange(chosen === ALL ? null : (chosen as T));
      }}
      options={[{ value: ALL, label: all }, ...options]}
    />
  );
}

function activeFiltersOf(filters: TaskFilters, onFilter: TaskToolbarProps['onFilter']): ActiveFilter[] {
  const query = filters.query.trim();
  return [
    query ? { key: 'query', label: `Busca: ${query}`, onRemove: () => onFilter({ query: '' }) } : null,
    filters.mine ? { key: 'mine', label: 'Só minhas', onRemove: () => onFilter({ mine: false }) } : null,
    filters.status
      ? {
          key: 'status',
          label: `Situação: ${TASK_GROUP_LABEL[filters.status]}`,
          onRemove: () => onFilter({ status: null })
        }
      : null,
    filters.kind
      ? { key: 'kind', label: `Tipo: ${TASK_KIND_LABEL[filters.kind]}`, onRemove: () => onFilter({ kind: null }) }
      : null,
    filters.priority
      ? {
          key: 'priority',
          label: `Prioridade: ${PRIORITY_BAND_LABEL[filters.priority]}`,
          onRemove: () => onFilter({ priority: null })
        }
      : null,
    filters.assignee
      ? {
          key: 'assignee',
          label: `Responsável: ${filters.assignee === NO_ASSIGNEE ? 'ninguém' : filters.assignee}`,
          onRemove: () => onFilter({ assignee: null })
        }
      : null,
    filters.stale
      ? { key: 'stale', label: `Paradas há ${STALE_AFTER_DAYS}+ dias`, onRemove: () => onFilter({ stale: false }) }
      : null
  ].filter((filter) => filter !== null);
}

/** Busca e situação à mão; tipo, prioridade e responsável atrás de "Mais filtros"; embaixo, o que está valendo. */
export function TaskToolbar({
  filters,
  statuses,
  kinds,
  facets,
  shown,
  total,
  mineCount,
  onFilter,
  onClear
}: TaskToolbarProps) {
  const assigneeOptions = [
    ...(facets.hasUnassigned ? [{ value: NO_ASSIGNEE, label: 'Sem responsável' }] : []),
    ...facets.assignees.map((name) => ({ value: name, label: name }))
  ];

  return (
    <FilterToolbar
      layout="inline"
      className={styles.toolbar}
      search={
        <SearchField
          density="compact"
          label="Buscar tarefas"
          placeholder="Buscar por ID ou título…"
          value={filters.query}
          onChange={(event) => onFilter({ query: event.target.value })}
        />
      }
      count={shown === total ? (total === 1 ? '1 tarefa' : `${total} tarefas`) : `${shown} de ${total} tarefas`}
      footer={<ActiveFilters filters={activeFiltersOf(filters, onFilter)} onClear={onClear} />}
    >
      {statuses.length > 1 ? (
        <FilterChipRow aria-label="Filtrar tarefas por situação">
          <FilterChip label="Todas" selected={filters.status === null} onClick={() => onFilter({ status: null })} />
          {statuses.map(({ id, count }) => (
            <FilterChip
              key={id}
              label={`${TASK_GROUP_LABEL[id]} (${count})`}
              selected={filters.status === id}
              onClick={() => onFilter({ status: id })}
            />
          ))}
        </FilterChipRow>
      ) : null}
      {mineCount !== null ? (
        <FilterChipRow aria-label="Filtrar tarefas por responsável">
          <FilterChip
            label={`Só minhas (${mineCount})`}
            selected={filters.mine}
            onClick={() => onFilter({ mine: !filters.mine })}
          />
        </FilterChipRow>
      ) : null}
      <Disclosure summary="Mais filtros" className={styles.moreFilters}>
        <div className={styles.advanced}>
          <FilterSelect
            label="Tipo"
            all="Todos"
            value={filters.kind}
            options={kinds.map(({ kind }) => ({ value: kind, label: TASK_KIND_LABEL[kind] }))}
            onChange={(kind) => onFilter({ kind })}
          />
          <FilterSelect
            label="Prioridade"
            all="Todas"
            value={filters.priority}
            options={facets.priorities.map((band) => ({ value: band, label: PRIORITY_BAND_LABEL[band] }))}
            onChange={(priority) => onFilter({ priority })}
          />
          <FilterSelect
            label="Responsável"
            all="Qualquer um"
            value={filters.assignee}
            options={assigneeOptions}
            onChange={(assignee) => onFilter({ assignee })}
          />
        </div>
      </Disclosure>
    </FilterToolbar>
  );
}
