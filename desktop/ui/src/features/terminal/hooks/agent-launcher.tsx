import { createContext, useContext } from 'react';

import type { AgentLaunch } from '../service/terminal-api';

export type { AgentLaunch } from '../service/terminal-api';

/** Os agentes que o host sabe abrir de forma interativa (`terminal/agent.rs`); o resto continua pelo pedido copiado. */
const INTERACTIVE_AGENTS: readonly string[] = ['claude-code', 'codex', 'cursor'];

export function canOpenInTerminal(agentId: string): boolean {
  return INTERACTIVE_AGENTS.includes(agentId);
}

export interface AgentLauncher {
  /** Abre o terminal integrado na pasta do ambiente da tarefa e inicia o agente nele. */
  launch: (launch: AgentLaunch) => void;
}

const AgentLauncherContext = createContext<AgentLauncher | null>(null);

export const AgentLauncherProvider = AgentLauncherContext.Provider;

/** `null` fora do aplicativo desktop ou sem projeto aberto: quem usa esconde o gesto em vez de oferecer o que não funciona. */
export function useAgentLauncher(): AgentLauncher | null {
  return useContext(AgentLauncherContext);
}
