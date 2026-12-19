import type { RunOutcomeSeries } from '@/shared/schema';

/** Quantas execuções terminadas o gráfico exige: com menos, as barras sugeririam uma tendência que os dados não sustentam. */
export const MIN_OUTCOME_RUNS = 10;

/** Quantas marcas de data o eixo mostra no máximo; as demais ficam na dica e na tabela. */
const MAX_AXIS_LABELS = 8;

export type RunOutcome = 'completed' | 'limited' | 'failed';

export const OUTCOME_LABEL: Record<RunOutcome, string> = {
  failed: 'Falhou',
  limited: 'Concluída com ressalvas',
  completed: 'Concluída'
};

export type OutcomeUnit = 'day' | 'week';

/** Um dia, ou uma semana de segunda a domingo, como o motor contou. */
export interface OutcomeBar {
  /** O primeiro dia do balde, `yyyy-MM-dd`. */
  start: string;
  /** Dia e mês, para o eixo. */
  short: string;
  /** O período inteiro por extenso, para a dica e a tabela. */
  full: string;
  completed: number;
  limited: number;
  failed: number;
}

export type OutcomeReading =
  | { kind: 'none' }
  | { kind: 'few'; closed: number; missing: number; unit: OutcomeUnit; bars: OutcomeBar[]; outside: number }
  | { kind: 'single'; closed: number; unit: OutcomeUnit; bars: OutcomeBar[]; outside: number }
  | {
      kind: 'chart';
      /** As terminadas dentro das barras desenhadas. */
      closed: number;
      unit: OutcomeUnit;
      bars: OutcomeBar[];
      counts: Record<RunOutcome, number>;
      /** Terminadas de semanas mais antigas que o teto de barras: contam no recorte, não no desenho. */
      outside: number;
      /** De quando a quando as barras cobrem, por extenso. */
      from: string;
      to: string;
    };

const pad = (value: number) => String(value).padStart(2, '0');

const dayParts = (day: string): [number, number, number] | null => {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(day);
  return match ? [Number(match[1]), Number(match[2]), Number(match[3])] : null;
};

/** `yyyy-MM-dd` em `dd/MM/yyyy`; um texto que não é data volta como veio. */
export function formatDay(day: string): string {
  const found = dayParts(day);
  return found ? `${pad(found[2])}/${pad(found[1])}/${found[0]}` : day;
}

/** `yyyy-MM-dd` em `dd/MM`. */
export function shortDay(day: string): string {
  const found = dayParts(day);
  return found ? `${pad(found[2])}/${pad(found[1])}` : day;
}

/** Soma dias a uma data de calendário, sem passar por fuso: é só aritmética de dias. */
export function addDays(day: string, amount: number): string {
  const found = dayParts(day);
  if (!found) return day;
  const moved = new Date(Date.UTC(found[0], found[1] - 1, found[2] + amount));
  return `${moved.getUTCFullYear()}-${pad(moved.getUTCMonth() + 1)}-${pad(moved.getUTCDate())}`;
}

export const unitOf = (granularity: string): OutcomeUnit => (granularity === 'week' ? 'week' : 'day');

/** O último dia do balde: o próprio dia, ou o domingo da semana. */
export const bucketEnd = (start: string, unit: OutcomeUnit): string => (unit === 'week' ? addDays(start, 6) : start);

function barOf(bucket: RunOutcomeSeries['buckets'][number], unit: OutcomeUnit): OutcomeBar {
  return {
    start: bucket.start,
    short: shortDay(bucket.start),
    full:
      unit === 'week'
        ? `Semana de ${formatDay(bucket.start)} a ${formatDay(bucketEnd(bucket.start, unit))}`
        : formatDay(bucket.start),
    completed: bucket.completed,
    limited: bucket.completedWithLimitations,
    failed: bucket.failed
  };
}

/**
 * O que o motor contou, em barras. A contagem é do motor sobre todo o recorte; aqui só se decide o que mostrar: abaixo de
 * {@link MIN_OUTCOME_RUNS} terminadas ou com um dia (ou semana) só não há evolução, então não vira gráfico. Nada é calculado
 * além do que veio: nenhuma taxa, média ou nota.
 */
export function readOutcomes(data: RunOutcomeSeries): OutcomeReading {
  const closed = data.totals.finished;
  if (closed === 0) return { kind: 'none' };
  const unit = unitOf(data.granularity);
  const bars = data.buckets.map((bucket) => barOf(bucket, unit));
  const outside = data.outsideBuckets;
  if (closed < MIN_OUTCOME_RUNS) {
    return { kind: 'few', closed, missing: MIN_OUTCOME_RUNS - closed, unit, bars, outside };
  }
  if (bars.length < 2) return { kind: 'single', closed, unit, bars, outside };

  const counts: Record<RunOutcome, number> = { completed: 0, limited: 0, failed: 0 };
  for (const bar of bars) {
    counts.completed += bar.completed;
    counts.limited += bar.limited;
    counts.failed += bar.failed;
  }
  const first = bars[0]!;
  const last = bars[bars.length - 1]!;
  return {
    kind: 'chart',
    closed: counts.completed + counts.limited + counts.failed,
    unit,
    bars,
    counts,
    outside,
    from: formatDay(first.start),
    to: formatDay(bucketEnd(last.start, unit))
  };
}

/** De quantas em quantas barras o eixo mostra a data, para as marcas não se sobreporem. */
export const axisStep = (count: number): number => Math.max(1, Math.ceil(count / MAX_AXIS_LABELS));
