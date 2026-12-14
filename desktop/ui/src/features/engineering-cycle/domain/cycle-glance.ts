import type { CycleStage } from './cycle-stages';

export interface CycleGlanceCounts {
  done: number;
  attention: number;
  pending: number;
  noData: number;
}

/** Conta estados das sete etapas a partir de deriveCycle, sem inventar saude. */
export function countCycleStages(stages: readonly CycleStage[]): CycleGlanceCounts {
  let done = 0;
  let attention = 0;
  let pending = 0;
  let noData = 0;
  for (const stage of stages) {
    switch (stage.state) {
      case 'done':
        done += 1;
        break;
      case 'in_progress':
      case 'blocked':
      case 'failed':
        attention += 1;
        break;
      case 'pending':
        pending += 1;
        break;
      case 'no_data':
      case 'dismissed':
        noData += 1;
        break;
    }
  }
  return { done, attention, pending, noData };
}
