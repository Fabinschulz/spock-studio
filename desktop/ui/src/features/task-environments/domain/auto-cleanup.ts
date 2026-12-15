import type { AutoCleanupState } from '@/shared/schema';

/** O mínimo é o da limpeza pedida à mão (14 dias): a automática nunca é mais afoita que ela. */
export const AUTO_IDLE_DAYS_OPTIONS = [14, 30, 60, 90, 180] as const;

type LastRun = AutoCleanupState['lastRun'];

/** O que a limpeza automática fez da última vez, em português, com o nome de cada branch e de cada clone que saiu e o motivo de cada falha. */
export function describeLastRun(run: LastRun): string {
  if (!run) return 'Ainda não rodou.';
  const when = new Date(run.at).toLocaleDateString('pt-BR');
  const environments =
    run.removed.length === 0
      ? 'nenhum ambiente saiu'
      : `${run.removed.length === 1 ? '1 ambiente saiu' : `${run.removed.length} ambientes saíram`} (${run.removed.map((item) => item.branch).join(', ')})`;
  const clones =
    run.clones.length === 0
      ? ''
      : `; ${run.clones.length === 1 ? '1 clone saiu' : `${run.clones.length} clones saíram`} (${run.clones.map((item) => item.repository).join(', ')})`;
  const failed = run.failed.length > 0 ? `; ${run.failed.length} não pôde sair: ${run.failed.join(' · ')}` : '';
  return `Última limpeza em ${when}: ${environments}${clones}${failed}.`;
}
