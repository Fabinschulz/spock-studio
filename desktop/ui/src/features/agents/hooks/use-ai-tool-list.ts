import type { EngineClient } from '@/shared/api';
import { useAsyncResource } from '@/shared/hooks';
import type { AiTool } from '@/shared/schema';
import { useCallback } from 'react';

import { createAgentApi } from '../service/agent-api';

/**
 * Todas as ferramentas de IA que o Spock conhece, instaladas ou não. `null` enquanto não se sabe (motor ainda não
 * pronto, leitura em andamento ou falha): quem pergunta só afirma que falta algo quando o motor respondeu.
 */
export function useAiToolList(client: EngineClient, enabled: boolean): readonly AiTool[] | null {
  const load = useCallback(async () => (enabled ? await createAgentApi(client).tools() : null), [client, enabled]);
  const tools = useAsyncResource(load);

  return tools.status === 'ready' ? tools.value : null;
}
