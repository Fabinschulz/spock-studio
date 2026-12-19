import { isActiveRun, type RunItem } from '@/shared/schema';

export type RunEffect = 'applied' | 'reverted' | 'none';

export const EFFECT_LABEL: Record<RunEffect, string> = {
  applied: 'Alterações aplicadas',
  reverted: 'Revertida depois',
  none: 'Nada alterado'
};

export const EFFECT_ORDER: readonly RunEffect[] = ['applied', 'reverted', 'none'];

/** Nulo enquanto a execução não terminou sem mexer em nada: dizer "nada alterado" antes da hora seria afirmar o que ainda não se sabe. */
export function runEffect(run: Pick<RunItem, 'state' | 'changesApplied' | 'reverted'>): RunEffect | null {
  if (run.reverted) return 'reverted';
  if (run.changesApplied) return 'applied';
  return isActiveRun(run.state) ? null : 'none';
}
