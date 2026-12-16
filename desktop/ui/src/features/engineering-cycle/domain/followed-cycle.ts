/** As tarefas de um plano aprovado que a pessoa acompanha na Home, e qual delas está aberta. */
export interface FollowedCycle {
  keys: readonly string[];
  active: string;
}

/** Começa pela primeira tarefa do plano; sem tarefa, não há o que acompanhar. */
export function followCycle(keys: readonly string[]): FollowedCycle | null {
  const unique = [...new Set(keys)];
  return unique[0] ? { keys: unique, active: unique[0] } : null;
}

/** Abre outra tarefa do mesmo plano; uma chave de fora não muda nada. */
export function showCycleOf(followed: FollowedCycle, key: string): FollowedCycle {
  return followed.keys.includes(key) ? { ...followed, active: key } : followed;
}
