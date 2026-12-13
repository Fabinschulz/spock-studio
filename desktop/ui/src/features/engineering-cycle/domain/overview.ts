import type { PlanItem, PlanVersion } from '@/shared/schema';
import type { IterationView } from '@/shared/schema/delivery-decision';
import type { PipelineReadiness, PipelineTask, PipelineTaskSummary } from '@/shared/schema/pipeline';

import { currentStage, deriveCycle, type CycleStage } from './cycle-stages';

/** A tarefa como o plano aprovado a vê: a classe, de quem depende, com quem conflita e por que está bloqueada. */
export interface PlanPosition {
  planId: string;
  version: number;
  status: PlanVersion['status'];
  classification: PlanItem['classification'];
  dependsOn: string[];
  conflictsWith: string[];
  blockedBy: string[];
  parallel: { allowed: boolean; reason: string };
}

export interface OverviewRow {
  summary: PipelineTaskSummary;
  /** `null` quando não deu para ler o detalhe desta tarefa: a linha diz isso em vez de supor estados. */
  stages: CycleStage[] | null;
  current: CycleStage | null;
  plan: PlanPosition | null;
}

export interface TaskDetail {
  task: PipelineTask;
  readiness: readonly PipelineReadiness[];
  iterations: IterationView | null;
}

export function planPositionOf(task: PipelineTask, plans: ReadonlyMap<string, PlanVersion>): PlanPosition | null {
  if (!task.plan) return null;
  const plan = plans.get(`${task.plan.planId}:${task.plan.version}`);
  const item = plan?.content.items.find((candidate) => task.keys.includes(candidate.key));
  if (!plan || !item) return null;
  return {
    planId: plan.planId,
    version: plan.version,
    status: plan.status,
    classification: item.classification,
    dependsOn: item.dependsOn,
    conflictsWith: item.conflictsWith,
    blockedBy: item.blockers.map((blocker) => blocker.reason),
    parallel: item.parallel
  };
}

export function buildOverview(
  summaries: readonly PipelineTaskSummary[],
  details: ReadonlyMap<string, TaskDetail>,
  plans: ReadonlyMap<string, PlanVersion>
): OverviewRow[] {
  return summaries.map((summary) => {
    const detail = details.get(summary.taskId);
    if (!detail) return { summary, stages: null, current: null, plan: null };
    const stages = deriveCycle(detail);
    return { summary, stages, current: currentStage(stages), plan: planPositionOf(detail.task, plans) };
  });
}

/** Os planos que as tarefas citam, sem repetir: cada versão é lida uma vez. */
export function plansToRead(tasks: readonly PipelineTask[]): { planId: string; version: number }[] {
  const seen = new Map<string, { planId: string; version: number }>();
  for (const task of tasks) {
    if (task.plan)
      seen.set(`${task.plan.planId}:${task.plan.version}`, { planId: task.plan.planId, version: task.plan.version });
  }
  return [...seen.values()];
}
