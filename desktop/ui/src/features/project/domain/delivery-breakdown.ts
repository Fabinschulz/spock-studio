import { verdictStatusLabel } from '@/features/runs';
import type { ContextDeliveryBreakdown, ContextDeliveryEffect } from '@/shared/schema';
import { plural } from '@/shared/utils';

type BreakdownKind = ContextDeliveryBreakdown['kinds'][number];
export type BreakdownCell = BreakdownKind['byQuality'][number]['cell'];

export const NO_DATA = 'Sem dado';

const QUALITY_LABEL: Record<string, string> = {
  complete: 'Entrega completa e atual',
  degraded: 'Entrega com omissão ou fonte velha',
  unknown: NO_DATA
};

/** O que cada faixa diz, com o corte que o motor usou, para a tela nunca escrever um número que não é o dele. */
export function sizeLabel(size: string, manyFrom: number): string {
  if (size === 'few') return manyFrom <= 2 ? 'Poucos arquivos (1)' : `Poucos arquivos (1 a ${manyFrom - 1})`;
  if (size === 'many') return `Muitos arquivos (${manyFrom} ou mais)`;
  return NO_DATA;
}

export function qualityLabel(quality: string): string {
  return QUALITY_LABEL[quality] ?? quality;
}

export interface CellSample {
  /** Execuções que já deram um resultado: concluídas, com ressalvas ou com falha. As abertas não entram. */
  closed: number;
  /** Quantas terminadas faltam para chegar ao mínimo; zero quando já chegou. */
  missing: number;
  enough: boolean;
}

export function cellSample(cell: BreakdownCell, minimum: number): CellSample {
  const closed = cell.completed + cell.completedWithLimitations + cell.failed;
  return { closed, missing: Math.max(0, minimum - closed), enough: closed >= minimum };
}

/** O estado final em contagens, só do que existe. Sem execução nenhuma, "Sem dado". */
export function stateText(cell: BreakdownCell): string {
  const parts = [
    cell.completed > 0 ? plural(cell.completed, 'concluída', 'concluídas') : null,
    cell.completedWithLimitations > 0 ? `${cell.completedWithLimitations} com ressalvas` : null,
    cell.failed > 0 ? `${cell.failed} com falha` : null,
    cell.open > 0 ? `${cell.open} em aberto` : null
  ].filter((part): part is string => part !== null);
  return parts.length === 0 ? NO_DATA : parts.join(', ');
}

/**
 * O veredito em contagens por status, com o nome da régua da fonte. Fonte nula: o tipo não tem veredito. Nunca uma proporção, uma nota ou uma ordem.
 */
export function verdictText(source: string | null, cell: BreakdownCell): string {
  if (source === null) return 'Não se aplica';
  if (cell.verdicts.length === 0) return NO_DATA;
  return cell.verdicts.map((item) => `${verdictStatusLabel(source, item.status)}: ${item.count}`).join('; ');
}

export interface KindBreakdown {
  kind: string;
  source: string | null;
  data: BreakdownKind;
}

/** Cada tipo que recebeu contexto, com a sua fonte de veredito. Motor anterior ao detalhamento: nada. */
export function breakdownKinds(effect: ContextDeliveryEffect): KindBreakdown[] {
  return (effect.breakdown?.kinds ?? []).map((data) => ({ kind: data.kind, source: data.verdictSource, data }));
}

/** Há alguma execução em alguma célula? Sem nenhuma, o detalhamento só repetiria zeros. */
export function hasAnyRun(kinds: readonly KindBreakdown[]): boolean {
  return kinds.some((entry) => entry.data.byQuality.some((row) => row.cell.runs > 0));
}
