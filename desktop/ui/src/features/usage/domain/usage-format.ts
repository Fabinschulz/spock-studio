import { plural } from '@/shared/utils';

const count = new Intl.NumberFormat('pt-BR');

export const formatCount = (value: number): string => count.format(value);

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
