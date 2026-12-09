import type { AiTool } from '@/shared/schema';

/** Os agentes que o Spock consegue ligar ao projeto pelo MCP: instalados e com suporte do Harness. */
export function usableAgents(tools: readonly AiTool[] | null): readonly AiTool[] | null {
  return tools === null ? null : tools.filter((tool) => tool.installed && tool.harnessSupport);
}

/**
 * O Spock trabalha com IA de duas maneiras: com a chave de um provedor ou com um agente instalado. Basta uma. Sem
 * resposta do motor numa delas, só se afirma "falta" quando a outra também não resolve, para não alarmar à toa.
 */
export function hasAiWay(modelConfigured: boolean | null, agents: readonly AiTool[] | null): boolean | null {
  const agentReady = agents === null ? null : agents.length > 0;
  if (modelConfigured === true || agentReady === true) return true;
  if (modelConfigured === null || agentReady === null) return null;
  return false;
}
