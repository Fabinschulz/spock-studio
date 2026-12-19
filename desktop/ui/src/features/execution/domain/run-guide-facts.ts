import { isTerminalState, type TimelineEvent } from '@/shared/schema';

import type { Facts, RunResult } from './run-guide-types';

/** Avisos que o motor dá em toda execução sem modelo: dizem o que ficou de fora, não que algo deu errado. */
const INFORMATIVE_LIMITATIONS = new Set(['EMBEDDINGS_NOT_READY', 'JUDGE_NOT_RUN']);

function agentEvent(events: readonly TimelineEvent[], type: string, agentId: string): boolean {
  return events.some((event) => event.type === type && event.data.agentId === agentId);
}

export function factsOf(events: readonly TimelineEvent[], state: string, result: RunResult): Facts {
  return {
    state,
    terminal: isTerminalState(state),
    awaiting: state === 'awaiting_approval',
    planStarted: agentEvent(events, 'agent.started', 'planning'),
    impactStarted: agentEvent(events, 'agent.started', 'architecture'),
    impactDone: agentEvent(events, 'agent.completed', 'architecture'),
    approvalSeen: events.some((event) => event.type === 'approval.required' || event.type === 'approval.auto_granted'),
    modelSeen:
      agentEvent(events, 'agent.started', 'planning') ||
      events.some((event) => event.type === 'eval.started' && event.data.kind === 'model') ||
      (result?.usage?.modelCalls ?? 0) > 0
  };
}

export function weakLimitations(limitations: readonly { code: string; message: string }[]) {
  return limitations.filter((item) => !INFORMATIVE_LIMITATIONS.has(item.code));
}
