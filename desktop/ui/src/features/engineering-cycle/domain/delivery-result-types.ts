import type { Tone } from '@/shared/components';

/**
 * O painel de resultado separa cada leitura (progresso, cobertura, qualidade, confiança, riscos) e diz de onde veio cada dado. Não há nota
 * única nem percentual agregado: o que o motor não tem aparece como `no_data`, nunca como zero nem como verde.
 */

/**
 * De onde veio o dado. `observed`: o Spock leu o registro (git, execução autorizada, avaliação). `declared`: quem executou afirmou, sem
 * conferência. `not_run`: nada foi executado ou nada foi registrado. `not_applicable`: o passo foi dispensado para esta tarefa. `no_data`:
 * o motor não tem o dado (ou ele ainda não pôde ser lido).
 */
export type Origin = 'observed' | 'declared' | 'not_run' | 'not_applicable' | 'no_data';

/** Uma leitura que pode não existir: sem revisão, em leitura, ou que o motor não devolveu agora. Cada caso diz uma coisa diferente. */
export type Reading<T> =
  { state: 'absent' } | { state: 'loading' } | { state: 'unavailable' } | { state: 'ready'; value: T };

export const ABSENT: Reading<never> = { state: 'absent' };

/** O que o valor significa para quem lê: só `observed` pode pintar de verde ou vermelho; o resto nunca. */
export type Polarity = 'good' | 'bad' | 'attention' | 'neutral';

export interface Indicator {
  id: string;
  label: string;
  value: string;
  origin: Origin;
  tone: Tone;
  /** O que a leitura significa e o limite dela, para a dica acessível pelo teclado. */
  help: string;
  /** Uma frase de contexto sob o valor (por que não há dado, o que o rótulo não prova). */
  note: string | null;
  /** Quando o registro que sustenta a leitura foi feito: uma leitura "vista" sem idade pode estar velha sem ninguém saber. */
  seenAt: string | null;
}

export interface DetailList {
  id: string;
  title: string;
  items: string[];
}

export type SectionId =
  'changes' | 'progress' | 'coverage' | 'quality' | 'intelligence' | 'confidence' | 'risks' | 'pullRequest';

export interface ResultSection {
  id: SectionId;
  title: string;
  /** O que a seção responde, em uma frase. */
  question: string;
  indicators: Indicator[];
  lists: DetailList[];
  /** O endereço no provedor, quando a seção tem um (só o pull request). */
  link: string | null;
}

export interface ResultSummary {
  request: string;
  done: string;
  outcome: string;
}

export interface DeliveryResultModel {
  /** `false` quando o ciclo ainda não produziu nada do que o resultado mostra: o painel nem aparece. */
  visible: boolean;
  summary: ResultSummary;
  sections: ResultSection[];
}

export const meaning = (what: string, limit: string) => `${what} Limite: ${limit}`;

export function toneOf(origin: Origin, polarity: Polarity): Tone {
  switch (origin) {
    case 'observed':
      return polarity === 'good'
        ? 'success'
        : polarity === 'bad'
          ? 'danger'
          : polarity === 'attention'
            ? 'warning'
            : 'neutral';
    // Declarar não prova: um valor declarado nunca é verde, e um declarado ruim é aviso, não veredito.
    case 'declared':
      return polarity === 'bad' || polarity === 'attention' ? 'warning' : 'neutral';
    case 'not_run':
    case 'no_data':
      return 'warning';
    case 'not_applicable':
      return 'neutral';
  }
}

interface IndicatorInput {
  id: string;
  label: string;
  value: string;
  origin: Origin;
  polarity?: Polarity;
  help: string;
  note?: string | null;
  seenAt?: string | null;
}

export function indicator({ polarity = 'neutral', note = null, seenAt = null, ...rest }: IndicatorInput): Indicator {
  return { ...rest, note, seenAt, tone: toneOf(rest.origin, polarity) };
}

/** Um indicador sem dado: o valor é "Sem dado" e o motivo vai na nota. */
export function noData(id: string, label: string, help: string, note: string, value = 'Sem dado'): Indicator {
  return indicator({ id, label, value, origin: 'no_data', help, note });
}

export function section(
  id: SectionId,
  title: string,
  question: string,
  indicators: Indicator[],
  lists: DetailList[] = [],
  link: string | null = null
): ResultSection {
  return { id, title, question, indicators, lists: lists.filter((list) => list.items.length > 0), link };
}

/** Número inteiro não negativo que o motor guardou como texto; qualquer outra coisa é "não sei", nunca zero. */
export function factCount(facts: Readonly<Record<string, string>>, key: string): number | null {
  const value = facts[key];
  return value !== undefined && /^\d+$/.test(value) ? Number(value) : null;
}

export const plural = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`;
