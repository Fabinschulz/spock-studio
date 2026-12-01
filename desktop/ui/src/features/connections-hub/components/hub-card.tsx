import { StatusChip } from '@/shared/components';
import { cn } from '@/shared/utils';

import { agoText, KIND_LABEL, type HubEntry } from '../domain/hub-entry';
import styles from '../connections-hub-page.module.scss';

interface HubCardProps {
  entry: HubEntry;
  now: Date;
  selected: boolean;
  detailId: string;
  buttonRef: (element: HTMLElement | null) => void;
  onSelect: () => void;
}

export function HubCard({ entry, now, selected, detailId, buttonRef, onSelect }: HubCardProps) {
  return (
    <li>
      <button
        ref={buttonRef}
        type="button"
        className={cn(styles.card, selected && styles.selected)}
        aria-expanded={selected}
        aria-controls={selected ? detailId : undefined}
        onClick={onSelect}
      >
        <span className={styles.cardHead}>
          <span className={styles.cardName}>{entry.name}</span>
          <StatusChip tone={entry.tone}>{entry.statusLabel}</StatusChip>
        </span>
        <span className={styles.meta}>
          {KIND_LABEL[entry.kind]} · {entry.detail}
        </span>
        {entry.health !== 'available' ? (
          <span className={styles.meta}>Conferida {agoText(entry.checkedAt, now)}</span>
        ) : null}
        {entry.failure ? <span className={styles.cardError}>{entry.failure.message}</span> : null}
      </button>
    </li>
  );
}
