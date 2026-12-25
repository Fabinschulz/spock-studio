import type {
  ModernizationGateId,
  ModernizationGateStatus,
  ModernizationStep,
  ModernizationStepGates
} from '@/shared/schema';
import type { Tone } from '@mariliz/ui-kit';

import { NO_DATA, PARITY_STATE, capabilityName, validationLabel } from './parity';

export const GATE_LABEL: Record<ModernizationGateId, string> = {
  contract: 'Contrato compatível',
  behavior: 'Comportamento observado',
  checks: 'Verificações do projeto',
  review: 'Revisão humana'
};

/** "Sem dado" recebe o tom neutro de propósito: não é reprovação, e também nunca vale como aprovação. */
export const GATE_STATUS: Record<ModernizationGateStatus, { label: string; tone: Tone }> = {
  passed: { label: 'Passou', tone: 'success' },
  failed: { label: 'Não passou', tone: 'danger' },
  no_data: { label: NO_DATA, tone: 'neutral' }
};

/** O plano só pede a leitura dos portões quando algum passo diz qual funcionalidade entrega. */
export const planHasCapability = (steps: readonly ModernizationStep[]) =>
  steps.some((step) => Boolean(step.capability));

/** A funcionalidade como a área Paridade a escreve; sem a leitura da paridade, o id que está no plano. */
export function stepCapabilityName(step: ModernizationStep, gates: ModernizationStepGates | undefined): string {
  if (gates?.capability) return capabilityName(gates.capability);
  return step.capability ?? NO_DATA;
}

/** O estado de paridade da funcionalidade com o qualificador de validação; nulo quando a paridade não foi lida. */
export function stepCapabilityState(gates: ModernizationStepGates | undefined): string | null {
  if (!gates?.capability) return null;
  const state = PARITY_STATE[gates.capability.state].label;
  const validation = validationLabel(gates.capability.validation);
  return validation ? `${state}, ${validation}` : state;
}

export function gateTally(gates: ModernizationStepGates): string {
  const passed = gates.gates.filter((gate) => gate.status === 'passed').length;
  return `${passed} de ${gates.gates.length} portões passam`;
}
