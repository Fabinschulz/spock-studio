import type { TaskEnvironmentState } from '../hooks/use-task-environment';

const REMOTE_PREFIX = 'origin/';

/**
 * A branch de destino que o Spock já conhece para a tarefa: aquela de onde o ambiente dela partiu. É só o padrão do diálogo de criar o
 * pull request; a pessoa pode trocá-la, e o motor confere se existe no provedor antes de deixar confirmar.
 */
export function defaultPullRequestBase(environment: TaskEnvironmentState): string | undefined {
  if (environment.status !== 'ready') return undefined;
  const base = environment.environment.base?.trim();
  if (!base) return undefined;
  return base.startsWith(REMOTE_PREFIX) ? base.slice(REMOTE_PREFIX.length) : base;
}
