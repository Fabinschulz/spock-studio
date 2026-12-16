import type { PlanContent, PlanItem } from '@/shared/schema';
import type { Tone } from '@mariliz/ui-kit';

type Classification = PlanItem['classification'];
type Basis = PlanItem['evidence'][number]['basis'];

export const CLASSIFICATION_LABEL: Record<Classification, string> = {
  dependent: 'Dependente',
  related: 'Relacionada',
  independent: 'Independente',
  conflicting: 'Conflitante',
  blocked: 'Bloqueada'
};

export const CLASSIFICATION_TONE: Record<Classification, Tone> = {
  dependent: 'info',
  related: 'neutral',
  independent: 'success',
  conflicting: 'warning',
  blocked: 'danger'
};

/** Na ordem em que a pessoa precisa olhar: o que impede vem antes do que está livre. */
export const CLASSIFICATION_ORDER: readonly Classification[] = [
  'blocked',
  'conflicting',
  'dependent',
  'related',
  'independent'
];

export const BASIS_LABEL: Record<Basis, string> = {
  declared: 'Declarado no tracker',
  observed: 'Observado no projeto',
  inferred: 'Palpite do Spock'
};

export const BASIS_HINT: Record<Basis, string> = {
  declared: 'Alguém escreveu no Jira ou no GitHub.',
  observed: 'O Spock conferiu no projeto.',
  inferred: 'Inferido; pode estar errado.'
};

export const BASIS_TONE: Record<Basis, Tone> = { declared: 'info', observed: 'success', inferred: 'warning' };

export const RISK_LEVEL_LABEL = { low: 'Baixo', medium: 'Médio', high: 'Alto' } as const;
export const RISK_LEVEL_TONE: Record<keyof typeof RISK_LEVEL_LABEL, Tone> = {
  low: 'neutral',
  medium: 'warning',
  high: 'danger'
};

export const PLAN_STATUS_LABEL = { proposed: 'Proposto', approved: 'Aprovado', superseded: 'Substituído' } as const;
export const PLAN_STATUS_TONE: Record<keyof typeof PLAN_STATUS_LABEL, Tone> = {
  proposed: 'info',
  approved: 'success',
  superseded: 'neutral'
};

/** Evidência que só tem palpite não prova nada: a tela diz isso em vez de apresentá-la como razão firme. */
export const isGuessOnly = (evidence: readonly { basis: Basis }[]): boolean =>
  evidence.length > 0 && evidence.every((entry) => entry.basis === 'inferred');

export function countByClassification(items: readonly PlanItem[]): { classification: Classification; count: number }[] {
  return CLASSIFICATION_ORDER.map((classification) => ({
    classification,
    count: items.filter((item) => item.classification === classification).length
  })).filter((entry) => entry.count > 0);
}

/** A mesma versão de plano não se aprova quando há ciclo (o motor recusa) ou quando já foi substituída ou aprovada. */
export function approvalState(plan: { status: 'proposed' | 'approved' | 'superseded'; content: PlanContent }) {
  if (plan.status === 'approved') return { canApprove: false, reason: null };
  if (plan.status === 'superseded') return { canApprove: false, reason: 'Esta versão foi substituída por outra.' };
  if (plan.content.cycles.length > 0)
    return { canApprove: false, reason: 'Há dependência circular entre tarefas: resolva-a antes de aprovar.' };
  return { canApprove: true, reason: null };
}

export function selectionDrift(plan: PlanContent, selectedKeys: readonly string[]) {
  const planned = new Set(plan.selection);
  const chosen = new Set(selectedKeys);
  return {
    added: selectedKeys.filter((key) => !planned.has(key)),
    removed: plan.selection.filter((key) => !chosen.has(key))
  };
}

/**
 * Numa tarefa bloqueada o motivo do motor é a soma dos bloqueios, e cada bloqueio também vira risco: os bloqueios ficam no lugar
 * do motivo e os riscos que só os repetem saem, para cada coisa aparecer uma vez.
 */
export function itemReadings(item: PlanItem): { blockersAsReason: boolean; risks: PlanItem['risks'] } {
  const blockerReasons = new Set(item.blockers.map((blocker) => blocker.reason));
  return {
    blockersAsReason: item.classification === 'blocked' && item.blockers.length > 0,
    risks: item.risks.filter((risk) => !blockerReasons.has(risk.detail))
  };
}
