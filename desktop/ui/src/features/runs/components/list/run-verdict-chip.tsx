import { StatusChip } from '@/shared/components';
import type { RunItem } from '@/shared/schema';
import { Tooltip } from '@mariliz/ui-kit';

import { describeVerdict } from '../../domain/run-verdict';
import styles from './runs-table.module.scss';

/**
 * O veredito de uma execução, com a fonte dita. Motor sem o campo não mostra nada. "Não se aplica" fica em texto quieto, não
 * em chip: a coluna não pode ficar vazia sem parecer dado faltando, nem ter cara de resultado.
 */
export function RunVerdictChip({ run }: { run: Pick<RunItem, 'verdict'> }) {
  const view = describeVerdict(run);
  if (view === null) return null;

  if (view.source === null) {
    return (
      <Tooltip title={view.help}>
        <span className={styles.verdictNone}>{view.text}</span>
      </Tooltip>
    );
  }

  return (
    <Tooltip title={view.help}>
      <span className={styles.verdict}>
        <StatusChip tone={view.tone}>{view.text}</StatusChip>
      </span>
    </Tooltip>
  );
}
