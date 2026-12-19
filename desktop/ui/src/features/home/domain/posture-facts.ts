import type { ActivityCounts } from '@/features/runs';

import type { HomeWorkspaceFacts } from '../components/home-header/home-header';

interface PostureInputs {
  engineReady: boolean;
  /** `null` em cada um: o motor ainda não respondeu. */
  prepared: boolean | null;
  model: boolean | null;
  agentInstalled: boolean | null;
  connections: boolean | null;
  hasProject: boolean;
  activity: ActivityCounts | null;
}

/** O que o motor confirmou do projeto para o painel de estado; sem o motor pronto não há o que afirmar. */
export function postureFactsOf({
  engineReady,
  prepared,
  model,
  agentInstalled,
  connections,
  hasProject,
  activity
}: PostureInputs): HomeWorkspaceFacts | null {
  if (!engineReady) return null;
  return {
    harness: prepared,
    model,
    agent: agentInstalled,
    connections,
    ...(hasProject ? { awaitingApproval: activity?.waiting ?? null, running: activity?.running ?? null } : {})
  };
}
