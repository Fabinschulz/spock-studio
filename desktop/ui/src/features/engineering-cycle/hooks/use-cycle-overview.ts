import type { EngineClient } from '@/shared/api';
import { readIterations } from '@/features/delivery-decision';
import { useAsyncResource } from '@/shared/hooks';
import type { PlanVersion } from '@/shared/schema';
import type { PipelineTaskSummary } from '@/shared/schema/pipeline';
import { useCallback } from 'react';

import { buildOverview, plansToRead, type OverviewRow, type TaskDetail } from '../domain/overview';
import { listCycleTasks, readPlan, readStoredTask } from '../service/cycle-api';

/** A visão geral lê o detalhe de cada tarefa (uma leitura de arquivo por tarefa); acima disto ela diz quantas ficaram de fora. */
export const OVERVIEW_LIMIT = 25;

export interface Overview {
  rows: OverviewRow[];
  total: number;
  /** Quantas tarefas ficaram sem detalhe por falha de leitura. */
  unread: number;
}

async function loadOverview(client: EngineClient, projectId: string): Promise<Overview> {
  const all: PipelineTaskSummary[] = await listCycleTasks(client, projectId);
  const summaries = all.slice(0, OVERVIEW_LIMIT);
  const details = new Map<string, TaskDetail>();
  await Promise.all(
    summaries.map(async (summary) => {
      try {
        const { task, readiness } = await readStoredTask(client, projectId, summary.taskId);
        const iterations = await readIterations(client, projectId, task.taskId).catch(() => null);
        details.set(summary.taskId, { task, readiness, iterations });
      } catch {
        /* A linha desta tarefa diz que não foi lida; as outras seguem. */
      }
    })
  );
  const plans = new Map<string, PlanVersion>();
  await Promise.all(
    plansToRead([...details.values()].map((detail) => detail.task)).map(async ({ planId, version }) => {
      try {
        plans.set(`${planId}:${version}`, await readPlan(client, projectId, planId, version));
      } catch {
        /* Sem o plano a linha só não mostra dependências. */
      }
    })
  );
  return {
    rows: buildOverview(summaries, details, plans),
    total: all.length,
    unread: summaries.length - details.size
  };
}

export function useCycleOverview(client: EngineClient, projectId: string) {
  const load = useCallback(() => loadOverview(client, projectId), [client, projectId]);
  return useAsyncResource(load, { keepPrevious: true });
}
