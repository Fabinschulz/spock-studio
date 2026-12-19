import type { RunDuration, RunItem } from '@/shared/schema';

import { formatDuration, isRunningRun } from './run-time';

/** Faixa típica de execuções parecidas já concluídas. Nunca previsão de término nem percentual de andamento. */
export interface RunEstimate {
  fromMs: number;
  medianMs: number;
  toMs: number;
  samples: number;
}

/**
 * Só execução andando tem o que estimar, e só com amostras suficientes (`ok`): sem isso o motor não manda números e a
 * interface não mostra nada, em vez de um valor chutado.
 */
export function estimateFor(
  run: Pick<RunItem, 'projectId' | 'kind' | 'state' | 'interrupted'>,
  durations: readonly RunDuration[]
): RunEstimate | null {
  if (!isRunningRun(run)) return null;
  const group = durations.find((item) => item.projectId === run.projectId && item.kind === run.kind);
  if (group?.status !== 'ok') return null;
  const { p25Ms, medianMs, p75Ms } = group;
  if (p25Ms === undefined || medianMs === undefined || p75Ms === undefined) return null;
  return { fromMs: p25Ms, medianMs, toMs: p75Ms, samples: group.samples };
}

export function formatEstimate(estimate: RunEstimate): string {
  const runs = `${estimate.samples} execuções`;
  if (estimate.fromMs === estimate.toMs) {
    return `Execuções parecidas costumam levar cerca de ${formatDuration(estimate.medianMs)} (${runs})`;
  }
  return `Execuções parecidas costumam levar de ${formatDuration(estimate.fromMs)} a ${formatDuration(estimate.toMs)} (mediana ${formatDuration(estimate.medianMs)}, ${runs})`;
}
