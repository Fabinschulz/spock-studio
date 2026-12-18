import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import type { AgentActivity } from '@/shared/schema';
import { useEffect, useMemo, useState } from 'react';

import { readTaskAgent } from '../service/execution-api';

/** Enquanto o agente trabalha o Spock relê a cada 15 s; sem ninguém trabalhando ou parado, a cada minuto, para notar um agente que começou depois. */
export const AGENT_POLL_WORKING_MS = 15_000;
export const AGENT_POLL_IDLE_MS = 60_000;

// Nunca resolve: desligado, não pergunta nada ao motor.
const NEVER = () => new Promise<AgentActivity>(() => undefined);

/** Quando reler: nunca depois que a tarefa já tem o PR (ou terminou mal e a pessoa precisa agir), 15 s com o agente trabalhando, 1 min nos demais. */
export function agentPollInterval(agent: AgentActivity | null): number | null {
  if (agent === null) return AGENT_POLL_IDLE_MS;
  if (agent.pullRequest !== null && agent.pullRequest.state !== 'declared') return null;
  switch (agent.status) {
    case 'working':
      return AGENT_POLL_WORKING_MS;
    case 'failed':
    case 'blocked':
      return null;
    default:
      return AGENT_POLL_IDLE_MS;
  }
}

/**
 * O andamento do agente na tarefa, lido do motor (nunca do navegador) e relido sozinho. Falhar ao perguntar vale como "não sei": a tela segue com o
 * que já tinha, sem acusar o agente de nada.
 */
export function useTaskAgent(
  client: EngineClient,
  projectId: string | null,
  branch: string,
  enabled: boolean
): { agent: AgentActivity | null; reload: () => void } {
  const load = useMemo(
    () => (enabled && projectId !== null ? () => readTaskAgent(client, projectId, branch) : NEVER),
    [client, projectId, branch, enabled]
  );
  const resource = useAsyncResource(load, { keepPrevious: true });
  // Uma releitura que falha não apaga o que a tela já sabia (o estado só muda quando chega uma leitura nova).
  const key = `${projectId ?? ''}:${branch}`;
  const [known, setKnown] = useState<{ key: string; agent: AgentActivity } | null>(null);
  if (resource.status === 'ready' && (known?.key !== key || known.agent !== resource.value)) {
    setKnown({ key, agent: resource.value });
  }
  const agent = known?.key === key ? known.agent : resource.status === 'ready' ? resource.value : null;
  const interval = enabled && projectId !== null ? agentPollInterval(agent) : null;
  const { reload } = resource;

  useEffect(() => {
    if (interval === null) return;
    const timer = setInterval(reload, interval);
    return () => clearInterval(timer);
  }, [interval, reload]);

  return { agent, reload };
}
