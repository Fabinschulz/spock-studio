import { useAiToolList, usableAgents } from '@/features/agents';
import { createHubApi, useConnectionsHub } from '@/features/connections-hub';
import { useModelConfigured } from '@/features/settings';
import type { EngineClient } from '@/shared/api';
import { useEngineStatus } from '@/shared/hooks';
import type { UsageProfileId } from '@/shared/usage-profile';
import { useEffect, useMemo, useState } from 'react';

import { readinessChecks, type ReadinessCheck } from '../domain/readiness';

/** Quanto a preparação espera o motor antes de dizer "sem leitura": o bastante para a primeira subida, sem prender ninguém. */
export const READINESS_TIMEOUT_MS = 8_000;

/** Confere o ambiente enquanto a pessoa está na preparação: motor, caminho para a IA e as conexões dos perfis escolhidos. */
export function useReadiness(client: EngineClient, profiles: readonly UsageProfileId[]): ReadinessCheck[] {
  const engine = useEngineStatus();
  const engineReady = engine.hosted && engine.status === 'ready';
  const [timedOut, setTimedOut] = useState(false);

  // Uma API nova quando o motor fica pronto faz o hub ler de novo, em vez de ficar com a falha de antes.
  const hubApi = useMemo(() => createHubApi(client), [client, engineReady]); // eslint-disable-line react-hooks/exhaustive-deps
  const hub = useConnectionsHub(hubApi);
  const modelConfigured = useModelConfigured(client, engineReady);
  const tools = useAiToolList(client, engineReady);

  useEffect(() => {
    const timer = setTimeout(() => setTimedOut(true), READINESS_TIMEOUT_MS);
    return () => clearTimeout(timer);
  }, []);

  return readinessChecks({
    hosted: engine.hosted,
    engine: engine.status,
    profiles,
    modelConfigured,
    agents: usableAgents(tools),
    connections: engineReady && hub.hub.value ? hub.entries : null,
    timedOut
  });
}
