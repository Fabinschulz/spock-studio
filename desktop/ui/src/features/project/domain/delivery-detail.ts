import { codeFromReason, omissionHeadline, omissionLabel, pieceInfo, sectionLabel } from '@/features/context';
import type { Tone } from '@/shared/components';
import type { ContextDelivery } from '@/shared/schema';

import { CLASSIFICATION_ORDER, classificationInfo } from './delivery-labels';

type Source = ContextDelivery['sources'][number];
type SelectionEntry = ContextDelivery['selection'][number];

export interface OriginGroup {
  section: string;
  label: string;
  count: number;
}

/** O que entrou no pacote, por assunto e com a contagem, na ordem em que o pacote o trouxe. */
export function originGroups(sources: readonly Source[]): OriginGroup[] {
  const counts = new Map<string, number>();
  for (const source of sources) counts.set(source.section, (counts.get(source.section) ?? 0) + 1);
  return [...counts.entries()].map(([section, count]) => ({ section, label: sectionLabel(section), count }));
}

export interface PieceRow {
  piece: string;
  label: string;
  /** O que a peça quer dizer, quando o nome técnico não basta. */
  plain: string | null;
  state: 'used' | 'skipped' | 'empty' | 'other';
  stateLabel: string;
  tone: Tone;
  /** Quantos itens a peça trouxe, ou o motivo de ter ficado de fora. */
  detail: string | null;
}

const STATE: Record<string, { state: PieceRow['state']; label: string; tone: Tone }> = {
  used: { state: 'used', label: 'usou', tone: 'success' },
  skipped: { state: 'skipped', label: 'pulou', tone: 'warning' },
  empty: { state: 'empty', label: 'vazio', tone: 'neutral' },
  not_applicable: { state: 'other', label: 'não se aplica', tone: 'neutral' }
};

function pieceDetail(entry: SelectionEntry): string | null {
  if (entry.state === 'used') {
    const items = `${entry.itemCount ?? 0} item(ns)`;
    return (entry.omittedCount ?? 0) > 0 ? `${items}, ${entry.omittedCount} de fora` : items;
  }
  if (!entry.reason) return null;
  const code = codeFromReason(entry.reason);
  return code ? omissionLabel(code) : entry.reason;
}

/** As peças que a política de contexto avaliou, cada uma com o estado em texto: a marca visual nunca vai sozinha. */
export function pieceRows(selection: readonly SelectionEntry[]): PieceRow[] {
  return selection.map((entry) => {
    const info = pieceInfo(entry.piece);
    const state = STATE[entry.state] ?? { state: 'other' as const, label: entry.state, tone: 'neutral' as const };
    return {
      piece: entry.piece,
      label: info.label,
      plain: info.plain,
      state: state.state,
      stateLabel: state.label,
      tone: state.tone,
      detail: pieceDetail(entry)
    };
  });
}

export interface ClassifiedItems {
  code: string;
  label: string;
  tone: Tone;
  items: Source[];
}

/** Os itens agrupados por classificação, do declarado ao inferido; uma classificação nova vai depois das conhecidas. */
export function itemsByClassification(sources: readonly Source[]): ClassifiedItems[] {
  const known = new Set<string>(CLASSIFICATION_ORDER);
  const codes = [
    ...CLASSIFICATION_ORDER,
    ...[...new Set(sources.map((source) => source.classification))].filter((code) => !known.has(code))
  ];
  return codes
    .map((code) => ({
      code,
      ...classificationInfo(code),
      items: sources.filter((source) => source.classification === code)
    }))
    .filter((group) => group.items.length > 0);
}

/** Mostra só os `limit` primeiros itens, contando por todos os grupos; o resto é dito, não escondido em silêncio. */
export function limitItems(groups: readonly ClassifiedItems[], limit: number | null): ClassifiedItems[] {
  if (limit === null) return [...groups];
  let left = limit;
  const limited: ClassifiedItems[] = [];
  for (const group of groups) {
    if (left <= 0) break;
    limited.push({ ...group, items: group.items.slice(0, left) });
    left -= group.items.length;
  }
  return limited;
}

export interface OmissionGroup {
  code: string;
  headline: string;
  count: number;
  /** Os itens que o motor listou; vazio nos registros antigos, que só têm a contagem. */
  refs: string[];
}

/** O que ficou de fora, por motivo, do mais frequente ao menos. */
export function omissionGroups(delivery: Pick<ContextDelivery, 'omittedItems' | 'omitted'>): OmissionGroup[] {
  if (delivery.omittedItems.length === 0) {
    // Antes da lista dos omitidos, o motor só contava o que passou do orçamento.
    return delivery.omitted > 0
      ? [{ code: 'budget', headline: omissionHeadline('budget'), count: delivery.omitted, refs: [] }]
      : [];
  }
  const groups = new Map<string, OmissionGroup>();
  for (const item of delivery.omittedItems) {
    const group = groups.get(item.code) ?? {
      code: item.code,
      headline: omissionHeadline(item.code),
      count: 0,
      refs: []
    };
    group.count += 1;
    group.refs.push(item.ref);
    groups.set(item.code, group);
  }
  return [...groups.values()].sort((a, b) => b.count - a.count);
}
