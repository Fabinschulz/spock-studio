import { createIntegrationApi } from '@/features/integrations';
import type { EngineClient } from '@/shared/api';
import { bootCapabilitiesSchema, bootListSchema, bootResponseSchema, projectOpenItemsSchema } from '@/shared/schema';

export type BootHint = 'request' | 'agent' | 'assistant' | 'idea';

export interface BootRequestInput {
  projectId?: string;
  text?: string;
  /** O tipo que a tela sugeriu pelo texto; reforça o reconhecimento, não decide. */
  hint?: BootHint;
  /** Quando a pessoa escolheu a atividade ou uma das opções que o Boot ofereceu: não há o que interpretar. */
  capabilityId?: string;
}

const SOURCE = 'home';

/** O Boot do motor: a interface só pede e mostra; interpretar, conferir permissão e executar é do motor. */
export function createBootApi(client: EngineClient) {
  const integrations = createIntegrationApi(client);
  return {
    /**
     * As fontes do projeto e o pedido de sincronização delas. A lista de tarefas só lê o que já foi sincronizado, e
     * a sincronização só roda quando alguém pede: sem isto, a lista ficava com o status do último clique em Serviços.
     */
    taskSources: {
      list: (projectId: string) => integrations.integrations(projectId),
      sync: (projectId: string, integrationId: string) => integrations.sync(projectId, integrationId)
    },
    start: async (input: BootRequestInput) =>
      (await client.request('boot.start', { ...input, source: SOURCE }, bootResponseSchema)).boot,
    project: async (projectId: string) =>
      (await client.request('boot.project', { projectId, source: SOURCE }, bootResponseSchema)).boot,
    resume: async (projectId: string, bootId: string) =>
      (await client.request('boot.resume', { projectId, bootId }, bootResponseSchema)).boot,
    detail: async (projectId: string, bootId: string) =>
      (await client.request('boot.detail', { projectId, bootId }, bootResponseSchema)).boot,
    list: (projectId?: string) => client.request('boot.list', projectId ? { projectId } : {}, bootListSchema),
    capabilities: (projectId?: string) =>
      client.request('boot.capabilities', projectId ? { projectId } : {}, bootCapabilitiesSchema),
    /** As tarefas abertas já sincronizadas, para a pessoa escolher em qual trabalhar; o motor não chama o provedor. */
    openItems: (projectId: string) => client.request('management.workitems', { projectId }, projectOpenItemsSchema)
  };
}

export type BootApi = ReturnType<typeof createBootApi>;
