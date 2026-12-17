import { EngineError, type EngineClient } from '@/shared/api';
import {
  pipelineHandoffResultSchema,
  pipelineOpeningSchema,
  pipelineSyncResultSchema,
  type PipelineSyncResult
} from '@/shared/schema/pipeline';

/** Só a chave do Jira abre tarefa do ciclo: o número solto de uma issue do GitHub aparece em qualquer título. */
const JIRA_REQUEST = /^\s*Atuar na tarefa\s+([A-Za-z][A-Za-z0-9]*-\d+)\s*[:：-]/;

/** A chave da tarefa que o pedido carrega ("Atuar na tarefa APP-123: título"), ou `null` quando o pedido não veio de uma tarefa. */
export function cycleKeyOf(goal: string): string | null {
  return JIRA_REQUEST.exec(goal)?.[1] ?? null;
}

/**
 * Abre (ou reencontra) a tarefa do ciclo do pedido. Melhor esforço: o motor já responde com aviso em vez de erro, e uma falha
 * de transporte também não pode impedir o pedido, que segue sem a tarefa.
 */
export async function openCycleTask(
  client: EngineClient,
  projectId: string,
  goal: string,
  runId: string,
  bootId?: string
): Promise<string | null> {
  const key = cycleKeyOf(goal);
  if (!key) return null;
  try {
    const opening = await client.request(
      'pipeline.task.open',
      { projectId, key, runId, ...(bootId ? { bootId } : {}) },
      pipelineOpeningSchema
    );
    return opening.taskId;
  } catch {
    return null;
  }
}

/** Lê o que o Spock já registrou e sincroniza os adaptadores; `null` quando a tarefa ainda não entrou no ciclo (não é erro). */
export async function syncCycleTask(
  client: EngineClient,
  projectId: string,
  key: string,
  branch: string
): Promise<PipelineSyncResult | null> {
  try {
    return await client.request('pipeline.task.sync', { projectId, key, branch }, pipelineSyncResultSchema);
  } catch (error) {
    if (error instanceof EngineError && error.code === 'TASK_NOT_FOUND') return null;
    throw error;
  }
}

/** Registra que a tarefa foi levada ao agente. Melhor esforço, pelo mesmo motivo de `openCycleTask`. */
export async function recordCycleHandoff(
  client: EngineClient,
  projectId: string,
  key: string,
  agent: string | null
): Promise<void> {
  try {
    await client.request(
      'pipeline.task.handoff',
      { projectId, key, ...(agent ? { agent } : {}) },
      pipelineHandoffResultSchema
    );
  } catch {
    /* O registro do handoff nunca atrapalha a entrega ao agente. */
  }
}
