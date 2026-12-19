import { readUiLocale } from '@/shared/i18n';
import type { ContextDelivery } from '@/shared/schema';
import { formatRecentDate } from '@/shared/utils';

import { toolLabel } from './delivery-labels';

/** Registros antigos só têm a contagem de orçamento, sem a lista dos omitidos. */
export function omittedCount(delivery: Pick<ContextDelivery, 'omittedItems' | 'omitted'>): number {
  return delivery.omittedItems.length > 0 ? delivery.omittedItems.length : delivery.omitted;
}

/** Quanto do orçamento a entrega usou, de 0 a 1; sem orçamento não há razão a dizer. */
export function budgetRatio(delivery: Pick<ContextDelivery, 'usedTokens' | 'budgetTokens'>): number | null {
  return delivery.budgetTokens > 0 ? Math.min(1, delivery.usedTokens / delivery.budgetTokens) : null;
}

export function piecesUsed(delivery: Pick<ContextDelivery, 'selection'>): { used: number; total: number } {
  return {
    used: delivery.selection.filter((entry) => entry.state === 'used').length,
    total: delivery.selection.length
  };
}

function median(values: readonly number[]): number | null {
  if (values.length === 0) return null;
  const sorted = [...values].sort((a, b) => a - b);
  const middle = Math.floor(sorted.length / 2);
  return sorted.length % 2 === 1 ? sorted[middle]! : (sorted[middle - 1]! + sorted[middle]!) / 2;
}

export interface DeliverySummary {
  total: number;
  /** Por ferramenta, da que mais recebeu para a que menos. */
  tools: { label: string; count: number }[];
  /** Mediana de usado ÷ orçamento entre as entregas que têm orçamento; nulo sem nenhuma. */
  budgetMedian: number | null;
  omittedItems: number;
  /** O motivo mais frequente entre os itens que o motor listou como omitidos; nulo se nenhum foi listado. */
  topOmission: { code: string; count: number } | null;
}

/** Só o que as entregas lidas dizem: nada é estimado nem extrapolado para além delas. */
export function summarizeDeliveries(deliveries: readonly ContextDelivery[]): DeliverySummary {
  const tools = new Map<string, number>();
  const codes = new Map<string, number>();
  for (const delivery of deliveries) {
    const tool = toolLabel(delivery);
    tools.set(tool, (tools.get(tool) ?? 0) + 1);
    for (const item of delivery.omittedItems) codes.set(item.code, (codes.get(item.code) ?? 0) + 1);
  }
  const top = [...codes.entries()].sort((a, b) => b[1] - a[1])[0];
  return {
    total: deliveries.length,
    tools: [...tools.entries()]
      .map(([label, count]) => ({ label, count }))
      .sort((a, b) => b.count - a.count || a.label.localeCompare(b.label, 'pt-BR')),
    budgetMedian: median(deliveries.map(budgetRatio).filter((ratio) => ratio !== null)),
    omittedItems: deliveries.reduce((total, delivery) => total + omittedCount(delivery), 0),
    topOmission: top ? { code: top[0], count: top[1] } : null
  };
}

export interface DeliveryDay {
  /** Ano-mês-dia no fuso da pessoa; `sem-data` agrupa as entregas cuja data não se lê. */
  key: string;
  label: string;
  items: ContextDelivery[];
}

const dayKey = (ms: number) => {
  const date = new Date(ms);
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
};

/** Da mais nova para a mais antiga, um grupo por dia ("Hoje", "Ontem", a data). */
export function groupByDay(deliveries: readonly ContextDelivery[], now: number): DeliveryDay[] {
  const timed = deliveries.map((delivery) => ({ delivery, at: Date.parse(delivery.deliveredAt) }));
  timed.sort((a, b) => (Number.isNaN(b.at) ? -Infinity : b.at) - (Number.isNaN(a.at) ? -Infinity : a.at));
  const days: DeliveryDay[] = [];
  for (const { delivery, at } of timed) {
    const valid = !Number.isNaN(at);
    const key = valid ? dayKey(at) : 'sem-data';
    const last = days[days.length - 1];
    if (last?.key === key) last.items.push(delivery);
    else days.push({ key, label: valid ? formatRecentDate(at, now) : 'Sem data', items: [delivery] });
  }
  return days;
}

/** A hora da entrega ("12:10"); um valor que não é data aparece como veio. */
export function timeOfDay(iso: string): string {
  const at = Date.parse(iso);
  if (Number.isNaN(at)) return iso;
  return new Intl.DateTimeFormat(readUiLocale(), { hour: '2-digit', minute: '2-digit' }).format(at);
}
