import type { ClosedCycles } from '@/features/conversation-state';
import { followCycle, type FollowedCycle } from '@/features/engineering-cycle';
import type { PipelineTaskSummary } from '@/shared/schema';

/** Uma tarefa aberta que ninguém mexe há mais que isto já não é "o que estava em andamento": fica para a lista de tarefas. */
export const REOPEN_WINDOW_MS = 7 * 24 * 60 * 60 * 1000;

/**
 * O acompanhamento guardado só vale se o motor ainda conhece alguma das tarefas dele; sem nenhuma, não há o que mostrar.
 * Tarefas do plano que ainda não entraram no ciclo ficam: o plano pode estar sendo executado uma a uma.
 */
export function stillExists(followed: FollowedCycle, tasks: readonly PipelineTaskSummary[]): boolean {
  const known = new Set(tasks.map((task) => task.key));
  return followed.targets.some((target) => known.has(target.key));
}

/**
 * A tarefa do ciclo a reabrir quando a Home abre sem acompanhamento: a aberta (não concluída, não bloqueada) mexida mais
 * recentemente, se a pessoa não a fechou antes. Só uma: várias abertas voltam pela lista de tarefas, sem a Home escolher por ela.
 */
export function cycleToReopen(
  tasks: readonly PipelineTaskSummary[],
  closed: ClosedCycles,
  now = Date.now()
): FollowedCycle | null {
  const candidates = tasks
    .map((task) => ({ task, at: Date.parse(task.updatedAt) }))
    .filter(({ task, at }) => task.status === 'open' && Number.isFinite(at) && now - at < REOPEN_WINDOW_MS)
    .filter(({ task }) => closed[task.key] === undefined)
    .sort((a, b) => b.at - a.at);
  const latest = candidates[0]?.task;
  return latest ? followCycle([{ key: latest.key, blockedBy: null }]) : null;
}
