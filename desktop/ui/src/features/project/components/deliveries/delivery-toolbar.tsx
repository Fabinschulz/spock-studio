import { intentLabel } from '@/features/context';
import { ActiveFilters, FilterChip, FilterChipRow, FilterToolbar, type ActiveFilter } from '@/shared/components';
import type { ContextDelivery } from '@/shared/schema';

import {
  facetOptions,
  hasFilters,
  NO_FILTERS,
  PERIODS,
  periodCounts,
  type DeliveryFilters
} from '../../domain/delivery-filters';

interface DeliveryToolbarProps {
  deliveries: readonly ContextDelivery[];
  filters: DeliveryFilters;
  now: number;
  shown: number;
  onChange: (filters: DeliveryFilters) => void;
}

function activeFilters(filters: DeliveryFilters, onChange: (filters: DeliveryFilters) => void): ActiveFilter[] {
  const period = PERIODS.find((option) => option.id === filters.period);
  return [
    filters.tool !== null
      ? { key: 'tool', label: `Ferramenta: ${filters.tool}`, onRemove: () => onChange({ ...filters, tool: null }) }
      : null,
    filters.intent !== null
      ? {
          key: 'intent',
          label: `Intenção: ${intentLabel(filters.intent)}`,
          onRemove: () => onChange({ ...filters, intent: null })
        }
      : null,
    filters.period !== 'all' && period
      ? { key: 'period', label: `Período: ${period.label}`, onRemove: () => onChange({ ...filters, period: 'all' }) }
      : null
  ].filter((filter) => filter !== null);
}

/** Ferramenta, intenção e período em chips com contagem; embaixo, o que está filtrando e como limpar. */
export function DeliveryToolbar({ deliveries, filters, now, shown, onChange }: DeliveryToolbarProps) {
  const tools = facetOptions(deliveries, filters, now, 'tool');
  const intents = facetOptions(deliveries, filters, now, 'intent', intentLabel);
  const periods = periodCounts(deliveries, filters, now);
  const total = deliveries.length;

  return (
    <FilterToolbar
      count={shown === total ? (total === 1 ? '1 entrega' : `${total} entregas`) : `${shown} de ${total} entregas`}
      footer={
        hasFilters(filters) ? (
          <ActiveFilters filters={activeFilters(filters, onChange)} onClear={() => onChange(NO_FILTERS)} />
        ) : null
      }
    >
      {tools.length > 1 ? (
        <FilterChipRow aria-label="Filtrar entregas por ferramenta">
          {tools.map((tool) => (
            <FilterChip
              key={tool.value}
              label={tool.label}
              count={tool.count}
              selected={filters.tool === tool.value}
              onClick={() => onChange({ ...filters, tool: filters.tool === tool.value ? null : tool.value })}
            />
          ))}
        </FilterChipRow>
      ) : null}
      {intents.length > 1 ? (
        <FilterChipRow aria-label="Filtrar entregas por intenção">
          {intents.map((intent) => (
            <FilterChip
              key={intent.value}
              label={intent.label}
              count={intent.count}
              selected={filters.intent === intent.value}
              onClick={() => onChange({ ...filters, intent: filters.intent === intent.value ? null : intent.value })}
            />
          ))}
        </FilterChipRow>
      ) : null}
      <FilterChipRow aria-label="Filtrar entregas por período">
        {PERIODS.map((period) => (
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
