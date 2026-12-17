import type { EngineClient } from '@/shared/api';
import { useQuietRead } from '@/shared/hooks';
import type { ExecutionIntelligence } from '@/shared/schema';
import { useMemo } from 'react';

import { readExecutionIntelligence } from '../service/execution-api';

/**
 * A inteligência que nasceu na tarefa (fora do lock do Spock), lida da worktree quando o ambiente existe. Falhar ao ler vale como "não
 * sei" (nulo), nunca como "não nasceu nada".
 */
export function useExecutionIntelligence(
  client: EngineClient,
  projectId: string | null,
  branch: string,
  enabled: boolean
): ExecutionIntelligence | null {
  const load = useMemo(
    () => (enabled && projectId !== null ? () => readExecutionIntelligence(client, projectId, branch) : null),
    [client, projectId, branch, enabled]
  );
  return useQuietRead(load);
}
