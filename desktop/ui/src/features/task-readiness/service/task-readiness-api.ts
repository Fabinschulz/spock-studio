import type { EngineClient } from '@/shared/api';
import {
  readinessTicketPreviewSchema,
  taskReadinessViewSchema,
  type ReadinessSource,
  type ReadinessTicketPreview,
  type TaskReadinessView
} from '@/shared/schema';

/** A última avaliação gravada da tarefa. Só leitura: não relê o ticket nem grava rodada. */
export function readReadiness(client: EngineClient, projectId: string, taskKey: string): Promise<TaskReadinessView> {
  return client.request('task.readiness.get', { projectId, taskKey }, taskReadinessViewSchema);
}

/** Lê o ticket sincronizado e avalia por regra escrita. Com `withModel`, o modelo pode sugerir perguntas opcionais; sem modelo configurado o motor diz isso. */
export function evaluateReadiness(
  client: EngineClient,
  projectId: string,
  taskKey: string,
  withModel: boolean
): Promise<TaskReadinessView> {
  return client.request('task.readiness.evaluate', { projectId, taskKey, withModel }, taskReadinessViewSchema);
}

export interface ReadinessAnswerInput {
  questionId: string;
  text: string;
  source: ReadinessSource;
  who?: string;
  reference?: string;
}

export function answerQuestion(
  client: EngineClient,
  projectId: string,
  taskKey: string,
  input: ReadinessAnswerInput
): Promise<TaskReadinessView> {
  return client.request('task.readiness.answer', { projectId, taskKey, ...input }, taskReadinessViewSchema);
}

export function dismissQuestion(
  client: EngineClient,
  projectId: string,
  taskKey: string,
  questionId: string,
  reason: string,
  who?: string
): Promise<TaskReadinessView> {
  return client.request(
    'task.readiness.dismiss',
    { projectId, taskKey, questionId, reason, ...(who ? { who } : {}) },
    taskReadinessViewSchema
  );
}

/** O texto exato que o Spock deixaria no ticket. Não escreve nada: só a confirmação sobre esta prévia envia. */
export function previewTicketComment(
  client: EngineClient,
  projectId: string,
  taskKey: string
): Promise<ReadinessTicketPreview> {
  return client.request('task.readiness.ticket.preview', { projectId, taskKey }, readinessTicketPreviewSchema);
}

/** Escreve o comentário no ticket. Só com `confirmed` e com o hash da prévia que a pessoa leu; o motor não repete sozinho. */
export function registerTicketComment(
  client: EngineClient,
  projectId: string,
  taskKey: string,
  preview: Pick<ReadinessTicketPreview, 'round' | 'hash'>
): Promise<TaskReadinessView> {
  return client.request(
    'task.readiness.ticket.register',
    { projectId, taskKey, round: preview.round, previewHash: preview.hash, confirmed: true },
    taskReadinessViewSchema
  );
}
