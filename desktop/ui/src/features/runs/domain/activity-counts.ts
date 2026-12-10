import type { RunItem } from '@/shared/schema';

export interface ActivityCounts {
  /** Esperam uma decisão da pessoa: aprovação ou intervenção. */
  waiting: number;
  /** Estão andando agora, sem esperar ninguém. */
  running: number;
}

/** Conta só o que o motor listou como aberto; o que não veio na lista não entra, em vez de virar um número inventado. */
export function countOpenActivity(tasks: readonly RunItem[]): ActivityCounts {
  const waiting = tasks.filter(
    (run) => run.state === 'awaiting_approval' || run.state === 'requires_intervention'
  ).length;
  return { waiting, running: tasks.length - waiting };
}
