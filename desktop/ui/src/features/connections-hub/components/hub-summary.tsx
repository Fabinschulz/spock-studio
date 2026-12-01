import { Button } from '@mariliz/ui-kit';

import { agoText, type HubEntry } from '../domain/hub-entry';
import { countByStatus } from '../domain/hub-filter';
import type { RecheckProgress } from '../hooks/use-connections-hub';
import styles from '../connections-hub-page.module.scss';

interface HubSummaryProps {
  entries: readonly HubEntry[];
  now: Date;
  busy: boolean;
  progress: RecheckProgress | null;
  canRecheck: boolean;
  onRecheckAll: () => void;
}

/** A leitura mais antiga entre as conectadas: é ela que diz há quanto tempo o conjunto não é conferido por inteiro. */
function oldestCheck(entries: readonly HubEntry[]): string | null {
  const dates = entries
    .filter((entry) => entry.recheck !== null && entry.checkedAt !== null)
    .map((entry) => entry.checkedAt!)
    .sort();
  return dates[0] ?? null;
}

export function HubSummary({ entries, now, busy, progress, canRecheck, onRecheckAll }: HubSummaryProps) {
  const counts = countByStatus(entries);
  const connected = counts.connected + counts.attention;
  const oldest = oldestCheck(entries);

  return (
    <div className={styles.summary}>
      <p className={styles.summaryText}>
        <strong>{connected === 1 ? '1 conexão' : `${connected} conexões`}</strong>
        {counts.attention > 0 ? (
          <>
            {' · '}
            <span className={styles.attention}>
              {counts.attention === 1 ? '1 precisa de atenção' : `${counts.attention} precisam de atenção`}
            </span>
          </>
        ) : connected > 0 ? (
          ' · tudo funcionando'
        ) : null}
        {oldest ? <span className={styles.meta}> · conferência mais antiga {agoText(oldest, now)}</span> : null}
      </p>
      {canRecheck ? (
        <Button type="button" variant="outlined" size="small" disabled={busy} onClick={onRecheckAll}>
          {progress ? `Conferindo ${progress.done} de ${progress.total}…` : 'Conferir todas'}
        </Button>
      ) : null}
    </div>
  );
}
