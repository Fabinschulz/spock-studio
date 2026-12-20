import { isSucceededRun } from '@/shared/schema';

import { failedChecksOf } from './run-guide-delivery-narrative';
import type { Delivery, Facts, GuideActionId, RunResult } from './run-guide-types';

function deliveryActions({ handedOff, pr, agentPr, blockedQuestions = 0 }: Delivery): GuideActionId[] {
  // O PR que o motor achou pela branch ainda não foi sincronizado: "Procurar o PR" o traz para o Spock (checks e revisões) e libera "Ver o PR".
  if (!pr && agentPr) {
    const open: GuideActionId[] = agentPr.url ? ['open-pr'] : [];
    return agentPr.state === 'merged' ? [...open, 'find-pr'] : ['find-pr', 'check-delivery', ...open];
  }
  if (pr) {
    if (pr.state === 'merged') return ['open-pr', 'see-pr'];
    if (pr.state === 'closed') return ['open-pr', 'show-handoff', 'see-pr'];
    // Com check falhando, o que explica a falha está no PR: abri-lo vem antes de conferir a entrega.
    return pr.state === 'open' && failedChecksOf(pr) > 0
      ? ['open-pr', 'check-delivery', 'see-pr']
      : ['check-delivery', 'open-pr', 'see-pr'];
  }
  // Com o agente já trabalhando (ou o PR achado pela branch), oferecer "Implementar com o agente" seria mandar fazer de novo o que está feito.
  if (handedOff) return ['find-pr', 'check-delivery', 'show-handoff'];
  // Tarefa impedida não se leva ao agente: o gesto principal passa a ser responder o que falta.
  return blockedQuestions > 0 ? ['answer-questions'] : ['implement'];
}

export function actionsOf(
  facts: Facts,
  result: RunResult,
  modelConfigured: boolean | null,
  delivery: Delivery
): GuideActionId[] {
  if (!facts.terminal) return facts.awaiting ? ['jump-approval'] : [];
  if (!isSucceededRun(facts.state)) return ['retry', 'new-request'];
  // O gesto principal depois da análise é levar a tarefa ao agente; depois de levada, é achar o PR e conferir a entrega.
  const actions = deliveryActions(delivery);
  if (result?.impact) actions.push('see-result');
  if (!facts.modelSeen && modelConfigured !== null)
    actions.push(modelConfigured ? 'retry-with-model' : 'configure-model');
  actions.push('new-request');
  return actions;
}
