import { ActiveFilters, FilterChip, FilterChipRow, FilterToolbar, type ActiveFilter } from '@/shared/components';
import type { DecisionSummary } from '@/shared/schema';

import {
  DECISION_PERIODS,
  decisionPeriodCounts,
  hasDecisionFilters,
  NO_DECISION_FILTERS,
  originLabel,
  originOptions,
  type DecisionFilters
} from '../../domain/decision-filters';

interface DecisionToolbarProps {
  decisions: readonly DecisionSummary[];
  filters: DecisionFilters;
  now: number;
  shown: number;
  onChange: (filters: DecisionFilters) => void;
}

function activeFilters(filters: DecisionFilters, onChange: (filters: DecisionFilters) => void): ActiveFilter[] {
  const period = DECISION_PERIODS.find((option) => option.id === filters.period);
  return [
    filters.origin !== null
      ? {
          key: 'origin',
          label: `Origem: ${originLabel(filters.origin)}`,
          onRemove: () => onChange({ ...filters, origin: null })
        }
      : null,
    filters.period !== 'all' && period
      ? { key: 'period', label: `Período: ${period.label}`, onRemove: () => onChange({ ...filters, period: 'all' }) }
      : null
  ].filter((filter) => filter !== null);
}

/** Origem e período em chips com contagem; embaixo, o que está filtrando e como limpar. */
export function DecisionToolbar({ decisions, filters, now, shown, onChange }: DecisionToolbarProps) {
  const origins = originOptions(decisions, filters, now);
  const periods = decisionPeriodCounts(decisions, filters, now);
  const total = decisions.length;

  return (
    <FilterToolbar
      count={shown === total ? (total === 1 ? '1 decisão' : `${total} decisões`) : `${shown} de ${total} decisões`}
      footer={
        hasDecisionFilters(filters) ? (
          <ActiveFilters filters={activeFilters(filters, onChange)} onClear={() => onChange(NO_DECISION_FILTERS)} />
        ) : null
      }
    >
      {origins.length > 1 ? (
        <FilterChipRow aria-label="Filtrar decisões por origem">
          {origins.map((origin) => (
            <FilterChip
              key={origin.value}
              label={origin.label}
              count={origin.count}
              selected={filters.origin === origin.value}
              onClick={() => onChange({ ...filters, origin: filters.origin === origin.value ? null : origin.value })}
            />
          ))}
        </FilterChipRow>
      ) : null}
      <FilterChipRow aria-label="Filtrar decisões por período">
        {DECISION_PERIODS.map((period) => (
          <FilterChip
            key={period.id}
            label={period.label}
            count={periods[period.id]}
            selected={filters.period === period.id}
            onClick={() => onChange({ ...filters, period: period.id })}
          />
        ))}
      </FilterChipRow>
    </FilterToolbar>
  );
}
