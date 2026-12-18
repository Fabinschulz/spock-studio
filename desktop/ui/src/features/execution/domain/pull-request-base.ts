import type { TaskEnvironmentState } from '../hooks/use-task-environment';

// O motor guarda a referência completa (`refs/remotes/origin/develop`); o provedor só conhece o nome da branch.
const REF_PREFIXES = ['refs/remotes/origin/', 'refs/heads/', 'origin/'];

/**
 * A branch de destino que o Spock já conhece para a tarefa: aquela de onde o ambiente dela partiu. É só o padrão do diálogo de criar o
 * pull request; a pessoa pode trocá-la, e o motor confere se existe no provedor antes de deixar confirmar.
 */
export function defaultPullRequestBase(environment: TaskEnvironmentState): string | undefined {
  if (environment.status !== 'ready') return undefined;
  const base = environment.environment.base?.trim();
  if (!base) return undefined;
  const prefix = REF_PREFIXES.find((candidate) => base.startsWith(candidate));
  return prefix ? base.slice(prefix.length) : base;
}
