import { isSucceededRun } from '@/shared/schema';
import type { RememberedRequest } from '@/shared/utils';

import type { AnalysisStep, Delivery, Facts, JourneyState, JourneyStep, RunResult, StepId } from './run-guide-types';

const ORDER: readonly StepId[] = ['request', 'context', 'plan', 'impact', 'approval', 'result', 'implement', 'deliver'];

/** As etapas depois da análise: quem implementa é um agente, fora desta execução. */
const AFTER_ANALYSIS: readonly StepId[] = ['implement', 'deliver'];

const STEP_LABEL: Record<StepId, string> = {
  request: 'Pedido recebido',
  context: 'Leitura do projeto',
  plan: 'Plano',
  impact: 'Impacto técnico',
  approval: 'Aprovação',
  result: 'Análise pronta',
  implement: 'Implementação',
  deliver: 'Entrega (PR)'
};

const AGENT_NEEDS_ATTENTION = new Set<string>(['stalled', 'failed', 'blocked']);

export function stepsOf(facts: Facts, result: RunResult, request: RememberedRequest | null): StepId[] {
  const impact = request?.impact === false ? false : !(facts.terminal && !facts.impactStarted && !result?.impact);
  const approval = facts.approvalSeen || facts.awaiting || request?.requiresApproval === true;
  // O caminho até o PR aparece desde o começo, para a pessoa ver o que vem depois da análise; numa execução que parou
  // antes do fim ele não faz sentido e some.
  const afterAnalysis = !facts.terminal || isSucceededRun(facts.state);
  return ORDER.filter((id) =>
    id === 'impact' ? impact : id === 'approval' ? approval : AFTER_ANALYSIS.includes(id) ? afterAnalysis : true
  );
}

/** A etapa em que a execução está, ou em que parou se terminou antes do fim. */
export function activeStep(facts: Facts, steps: readonly StepId[]): AnalysisStep {
  if (facts.awaiting) return 'approval';
  if (facts.approvalSeen) return 'result';
  if (facts.impactDone) return steps.includes('approval') ? 'approval' : 'result';
  if (facts.impactStarted) return 'impact';
  if (facts.planStarted) return 'plan';
  return 'context';
}

/** O estado do PR, venha do que o Spock sincronizou ou do que o motor achou pela branch. */
function prStateOf({ pr, agentPr }: Delivery): string | null {
  return pr?.state ?? agentPr?.state ?? null;
}

function afterAnalysisState(id: StepId, delivery: Delivery): JourneyState {
  const { handedOff, implemented, agent } = delivery;
  const prState = prStateOf(delivery);
  if (id === 'implement') {
    if (prState !== null || implemented) return 'done';
    if (agent?.status === 'failed') return 'failed';
    if (agent && AGENT_NEEDS_ATTENTION.has(agent.status)) return 'attention';
    return handedOff ? 'current' : 'upcoming';
  }
  if (prState === null) return implemented ? 'current' : 'upcoming';
  return prState === 'merged' ? 'done' : prState === 'closed' ? 'attention' : 'current';
}

/** Com o motor tendo visto o agente, a etapa diz em que ponto ele está; sem ele, o rótulo de sempre. */
function afterAnalysisLabel(id: StepId, delivery: Delivery): string {
  const { agent, agentPr } = delivery;
  if (agent === null && agentPr === null) return STEP_LABEL[id];
  const prState = prStateOf(delivery);
  if (id === 'implement') {
    if (prState !== null || agent?.status === 'completed') return 'Implementação concluída';
    if (agent?.status === 'working') return 'Implementação em andamento';
    return 'Implementação precisa de atenção';
  }
  if (prState === 'merged') return 'Entrega: PR mesclado';
  if (prState === 'closed') return 'Entrega: PR fechado sem merge';
  return prState === null ? STEP_LABEL[id] : 'Entrega: PR aberto';
}

export function journeyOf(facts: Facts, steps: readonly StepId[], weak: boolean, delivery: Delivery): JourneyStep[] {
  const at = steps.indexOf(activeStep(facts, steps));
  const finished = isSucceededRun(facts.state);

  return steps.map((id, index) => {
    const label = STEP_LABEL[id];
    if (id === 'request') return { id, label, state: 'done' };
    if (!facts.terminal) {
      return { id, label, state: index < at ? 'done' : index === at ? 'current' : 'upcoming' };
    }
    if (finished && AFTER_ANALYSIS.includes(id)) {
      return { id, label: afterAnalysisLabel(id, delivery), state: afterAnalysisState(id, delivery) };
    }
    if (finished) return { id, label, state: id === 'result' && weak ? 'attention' : 'done' };
    if (index < at) return { id, label, state: 'done' };
    const stopped: JourneyState =
      facts.state === 'failed' ? 'failed' : facts.state === 'requires_intervention' ? 'attention' : 'skipped';
    if (id === 'result' || index === at) return { id, label, state: stopped };
    return { id, label, state: 'skipped' };
  });
}
