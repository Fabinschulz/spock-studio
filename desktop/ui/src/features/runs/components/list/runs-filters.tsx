import type { SelectedProject } from '@/features/project-selection';
import { ActiveFilters, FilterChip, FilterChipRow, FilterToolbar, SearchField, SelectInput } from '@/shared/components';
import type { ReactNode } from 'react';

import { EFFECT_LABEL, EFFECT_ORDER } from '../../domain/run-effect';
import { KIND_GROUP_LABEL, kindOptions, type RunKindGroup } from '../../domain/run-kinds';
import { STATE_OPTIONS } from '../../domain/run-labels';
import { activeFilters, ALL, NO_FILTERS, PERIOD_LABEL, type RunPeriod, type RunsView } from '../../domain/runs-view';
import styles from './runs-filters.module.scss';

const SEARCH_ID = 'runs-search';

const PERIODS: { value: RunPeriod; label: string }[] = [
  { value: ALL, label: 'Todo o período' },
  { value: 'today', label: PERIOD_LABEL.today },
  { value: 'week', label: PERIOD_LABEL.week },
  { value: 'month', label: PERIOD_LABEL.month }
];

const GROUPS: { value: RunKindGroup | typeof ALL; label: string }[] = [
  { value: ALL, label: 'Todos os tipos' },
  { value: 'requests', label: KIND_GROUP_LABEL.requests },
  { value: 'settings', label: KIND_GROUP_LABEL.settings }
];

const STATE_CHOICES = [{ label: 'Todos os estados', value: ALL }, ...STATE_OPTIONS];
const EFFECT_CHOICES = [
  { label: 'Qualquer efeito', value: ALL },
  ...EFFECT_ORDER.map((effect) => ({ label: EFFECT_LABEL[effect], value: effect }))
];

interface RunsFiltersProps {
  view: RunsView;
  onChange: (patch: Partial<RunsView>) => void;
  /** O projeto aberto; sem ele não há o que escolher entre "todos" e "só este". */
  project: SelectedProject | null;
  /** Quantas das já carregadas passam pelos filtros; ausente quando nenhum filtro local está em vigor. */
  count?: ReactNode;
}

/** Busca, período, tipo, estado e efeito. Cada filtro em vigor vira um chip que se remove sozinho. */
export function RunsFilters({ view, onChange, project, count }: RunsFiltersProps) {
  const kinds = [{ label: 'Todos os tipos', value: ALL }, ...kindOptions(view.group === ALL ? null : view.group)];
  return (
    <FilterToolbar
      layout="inline"
      trailing={
        <div className={styles.filters}>
          <SelectInput
            label="Tipo"
            size="small"
            fullWidth={false}
            value={view.kind}
            onChange={(event) => onChange({ kind: String(event.target.value) })}
            options={kinds}
          />
          <SelectInput
            label="Estado"
            size="small"
            fullWidth={false}
            value={view.state}
            onChange={(event) => onChange({ state: String(event.target.value) })}
            options={STATE_CHOICES}
          />
          <SelectInput
            label="Efeito"
            size="small"
            fullWidth={false}
            value={view.effect}
            onChange={(event) => onChange({ effect: event.target.value as RunsView['effect'] })}
            options={EFFECT_CHOICES}
          />

          <FilterChipRow aria-label="Modo de visualização">
            <FilterChip label="Lista" selected={view.layout === 'list'} onClick={() => onChange({ layout: 'list' })} />
            <FilterChip
              label="Quadro"
              selected={view.layout === 'board'}
              onClick={() => onChange({ layout: 'board' })}
            />
          </FilterChipRow>
        </div>
      }
      search={
        <SearchField
          id={SEARCH_ID}
          label="Buscar nas execuções"
          placeholder="Nome, motivo, projeto ou estado"
          density="compact"
          value={view.query}
          onChange={(event) => onChange({ query: event.target.value })}
        />
      }
      count={count}
      footer={
        <ActiveFilters
          filters={activeFilters(view, project?.displayName ?? null).map((filter) => ({
            key: filter.key,
            label: filter.label,
            onRemove: () => onChange(filter.clear)
          }))}
          onClear={() => onChange(NO_FILTERS)}
          clearLabel="Limpar"
        />
      }
    >
      <FilterChipRow aria-label="Período">
        {PERIODS.map((period) => (
          <FilterChip
            key={period.value}
            label={period.label}
            selected={view.period === period.value}
            onClick={() => onChange({ period: period.value })}
          />
        ))}
      </FilterChipRow>
      <FilterChipRow aria-label="Grupo de tipos">
        {GROUPS.map((group) => (
          <FilterChip
            key={group.value}
            label={group.label}
            selected={view.group === group.value}
            onClick={() => onChange({ group: group.value })}
          />
        ))}
      </FilterChipRow>
      {project ? (
        <FilterChipRow aria-label="Filtrar por projeto">
          <FilterChip
            label="Todos os projetos"
            selected={!view.onlyProject}
            onClick={() => onChange({ onlyProject: false })}
          />
          <FilterChip
            label={`Só ${project.displayName}`}
            selected={view.onlyProject}
            onClick={() => onChange({ onlyProject: true })}
          />
        </FilterChipRow>
      ) : null}
    </FilterToolbar>
  );
}
