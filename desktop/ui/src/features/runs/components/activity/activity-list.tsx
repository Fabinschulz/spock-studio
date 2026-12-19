import { RecentListItem, RemoveFromListAction, StatusChip } from '@/shared/components';
import type { RunItem } from '@/shared/schema';
import { formatEngineDate, runKindLabel } from '@/shared/utils';

import { displayState, stateTone } from '../../domain/run-labels';
import { runKindIcon } from './run-kind-icon';
import styles from './activity.module.scss';

interface ActivityListProps {
  label: string;
  runs: readonly RunItem[];
  onOpen: (run: RunItem) => void;
  /**
   * Tira a execução desta lista e só dela: o diário e a execução em si ficam como estão. Sem isto a lista não oferece a
   * lixeira.
   */
  onRemove?: (run: RunItem) => void;
}

/** Cada linha abre o detalhe da execução, que só lê: nada aqui aprova, reverte nem dispara. */
export function ActivityList({ label, runs, onOpen, onRemove }: ActivityListProps) {
  return (
    <ul className={styles.list} role="list" aria-label={label}>
      {runs.map((run) => (
        <RecentListItem
          key={run.runId}
          icon={runKindIcon(run.kind)}
          title={runKindLabel(run.kind)}
          meta={`${run.projectName} · ${formatEngineDate(run.startedAt)}`}
          status={<StatusChip tone={stateTone(run)}>{displayState(run)}</StatusChip>}
          haspopup="dialog"
          onOpen={() => onOpen(run)}
          actions={
            onRemove ? (
              <RemoveFromListAction
                itemLabel={`${runKindLabel(run.kind)}, ${run.projectName}`}
                onRemove={() => onRemove(run)}
              />
            ) : null
          }
        />
      ))}
    </ul>
  );
}
