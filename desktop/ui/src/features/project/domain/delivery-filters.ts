import type { ContextDelivery } from '@/shared/schema';

import { toolLabel } from './delivery-labels';

export type DeliveryPeriod = 'all' | 'day' | 'week';

export interface DeliveryFilters {
  /** O nome da ferramenta como a lista o mostra ("Cursor"); nulo é todas. */
  tool: string | null;
  /** A intenção como o motor a manda ("development"); nulo é todas. */
  intent: string | null;
  period: DeliveryPeriod;
}

export const NO_FILTERS: DeliveryFilters = { tool: null, intent: null, period: 'all' };

export const PERIODS: readonly { id: DeliveryPeriod; label: string }[] = [
  { id: 'all', label: 'Todo o período' },
  { id: 'day', label: 'Últimas 24 horas' },
  { id: 'week', label: 'Últimos 7 dias' }
];

const PERIOD_SPAN_MS: Record<Exclude<DeliveryPeriod, 'all'>, number> = {
  day: 24 * 60 * 60 * 1000,
  week: 7 * 24 * 60 * 60 * 1000
};

export const hasFilters = (filters: DeliveryFilters): boolean =>
  filters.tool !== null || filters.intent !== null || filters.period !== 'all';

/** `now` vem de quem chama: o domínio não lê o relógio, e o teste fixa o instante. */
function inPeriod(delivery: ContextDelivery, period: DeliveryPeriod, now: number): boolean {
  if (period === 'all') return true;
  const at = Date.parse(delivery.deliveredAt);
  // Sem data que se leia, a entrega não dá para dizer que é recente.
  return !Number.isNaN(at) && at >= now - PERIOD_SPAN_MS[period];
}

export function filterDeliveries(
  deliveries: readonly ContextDelivery[],
  filters: DeliveryFilters,
  now: number
): ContextDelivery[] {
  return deliveries.filter(
    (delivery) =>
      (filters.tool === null || toolLabel(delivery) === filters.tool) &&
      (filters.intent === null || delivery.intent === filters.intent) &&
      inPeriod(delivery, filters.period, now)
  );
}

export interface FilterOption {
  value: string;
  label: string;
  /** Quantas entregas teria com esta opção, sob os outros filtros em vigor. */
  count: number;
}

/**
 * As opções de ferramenta e de intenção que as entregas lidas têm, cada uma com a contagem sob os outros filtros. A opção
 * que o filtro em vigor escolheu fica na lista mesmo com zero, para a pessoa poder desfazê-la.
 */
export function facetOptions(
  deliveries: readonly ContextDelivery[],
  filters: DeliveryFilters,
  now: number,
  facet: 'tool' | 'intent',
  labelOf: (value: string) => string = (value) => value
): FilterOption[] {
  const valueOf = (delivery: ContextDelivery) => (facet === 'tool' ? toolLabel(delivery) : delivery.intent);
  const others = filterDeliveries(deliveries, { ...filters, [facet]: null }, now);
  const counts = new Map<string, number>();
  for (const delivery of deliveries) counts.set(valueOf(delivery), 0);
  for (const delivery of others) counts.set(valueOf(delivery), (counts.get(valueOf(delivery)) ?? 0) + 1);
  return [...counts.entries()]
    .map(([value, count]) => ({ value, label: labelOf(value), count }))
    .sort((a, b) => b.count - a.count || a.label.localeCompare(b.label, 'pt-BR'));
}

export function periodCounts(
  deliveries: readonly ContextDelivery[],
  filters: DeliveryFilters,
  now: number
): Record<DeliveryPeriod, number> {
  const count = (period: DeliveryPeriod) => filterDeliveries(deliveries, { ...filters, period }, now).length;
  return { all: count('all'), day: count('day'), week: count('week') };
}
