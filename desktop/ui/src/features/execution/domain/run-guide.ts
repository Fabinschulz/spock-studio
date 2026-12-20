/**
 * A orientação da tela de Execução: em que ponto o pedido está, o que isso quer dizer e o que a pessoa faz agora. Tudo sai
 * dos eventos e do resultado que o motor publicou, mais o pedido que a pessoa fez neste computador (quando ainda se
 * lembra dele). Nada aqui supõe uma etapa que não tenha acontecido.
 */

import { isSucceededRun } from '@/shared/schema';

import { actionsOf } from './run-guide-actions';
import { changesOf, checksOf } from './run-guide-checks';
import { chipsOf } from './run-guide-chips';
import {
  agentNarrative,
  agentPullRequestNarrative,
  blockedNarrative,
  handedOffNarrative,
  implementedNarrative,
  pullRequestNarrative
} from './run-guide-delivery-narrative';
import { factsOf, weakLimitations } from './run-guide-facts';
import { activeStep, journeyOf, stepsOf } from './run-guide-journey';
import { NATURE, narrativeOf } from './run-guide-narrative';
import type { Delivery, GuideInput, RunGuide } from './run-guide-types';

export { AGENT_BLIND } from './run-guide-delivery-narrative';
export { weakLimitations } from './run-guide-facts';
export type {
  CheckState,
  GuideActionId,
  GuideChip,
  GuideInput,
  GuideTone,
  JourneyState,
  JourneyStep,
  RequestCheck,
  RunGuide,
  StepId
} from './run-guide-types';

export function deriveGuide({
  events,
  state,
  result,
  request,
  pendingActions,
  modelConfigured = null,
  handedOff = false,
  implemented = false,
  delivery = null,
  agent = null,
  blockedQuestions = 0
}: GuideInput): RunGuide {
  const facts = factsOf(events, state, result);
  const steps = stepsOf(facts, result, request);
  const weakMessages = weakLimitations(result?.limitations ?? []).map((item) => item.message);
  const step = activeStep(facts, steps);
  const finished = isSucceededRun(facts.state);
  // Um PR achado vale como entrega mesmo que a pessoa não tenha copiado o pedido por aqui (o agente pode ter sido aberto antes).
  const pr = finished ? (delivery?.pullRequests[0] ?? null) : null;
  // O agente só conta depois da análise e se o motor o viu; sem PR sincronizado, o PR que o motor achou pela branch faz o papel dele.
  const seen = finished && agent !== null && (agent.status !== 'none' || agent.pullRequest !== null) ? agent : null;
  const agentPr = pr === null ? (seen?.pullRequest ?? null) : null;
  const known: Delivery = {
    handedOff: finished && (handedOff || implemented || pr !== null || seen !== null),
    implemented: finished && (implemented || seen?.status === 'completed' || agentPr !== null),
    pr,
    agent: seen,
    agentPr,
    blockedQuestions: finished ? blockedQuestions : 0
  };
  const agentStory = seen ? agentNarrative(seen) : null;

  return {
    ...narrativeOf(facts, result, step, pendingActions, weakMessages),
    ...(pr
      ? pullRequestNarrative({ number: pr.number, state: pr.state, checks: pr.checks })
      : agentPr
        ? agentPullRequestNarrative(agentPr, seen)
        : agentStory
          ? agentStory
          : known.implemented
            ? implementedNarrative(delivery)
            : known.handedOff
              ? handedOffNarrative(delivery)
              : (known.blockedQuestions ?? 0) > 0
                ? blockedNarrative(known.blockedQuestions ?? 0)
                : {}),
    actions: actionsOf(facts, result, modelConfigured, known),
    chips: chipsOf(facts, result, known),
    nature: NATURE,
    changes: changesOf(result),
    journey: journeyOf(facts, steps, weakMessages.length > 0, known),
    checks: checksOf(facts, result, request)
  };
}
