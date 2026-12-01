import type { EngineClient } from '@/shared/api';
import {
  iacOperationListSchema,
  projectModernizationSchema,
  runListSchema,
  type IacListedOperation,
  type ProjectModernization,
  type RunItem
} from '@/shared/schema';

import { REVIEW_RUN_STATES } from '../domain/review-items';

/** O teto de uma página do motor: mais execuções esperando que isso já é um problema que a lista não resolve. */
const RUN_LIMIT = 100;

/** Global e barato: o motor filtra pelo estado e lê só os diários, de todos os projetos autorizados. */
export async function readWaitingRuns(client: EngineClient): Promise<RunItem[]> {
  const { runs } = await client.request(
    'run.list',
    { states: [...REVIEW_RUN_STATES], limit: RUN_LIMIT },
    runListSchema
  );
  return runs;
}

/** Caro: o motor lê o código do projeto de novo para conferir o plano contra a avaliação. Só ao abrir a tela, nunca em ciclo. */
export async function readModernizationPlan(client: EngineClient, projectId: string): Promise<ProjectModernization> {
  const { modernization } = await client.request('modernization.plan', { projectId }, projectModernizationSchema);
  return modernization;
}

export async function readIacOperations(client: EngineClient, projectId: string): Promise<IacListedOperation[]> {
  const { operations } = await client.request('iac.operations', { projectId }, iacOperationListSchema);
  return operations;
}
