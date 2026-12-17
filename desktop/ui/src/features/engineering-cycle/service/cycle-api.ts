import { readIterations } from '@/features/delivery-decision';
import { EngineError, type EngineClient } from '@/shared/api';
import {
  contextDeliveryResultSchema,
  deliveryEvaluationResultSchema,
  planningPlanResultSchema,
  type ContextDelivery,
  type DeliveryEvaluation
} from '@/shared/schema';
import type { IterationView } from '@/shared/schema/delivery-decision';
import {
  pipelineListResultSchema,
  pipelineSyncResultSchema,
  pipelineTaskResultSchema,
  type PipelineSyncResult,
  type PipelineTask,
  type PipelineTaskSummary
} from '@/shared/schema/pipeline';
import type { PlanVersion } from '@/shared/schema';

/** O que a tela única sabe de uma tarefa: o que o motor guarda e as decisões da pessoa (nulas quando não deu para ler). */
export interface CycleSnapshot {
  result: PipelineSyncResult;
  iterations: IterationView | null;
}

const notFound = (error: unknown) => error instanceof EngineError && error.code === 'TASK_NOT_FOUND';

/**
 * Lê a tarefa pela chave e pede ao motor que sincronize os adaptadores (o mesmo `pipeline.task.sync` da Execução; nada roda em segundo plano).
 * Sem branch: a que a Execução já ligou à tarefa é a que vale. `null` quando a tarefa ainda não entrou no ciclo.
 */
export async function readCycle(client: EngineClient, projectId: string, key: string): Promise<CycleSnapshot | null> {
  let result: PipelineSyncResult;
  try {
    result = await client.request('pipeline.task.sync', { projectId, key }, pipelineSyncResultSchema);
  } catch (error) {
    if (notFound(error)) return null;
    throw error;
  }
  // Sem as decisões a tela ainda mostra o resto; só a etapa Entrega diz que não leu.
  const iterations = await readIterations(client, projectId, result.task.taskId).catch(() => null);
  return { result, iterations };
}

export async function listCycleTasks(client: EngineClient, projectId: string): Promise<PipelineTaskSummary[]> {
  return (await client.request('pipeline.task.list', { projectId }, pipelineListResultSchema)).tasks;
}

/** Leitura sem sincronizar: a visão geral só lê o que já está gravado, uma tarefa de cada vez. */
export async function readStoredTask(
  client: EngineClient,
  projectId: string,
  taskId: string
): Promise<{ task: PipelineTask; readiness: PipelineSyncResult['readiness'] }> {
  return client.request('pipeline.task.get', { projectId, taskId }, pipelineTaskResultSchema);
}

export async function readPlan(
  client: EngineClient,
  projectId: string,
  planId: string,
  version: number
): Promise<PlanVersion> {
  return (await client.request('planning.get', { projectId, planId, version }, planningPlanResultSchema)).plan;
}

/** A avaliação final da revisão que a tarefa registrou: só leitura, sem rodar revisão, modelo, build nem testes. */
export async function readDeliveryEvaluation(
  client: EngineClient,
  projectId: string,
  reviewId: string
): Promise<DeliveryEvaluation> {
  return (await client.request('quality.delivery.evaluate', { projectId, reviewId }, deliveryEvaluationResultSchema))
    .evaluation;
}

/** O registro de uma entrega de contexto: de onde veio cada fonte e por que cada item ficou de fora. O motor não guarda o texto entregue. */
export async function readContextDelivery(
  client: EngineClient,
  projectId: string,
  deliveryId: string
): Promise<ContextDelivery> {
  return (await client.request('context.deliveries.get', { projectId, deliveryId }, contextDeliveryResultSchema))
    .delivery;
}
