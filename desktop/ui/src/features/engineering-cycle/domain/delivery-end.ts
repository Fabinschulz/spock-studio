import type { CycleStage, StageState } from './cycle-stages';

/**
 * Em que pé está o fim de uma entrega, dito só pelo que o motor registrou: a avaliação da entrega concluída (passo de consolidação das
 * evidências) e as decisões da pessoa sobre ela. Antes da avaliação não há fim de entrega; sem a leitura das decisões, também não.
 */
export type DeliveryEndPhase = 'awaiting_decision' | 'approved' | 'changes_requested' | 'exhausted';

export interface DeliveryEnd {
  phase: DeliveryEndPhase;
  /** O estado em palavras curtas, para o selo. */
  label: string;
  /** O que a etapa de Entrega diz do estado, como o motor o registrou. */
  statement: string;
  /** A próxima ação, como a etapa de Entrega a diz. */
  next: string;
  /** A pessoa ainda pode pedir alterações ou analisar de novo: só enquanto a decisão está em aberto ou o limite de iterações trava. */
  canAct: boolean;
}

const LABEL: Record<DeliveryEndPhase, string> = {
  awaiting_decision: 'Espera sua decisão',
  approved: 'Avaliação aprovada por você',
  changes_requested: 'Alterações pedidas',
  exhausted: 'Limite de iterações'
};

function phaseOf(state: StageState, evaluationDone: boolean): DeliveryEndPhase | null {
  switch (state) {
    case 'pending':
      return evaluationDone ? 'awaiting_decision' : null;
    case 'done':
      return 'approved';
    case 'in_progress':
      return 'changes_requested';
    case 'blocked':
      return 'exhausted';
    default:
      return null;
  }
}

/** `null` enquanto a entrega não terminou de ser avaliada (ou o motor não devolveu as decisões): nada de fim de entrega. */
export function deriveDeliveryEnd(stages: readonly CycleStage[]): DeliveryEnd | null {
  const delivery = stages.find((stage) => stage.id === 'delivery');
  if (!delivery) return null;
  const evaluationDone =
    stages.find((stage) => stage.id === 'quality')?.steps.find((step) => step.id === 'evidence_consolidation')
      ?.state === 'done';
  const phase = phaseOf(delivery.state, evaluationDone);
  if (!phase) return null;
  return {
    phase,
    label: LABEL[phase],
    statement: delivery.headline,
    next: delivery.next,
    canAct: phase === 'awaiting_decision' || phase === 'exhausted'
  };
}
