import type { Tone } from '@/shared/components/ui';
import { runStateLabel } from '@/shared/utils';

import { weakLimitations } from './run-guide-facts';

export const AREA_LABEL: Record<string, string> = {
  servico: 'Serviço',
  interface: 'Interface',
  projeto: 'Projeto'
};

export const STATE_TONE: Record<string, Tone> = {
  completed: 'success',
  completed_with_limitations: 'warning',
  failed: 'danger',
  requires_intervention: 'warning',
  awaiting_approval: 'info'
};

/**
 * O estado da execução como a pessoa o lê. "Concluído com limitações" não é "Concluído": diz quantas limitações afetam o resultado, com a
 * mesma regra do guia (as informativas, que o motor dá em toda execução sem modelo, não entram na conta nem pintam de âmbar).
 */
export function executionStateBadge(
  state: string,
  limitations: readonly { code: string; message: string }[]
): { label: string; tone: Tone } {
  const label = runStateLabel(state);
  if (state !== 'completed_with_limitations') return { label, tone: STATE_TONE[state] ?? 'neutral' };
  const affecting = weakLimitations(limitations).length;
  return affecting > 0 ? { label: `${label} (${affecting})`, tone: 'warning' } : { label, tone: 'info' };
}
