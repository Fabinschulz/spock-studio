import { pathTo } from '@/shared/routing';
import type { PreflightTarget } from '@/shared/schema';

/**
 * Para onde cada botão "Abrir …" da conferência leva. "Abrir Serviços" abre a tela de Serviços (Jira, GitHub…), não a
 * visão geral de Conexões; o mapa mora aqui para a Execução e o ciclo não divergirem um do outro.
 */
export const PREFLIGHT_FIX_PATH: Record<PreflightTarget, string> = {
  connections: pathTo('integrations'),
  agents: pathTo('agentsIde'),
  models: pathTo('connectionsModels'),
  harness: pathTo('projectHarness')
};
