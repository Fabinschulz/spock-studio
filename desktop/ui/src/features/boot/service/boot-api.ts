import { createIntegrationApi } from '@/features/integrations';
import { createPlanningApi } from '@/features/task-planning';
import type { EngineClient } from '@/shared/api';
import {
  bootCapabilitiesSchema,
  bootProgressSchema,
  type BootProgressEvent,
  bootListSchema,
  bootResponseSchema,
  linkedItemsResultSchema,
  pipelineListResultSchema,
  progressCancelResultSchema,
  projectOpenItemsSchema,
  repositoryWorkspacesResultSchema
} from '@/shared/schema';

export type BootHint = 'request' | 'agent' | 'assistant' | 'idea';

export type BootAttachmentInput = {
  name: string;
  mediaType?: string | null;
  byteLength?: number | null;
};

export interface BootRequestInput {
  projectId?: string;
  text?: string;
  /** O tipo que a tela sugeriu pelo texto; reforça o reconhecimento, não decide. */
  hint?: BootHint;
  /** Quando a pessoa escolheu a atividade ou uma das opções que o Boot ofereceu: não há o que interpretar. */
  capabilityId?: string;
  /** Metadados de anexos; o motor ainda não lê o conteúdo. */
  attachments?: readonly BootAttachmentInput[];
  /** O canal em que o motor publica o andamento enquanto o pedido roda; veja `onProgress`. */
  progressId?: string;
  /** A conversa em que o motor grava o turno quando o pedido termina (ADR-0019); sem ela, nada é gravado. */
  sessionId?: string;
  /** O pedido retoma um que já está na conversa: só a resposta nova entra. */
  continuesTurn?: boolean;
}

const SOURCE = 'home';

/** O Boot do motor: a interface só pede e mostra; interpretar, conferir permissão e executar é do motor. */
export function createBootApi(client: EngineClient) {
  const integrations = createIntegrationApi(client);
  return {
    /** O planejamento das tarefas escolhidas na lista: o motor calcula, a tela mostra e a pessoa aprova. */
    planning: createPlanningApi(client),
    /** O que o Spock já tem de cada tarefa (ambiente criado, execuções), para a lista marcar o que já anda. Só leitura. */
    signals: {
      workspaces: async (projectId: string) =>
        (await client.request('repo.workspaces', { projectId }, repositoryWorkspacesResultSchema)).workspaces,
      runs: async (projectId: string) =>
        (await client.request('run.linked', { projectId }, linkedItemsResultSchema)).items,
      pipeline: async (projectId: string) =>
        (await client.request('pipeline.task.list', { projectId }, pipelineListResultSchema)).tasks
    },
    /**
     * As fontes do projeto e o pedido de sincronização delas. A lista de tarefas só lê o que já foi sincronizado, e
     * a sincronização só roda quando alguém pede: sem isto, a lista ficava com o status do último clique em Serviços.
     */
    taskSources: {
      list: (projectId: string) => integrations.integrations(projectId),
      sync: (projectId: string, integrationId: string) => integrations.sync(projectId, integrationId)
    },
    /** O registro do Boot e, em handoff de mudança/investigação, o brief determinístico (checklist). */
    start: async (input: BootRequestInput) =>
      client.request(
        'boot.start',
        {
          projectId: input.projectId,
          text: input.text,
          source: SOURCE,
          ...(input.hint ? { hint: input.hint } : {}),
          ...(input.capabilityId ? { capabilityId: input.capabilityId } : {}),
          ...(input.progressId ? { progressId: input.progressId } : {}),
          ...(input.sessionId ? { sessionId: input.sessionId } : {}),
          ...(input.continuesTurn ? { continuesTurn: true } : {}),
          ...(input.attachments && input.attachments.length > 0
            ? {
                attachments: input.attachments.map((attachment) => ({
                  name: attachment.name,
                  ...(attachment.mediaType ? { mediaType: attachment.mediaType } : {}),
                  ...(attachment.byteLength != null ? { byteLength: attachment.byteLength } : {})
                }))
              }
            : {})
        },
        bootResponseSchema
      ),
    project: async (projectId: string, progressId?: string) =>
      (
        await client.request(
          'boot.project',
          { projectId, source: SOURCE, ...(progressId ? { progressId } : {}) },
          bootResponseSchema
        )
      ).boot,
    /** Retomada: registro + brief recomposto (mesmo critério do boot.start). */
    resume: async (projectId: string, bootId: string, progressId?: string, sessionId?: string) =>
      client.request(
        'boot.resume',
        { projectId, bootId, ...(progressId ? { progressId } : {}), ...(sessionId ? { sessionId } : {}) },
        bootResponseSchema
      ),
    /**
     * O andamento do pedido que usa este `progressId`, em ordem e sem repetição. Devolve como parar de escutar. Quem chama
     * escuta antes de pedir: o primeiro evento sai antes de o pedido responder.
     */
    /** Para o pedido que usa este `progressId`: o Boot termina interrompido e pode ser retomado. */
    cancel: async (progressId: string): Promise<boolean> =>
      (await client.request('progress.cancel', { progressId }, progressCancelResultSchema)).cancelled,
    onProgress: async (progressId: string, handler: (event: BootProgressEvent) => void): Promise<() => void> => {
      let last = 0;
      return client.onEvent((event) => {
        if (event.runId !== progressId || event.seq <= last) return;
        const parsed = bootProgressSchema.safeParse({ type: event.type, data: event.data });
        if (!parsed.success) return;
        last = event.seq;
        handler(parsed.data);
      });
    },
    /** Abertura de um Boot antigo: registro + brief recomposto para o checklist no cartão. */
    detail: async (projectId: string, bootId: string) =>
      client.request('boot.detail', { projectId, bootId }, bootResponseSchema),
    list: (projectId?: string) => client.request('boot.list', projectId ? { projectId } : {}, bootListSchema),
    capabilities: (projectId?: string) =>
      client.request('boot.capabilities', projectId ? { projectId } : {}, bootCapabilitiesSchema),
    /** As tarefas abertas já sincronizadas, para a pessoa escolher em qual trabalhar; o motor não chama o provedor. */
    openItems: (projectId: string, limit?: number) =>
      client.request('management.workitems', { projectId, ...(limit ? { limit } : {}) }, projectOpenItemsSchema)
  };
}

export type BootApi = ReturnType<typeof createBootApi>;
