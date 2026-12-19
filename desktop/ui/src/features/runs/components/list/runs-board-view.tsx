import { EmptyState, StatusChip } from '@/shared/components';
import type { RunItem } from '@/shared/schema';
import { formatEngineDate, runKindLabel } from '@/shared/utils';

import { displayState, stateTone } from '../../domain/run-labels';
import styles from './runs-board-view.module.scss';

type ColumnId = 'running' | 'awaiting' | 'paused' | 'completed' | 'attention';

interface Column {
  id: ColumnId;
  label: string;
  match: (run: RunItem) => boolean;
}

const COLUMNS: Column[] = [
  {
    id: 'running',
    label: 'Em execução',
    match: (run) => !run.interrupted && (run.state === 'running' || run.state === 'validating')
  },
  {
    id: 'awaiting',
    label: 'Aguardando aprovação',
    match: (run) => run.state === 'awaiting_approval'
  },
  {
    id: 'paused',
    label: 'Pausadas',
    match: (run) =>
      run.interrupted ||
      run.state === 'requires_intervention' ||
      run.state === 'cancelled' ||
      run.state === 'completed_with_limitations'
  },
  {
    id: 'completed',
    label: 'Concluídas',
    match: (run) => run.state === 'completed'
  },
  {
    id: 'attention',
    label: 'Atenção',
    match: (run) => run.state === 'failed'
  }
];

export function RunsBoardView({
  runs,
  showProject,
  onOpen
}: {
  runs: RunItem[];
  showProject: boolean;
  onOpen: (run: RunItem) => void;
}) {
  if (runs.length === 0) {
    return <EmptyState>Sem cards aqui.</EmptyState>;
  }

  return (
    <div className={styles.board} role="region" aria-label="Quadro de execuções">
      {COLUMNS.map((column) => {
        const cards = runs.filter(column.match);
        return (
          <section key={column.id} className={styles.column} aria-label={column.label}>
            <header className={styles.columnHead}>
              <StatusChip tone="neutral">{cards.length}</StatusChip>
              <p className={styles.columnTitle}>{column.label}</p>
            </header>
            <ul className={styles.cards} role="list">
              {cards.length === 0 ? (
                <li className={styles.empty}>Sem cards aqui.</li>
              ) : (
                cards.map((run) => (
                  <li key={run.runId}>
                    <button type="button" className={styles.card} onClick={() => onOpen(run)}>
                      <span className={styles.cardTitle}>{runKindLabel(run.kind)}</span>
                      {showProject ? <span className={styles.cardMeta}>{run.projectName}</span> : null}
                      <span className={styles.cardMeta}>{formatEngineDate(run.startedAt)}</span>
                      <StatusChip tone={stateTone(run)}>{displayState(run)}</StatusChip>
                    </button>
                  </li>
                ))
              )}
            </ul>
          </section>
        );
      })}
    </div>
  );
}
