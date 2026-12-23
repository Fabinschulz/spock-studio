import type { DecisionSummary } from '@/shared/schema';

export type DecisionPeriod = 'all' | 'week' | 'month';

export interface DecisionFilters {
  /** A chave de `originKey`; nulo é todas. */
  origin: string | null;
  period: DecisionPeriod;
}

export const NO_DECISION_FILTERS: DecisionFilters = { origin: null, period: 'all' };

export const DECISION_PERIODS: readonly { id: DecisionPeriod; label: string }[] = [
  { id: 'all', label: 'Todo o período' },
  { id: 'week', label: 'Últimos 7 dias' },
  { id: 'month', label: 'Últimos 30 dias' }
];

const DAY_MS = 24 * 60 * 60 * 1000;
const PERIOD_SPAN_MS: Record<Exclude<DecisionPeriod, 'all'>, number> = { week: 7 * DAY_MS, month: 30 * DAY_MS };

/** Registro gravado antes de o motor guardar a origem: não se adivinha de onde veio. */
export const UNKNOWN_ORIGIN = 'unknown';

export const originKey = (decision: DecisionSummary): string => decision.origin ?? UNKNOWN_ORIGIN;

export function originLabel(key: string): string {
  switch (key) {
    case 'manual':
      return 'Registrada por uma pessoa';
    case 'modernization':
      return 'Plano de modernização';
    case 'destination':
      return 'Destino da modernização';
    case UNKNOWN_ORIGIN:
      return 'Sem dado';
    default:
      return key;
  }
}

export const hasDecisionFilters = (filters: DecisionFilters): boolean =>
  filters.origin !== null || filters.period !== 'all';

/** `now` vem de quem chama: o domínio não lê o relógio, e o teste fixa o instante. */
function inPeriod(decision: DecisionSummary, period: DecisionPeriod, now: number): boolean {
  if (period === 'all') return true;
  const at = Date.parse(decision.recordedAt);
  // Sem data que se leia, não dá para dizer que é recente.
  return !Number.isNaN(at) && at >= now - PERIOD_SPAN_MS[period];
}

export function filterDecisions(
  decisions: readonly DecisionSummary[],
  filters: DecisionFilters,
  now: number
): DecisionSummary[] {
  return decisions.filter(
    (decision) =>
      (filters.origin === null || originKey(decision) === filters.origin) && inPeriod(decision, filters.period, now)
  );
}

export interface DecisionOriginOption {
  value: string;
  label: string;
  /** Quantas decisões teria com esta origem, sob o período em vigor. */
  count: number;
}

/** As origens que as decisões lidas têm; a escolhida fica na lista mesmo com zero, para a pessoa poder desfazê-la. */
export function originOptions(
  decisions: readonly DecisionSummary[],
  filters: DecisionFilters,
  now: number
): DecisionOriginOption[] {
  const counts = new Map<string, number>();
  for (const decision of decisions) counts.set(originKey(decision), 0);
  for (const decision of filterDecisions(decisions, { ...filters, origin: null }, now)) {
    counts.set(originKey(decision), (counts.get(originKey(decision)) ?? 0) + 1);
  }
  return [...counts.entries()]
    .map(([value, count]) => ({ value, label: originLabel(value), count }))
    .sort((a, b) => b.count - a.count || a.label.localeCompare(b.label, 'pt-BR'));
}

export function decisionPeriodCounts(
  decisions: readonly DecisionSummary[],
  filters: DecisionFilters,
  now: number
): Record<DecisionPeriod, number> {
  const count = (period: DecisionPeriod) => filterDecisions(decisions, { ...filters, period }, now).length;
  return { all: count('all'), week: count('week'), month: count('month') };
}
