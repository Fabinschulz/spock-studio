import { executionPath, returnState } from '@/shared/routing';

/** Quem sai desta execução para configurar ou conferir algo volta a ela pela barra de retorno. */
export function returnToExecution(runId: string) {
  return returnState({ to: 'runs', label: 'a execução', path: executionPath(runId) });
}
