/** Uma tarefa do plano aprovado, com o motivo quando o plano a deixou bloqueada. */
export interface CycleTarget {
  key: string;
  blockedBy: string | null;
}

/** As tarefas de um plano aprovado que a pessoa acompanha na Home, e qual delas está aberta. */
export interface FollowedCycle {
  targets: readonly CycleTarget[];
  active: string;
  /** A execução do pedido que abriu o ciclo, quando ele nasceu de um pedido iniciado aqui. */
  runId?: string;
}

/** Começa pela primeira tarefa do plano; sem tarefa, não há o que acompanhar. */
export function followCycle(targets: readonly CycleTarget[], runId?: string): FollowedCycle | null {
  const unique = [...new Map(targets.map((target) => [target.key, target])).values()];
  return unique[0] ? { targets: unique, active: unique[0].key, ...(runId ? { runId } : {}) } : null;
}

/** Abre outra tarefa do mesmo plano; uma chave de fora não muda nada. */
export function showCycleOf(followed: FollowedCycle, key: string): FollowedCycle {
  return followed.targets.some((target) => target.key === key) ? { ...followed, active: key } : followed;
}

/** O bloqueio que o plano registrou para a tarefa aberta, se houver. */
export function activeBlocker(followed: FollowedCycle): string | null {
  return followed.targets.find((target) => target.key === followed.active)?.blockedBy ?? null;
}
