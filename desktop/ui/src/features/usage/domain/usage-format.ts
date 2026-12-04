import { plural } from '@/shared/utils';

const count = new Intl.NumberFormat('pt-BR');
const usd = new Intl.NumberFormat('pt-BR', {
  style: 'currency',
  currency: 'USD',
  minimumFractionDigits: 2,
  maximumFractionDigits: 4
});

export const formatCount = (value: number): string => count.format(value);

/** Estimativa local em dólares (tabela do motor). */
export const formatUsd = (value: number): string => usd.format(value);

/** Latência agregada: milissegundos abaixo de 1 s; senão segundos com uma casa. */
export const formatDurationMs = (ms: number): string => {
  if (ms < 1000) return `${count.format(Math.max(0, Math.round(ms)))} ms`;
  return `${count.format(Math.round(ms / 100) / 10)} s`;
};

export const callsLabel = (calls: number): string => plural(calls, 'chamada', 'chamadas');

export const runsLabel = (runs: number): string => plural(runs, 'execução', 'execuções');

export const totalTokens = (usage: { inputTokens: number; outputTokens: number }): number =>
  usage.inputTokens + usage.outputTokens;

/** Parte inteira de 0 a 100. Dividir por zero é "nenhuma parte", não `NaN` na tela. */
export function sharePercent(part: number, whole: number): number {
  if (whole <= 0) return 0;
  return Math.min(100, Math.round((part / whole) * 100));
}

/** Uso pequeno não vira "0%": isso diria que não houve uso. */
export function shareLabel(part: number, whole: number): string {
  const percent = sharePercent(part, whole);
  return percent === 0 && part > 0 ? 'menos de 1%' : `${percent}%`;
}
