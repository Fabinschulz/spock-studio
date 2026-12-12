import { EngineError, type EngineClient } from '@/shared/api';
import {
  analysisResultSchema,
  decisionOutcomeSchema,
  iterationsResultSchema,
  lessonListResultSchema,
  lessonResultSchema,
  type CriticalAnalysis,
  type DecisionKind
} from '@/shared/schema/delivery-decision';
import { pipelineTaskResultSchema, type PipelineTask } from '@/shared/schema/pipeline';

/** Os métodos de decisão têm um nome para cada decisão: a pessoa decide uma coisa por vez, e nenhuma delas é o PR. */
const DECISION_METHOD = {
  approve_evaluation: 'pipeline.decision.approve',
  request_changes: 'pipeline.decision.requestChanges',
  reject: 'pipeline.decision.reject'
} as const satisfies Record<DecisionKind, string>;

export interface DivergenceInput {
  kind: 'file' | 'criterion' | 'finding' | 'step' | 'indicator';
  ref: string;
  note?: string;
}

export interface DecisionInput {
  kind: DecisionKind;
  reason: string;
  problem?: string;
  expected?: string;
  guidance?: string;
  evidence?: readonly DivergenceInput[];
  maxIterations?: number;
}

/** A tarefa do ciclo pela chave do ticket; `null` quando ela ainda não entrou no ciclo (não é erro). */
export async function readTaskByKey(
  client: EngineClient,
  projectId: string,
  key: string
): Promise<PipelineTask | null> {
  try {
    return (await client.request('pipeline.task.get', { projectId, key }, pipelineTaskResultSchema)).task;
  } catch (error) {
    if (error instanceof EngineError && error.code === 'TASK_NOT_FOUND') return null;
    throw error;
  }
}

export async function readIterations(client: EngineClient, projectId: string, taskId: string) {
  return (await client.request('pipeline.decision.get', { projectId, taskId }, iterationsResultSchema)).iterations;
}

/** Só lê e calcula: nada é gravado nem reaberto. */
export async function analyzeDelivery(
  client: EngineClient,
  projectId: string,
  taskId: string,
  evidence: readonly DivergenceInput[] = []
): Promise<CriticalAnalysis> {
  return (await client.request('pipeline.decision.analyze', { projectId, taskId, evidence }, analysisResultSchema))
    .analysis;
}

export async function decide(client: EngineClient, projectId: string, taskId: string, input: DecisionInput) {
  const { kind, ...fields } = input;
  return client.request(
    DECISION_METHOD[kind],
    { projectId, taskId, actor: 'person', ...fields },
    decisionOutcomeSchema
  );
}

export async function listLessons(client: EngineClient, projectId: string, taskId: string) {
  return client.request('learning.lesson.list', { projectId, taskId }, lessonListResultSchema);
}

export async function evaluateLesson(client: EngineClient, projectId: string, lessonId: string) {
  return (
    await client.request('learning.lesson.evaluate', { projectId, lessonId, actor: 'person' }, lessonResultSchema)
  ).lesson;
}

export async function versionLesson(client: EngineClient, projectId: string, lessonId: string) {
  return (await client.request('learning.lesson.version', { projectId, lessonId, actor: 'person' }, lessonResultSchema))
    .lesson;
}

export async function promoteLesson(client: EngineClient, projectId: string, lessonId: string, approval: string) {
  return (
    await client.request(
      'learning.lesson.promote',
      { projectId, lessonId, actor: 'person', approval },
      lessonResultSchema
    )
  ).lesson;
}

export async function rejectLesson(client: EngineClient, projectId: string, lessonId: string, note: string) {
  return (
    await client.request('learning.lesson.reject', { projectId, lessonId, actor: 'person', note }, lessonResultSchema)
  ).lesson;
}
